using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;

using CtQuizGate.Config;
using CtQuizGate.Services;
using CtQuizGate.Storage;
using CtQuizGate.Util;

namespace CtQuizGate;

[MinimumApiVersion(80)]
public class Plugin : BasePlugin, IPluginConfig<CtQuizConfig>
{
    public override string ModuleName => "CT Quiz Gate";
    public override string ModuleVersion => "3.0.0";
    public override string ModuleAuthor => "You";

    public CtQuizConfig Config { get; set; } = new();

    private SqliteCooldownStore? _store;
    private CooldownService? _cooldowns;
    private QuizService? _quiz;
    private TeamGateService? _gate;
    private CtQueueService? _queue;

    // for CT disconnect detection
    private readonly Dictionary<ulong, CsTeam> _lastTeam = new();

    public void OnConfigParsed(CtQuizConfig config)
    {
        // basic validation
        config.QuestionsPerTest = Math.Max(1, config.QuestionsPerTest);
        config.FailCooldownMinutes = Math.Max(0, config.FailCooldownMinutes);
        config.TPerCt = Math.Max(1, config.TPerCt);

        config.Questions = config.Questions
            .Where(q => !string.IsNullOrWhiteSpace(q.Text) && q.Answers is { Count: >= 2 })
            .Where(q => q.CorrectIndex >= 0 && q.CorrectIndex < q.Answers.Count)
            .ToList();

        Config = config;
    }

    public override void Load(bool hotReload)
    {
        // DB
        var dbPath = Path.Combine(ModuleDirectory, "ctquiz.db");
        _store = new SqliteCooldownStore(dbPath);
        _store.OpenAndMigrate();

        _cooldowns = new CooldownService(_store);
        _quiz = new QuizService(Config, _cooldowns);
        _gate = new TeamGateService(steam => _quiz.HasPassed(steam), Config.ChatPrefix);
        _queue = new CtQueueService(() => Config.TPerCt, Config.ChatPrefix);

        _quiz.Passed += player =>
        {
            player.PrintToChat($"{Config.ChatPrefix} ✅ Тест пройден!");
            if (_queue.TryMoveOrQueueWithMessage(player, out var msg))
                player.PrintToChat($"{Config.ChatPrefix} {msg}");
            else
            {
                player.PrintToChat($"{Config.ChatPrefix} {msg}");
                player.PrintToChat($"{Config.ChatPrefix} Пока ждёшь — можно играть за T. Когда слот появится, переведу автоматически.");
            }
        };

        ApplyTeamCvars();

        RegisterListener<Listeners.OnMapStart>(_ =>
        {
            ApplyTeamCvars();

            // test must be re-done every map
            _quiz.ResetAllPasses();
            _queue.Clear();

            // push everyone to T (hard reset)
            foreach (var p in Utilities.GetPlayers())
            {
                if (!PlayerUtil.IsRealPlayer(p)) continue;
                p.SwitchTeam(CsTeam.Terrorist);
                _lastTeam[p.SteamID] = CsTeam.Terrorist;
            }
        });

        RegisterListener<Listeners.OnClientPutInServer>(player =>
        {
            if (!PlayerUtil.IsRealPlayer(player)) return;

            _cooldowns.Warmup(player.SteamID);
            _quiz.ResetPlayer(player.SteamID); // ensure test required on join
            _queue.Remove(player.SteamID);

            _lastTeam[player.SteamID] = player.Team;

            AddTimer(0.2f, () =>
            {
                if (!PlayerUtil.IsRealPlayer(player)) return;
                _gate.Enforce(player); // force T if not allowed
                _lastTeam[player.SteamID] = player.Team;
            });
        });

        RegisterListener<Listeners.OnClientDisconnect>(player =>
        {
            if (!PlayerUtil.IsRealPlayer(player)) return;

            var steam = player.SteamID;

            // If player was CT when leaving -> promote queue
            if (_lastTeam.TryGetValue(steam, out var last) && last == CsTeam.CounterTerrorist)
                _queue.TryPromoteNext(s => _quiz.HasPassed(s));

            _quiz.ResetPlayer(steam);
            _queue.Remove(steam);
            _lastTeam.Remove(steam);
        });
    }

    public override void Unload(bool hotReload)
    {
        _store?.Dispose();
        _store = null;
    }

    private void ApplyTeamCvars()
    {
        if (!Config.EnforceCvars) return;
        Server.ExecuteCommand("mp_autoteambalance 0");
        Server.ExecuteCommand("mp_limitteams 0");
    }

    // Player command: /ct and !ct
    [ConsoleCommand("css_ct", "Start CT test")]
    public void CmdCt(CCSPlayerController? player, CommandInfo _)
    {
        if (!PlayerUtil.IsRealPlayer(player)) return;
        var steam = player!.SteamID;

        // Already queued? show status
        if (_queue!.IsQueued(steam))
        {
            var (tCount, ctCount, allowedCt, tPerCt) = _queue.GetTeamStatus();
            var pos = _queue.GetQueuePosition(steam);
            var size = _queue.GetQueueSize();
            player.PrintToChat($"{Config.ChatPrefix} Ты уже в очереди: {pos}/{size}. Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount}/{allowedCt}");
            return;
        }

        // cooldown?
        if (_cooldowns!.IsOnCooldown(steam, out var remain))
        {
            var (tCount, ctCount, allowedCt, tPerCt) = _queue.GetTeamStatus();
            player.PrintToChat($"{Config.ChatPrefix} ❌ После ошибки можно повторить через: {TimeUtil.Format(remain)}. Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount}/{allowedCt}");
            return;
        }

        // start test
        if (_quiz!.TryStart(player, out var failMsg))
        {
            var (tCount, ctCount, allowedCt, tPerCt) = _queue.GetTeamStatus();
            player.PrintToChat($"{Config.ChatPrefix} Начинаем тест. Нужно ответить верно на ВСЕ вопросы. Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount}/{allowedCt}");
            return;
        }

        if (!string.IsNullOrWhiteSpace(failMsg))
            player.PrintToChat($"{Config.ChatPrefix} {failMsg}");
    }

    [ConsoleCommand("css_ctstatus", "Show CT balance/queue status")]
    public void CmdCtStatus(CCSPlayerController? player, CommandInfo _)
    {
        if (!PlayerUtil.IsRealPlayer(player)) return;

        var steam = player!.SteamID;
        var (tCount, ctCount, allowedCt, tPerCt) = _queue!.GetTeamStatus();

        if (_queue.IsQueued(steam))
        {
            var pos = _queue.GetQueuePosition(steam);
            var size = _queue.GetQueueSize();
            player.PrintToChat($"{Config.ChatPrefix} Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount}/{allowedCt} | Очередь: {pos}/{size}");
        }
        else
        {
            var size = _queue.GetQueueSize();
            player.PrintToChat($"{Config.ChatPrefix} Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount}/{allowedCt} | Очередь: {size}");
        }
    }

    // Admin helpers
    private bool IsAdminOrConsole(CCSPlayerController? caller)
    {
        if (caller == null) return true; // server console
        return caller.IsValid && caller.IsAdmin;
    }

    private CCSPlayerController? FindByUserId(int userId)
    {
        return Utilities.GetPlayers().FirstOrDefault(p => p is { IsValid: true } && p.UserId == userId);
    }

    [ConsoleCommand("css_change", "Force player to CT (bypass test) for current map")]
    public void CmdChange(CCSPlayerController? caller, CommandInfo cmd)
    {
        if (!IsAdminOrConsole(caller))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Нет прав.");
            return;
        }

        if (cmd.ArgCount < 2 || !int.TryParse(cmd.GetArg(1), out var uid))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Использование: css_change <userid>");
            return;
        }

        var target = FindByUserId(uid);
        if (target == null || !PlayerUtil.IsRealPlayer(target))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Игрок не найден.");
            return;
        }

        _quiz!.GrantPassForThisMap(target.SteamID);
        _queue!.Remove(target.SteamID);

        // move, but still obey balance by queueing if needed
        if (_queue.TryMoveOrQueueWithMessage(target, out var msg))
            target.PrintToChat($"{Config.ChatPrefix} Админ выдал CT. {msg}");
        else
            target.PrintToChat($"{Config.ChatPrefix} Админ выдал допуск, но CT заняты. {msg}");

        _lastTeam[target.SteamID] = target.Team;
        caller?.PrintToChat($"{Config.ChatPrefix} Готово.");
    }

    [ConsoleCommand("css_ctunban", "Remove CT test cooldown for player")]
    public void CmdCtUnban(CCSPlayerController? caller, CommandInfo cmd)
    {
        if (!IsAdminOrConsole(caller))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Нет прав.");
            return;
        }

        if (cmd.ArgCount < 2 || !int.TryParse(cmd.GetArg(1), out var uid))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Использование: css_ctunban <userid>");
            return;
        }

        var target = FindByUserId(uid);
        if (target == null || !PlayerUtil.IsRealPlayer(target))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Игрок не найден.");
            return;
        }

        _cooldowns!.Clear(target.SteamID);
        target.PrintToChat($"{Config.ChatPrefix} ✅ Тебе сняли запрет на повторную попытку /ct.");
        caller?.PrintToChat($"{Config.ChatPrefix} Готово.");
    }

    [ConsoleCommand("css_ctban", "Set CT test cooldown for player (minutes). 0 = clear")]
    public void CmdCtBan(CCSPlayerController? caller, CommandInfo cmd)
    {
        if (!IsAdminOrConsole(caller))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Нет прав.");
            return;
        }

        if (cmd.ArgCount < 3 || !int.TryParse(cmd.GetArg(1), out var uid) || !int.TryParse(cmd.GetArg(2), out var minutes))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Использование: css_ctban <userid> <minutes>");
            return;
        }

        minutes = Math.Max(0, minutes);

        var target = FindByUserId(uid);
        if (target == null || !PlayerUtil.IsRealPlayer(target))
        {
            caller?.PrintToChat($"{Config.ChatPrefix} Игрок не найден.");
            return;
        }

        if (minutes == 0)
        {
            _cooldowns!.Clear(target.SteamID);
            target.PrintToChat($"{Config.ChatPrefix} ✅ Запрет на /ct снят.");
        }
        else
        {
            _cooldowns!.SetCooldownMinutes(target.SteamID, minutes);
            target.PrintToChat($"{Config.ChatPrefix} ❌ Тебе выдали запрет на /ct на {minutes} мин.");
        }

        // ensure not in CT without pass
        _gate!.Enforce(target);
        _lastTeam[target.SteamID] = target.Team;

        caller?.PrintToChat($"{Config.ChatPrefix} Готово.");
    }

    // Security gate + queue advancement triggers
    [GameEventHandler]
    public HookResult OnPlayerTeam(EventPlayerTeam ev, GameEventInfo _)
    {
        var player = ev.Userid;
        if (!PlayerUtil.IsRealPlayer(player)) return HookResult.Continue;

        var steam = player.SteamID;
        var oldTeam = (CsTeam)ev.Oldteam;
        var newTeam = (CsTeam)ev.Team;

        _lastTeam[steam] = newTeam;

        AddTimer(0.0f, () =>
        {
            if (!PlayerUtil.IsRealPlayer(player)) return;

            // If player left CT -> must re-test to re-enter
            if (oldTeam == CsTeam.CounterTerrorist && newTeam != CsTeam.CounterTerrorist)
            {
                _quiz!.ResetPlayer(steam);
                player.PrintToChat($"{Config.ChatPrefix} Ты вышел из CT — чтобы вернуться, нужно снова пройти тест: /ct");
            }

            // Always enforce "CT only if allowed"
            _gate!.Enforce(player);
            _lastTeam[steam] = player.Team;

            // Promote queue ONLY when CT slot likely freed (CT -> non-CT)
            if (oldTeam == CsTeam.CounterTerrorist && newTeam != CsTeam.CounterTerrorist)
            {
                _queue!.TryPromoteNext(s => _quiz!.HasPassed(s));
            }
        });

        return HookResult.Continue;
    }
}
