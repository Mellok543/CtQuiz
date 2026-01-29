using CounterStrikeSharp.API.Core;
using CtQuizGate.Config;
using CtQuizGate.Domain;
using CtQuizGate.Ui;
using CtQuizGate.Util;

namespace CtQuizGate.Services;

public sealed class QuizService
{
    private readonly CtQuizConfig _cfg;
    private readonly CooldownService _cooldowns;
    private readonly QuizMenuUi _ui;

    private readonly Dictionary<ulong, QuizSession> _sessions = new();
    private readonly HashSet<ulong> _passed = new();

    public event Action<CCSPlayerController>? Passed;

    public QuizService(CtQuizConfig cfg, CooldownService cooldowns)
    {
        _cfg = cfg;
        _cooldowns = cooldowns;
        _ui = new QuizMenuUi(OnAnswer);
    }

    public bool HasPassed(ulong steamId) => _passed.Contains(steamId);

    public void ResetAllPasses()
    {
        _passed.Clear();
        _sessions.Clear();
    }

    public void ResetPlayer(ulong steamId)
    {
        _passed.Remove(steamId);
        _sessions.Remove(steamId);
    }

    public void GrantPassForThisMap(ulong steamId)
    {
        _passed.Add(steamId);
        _sessions.Remove(steamId);
    }

    public bool TryStart(CCSPlayerController player, out string failMsg)
    {
        failMsg = "";

        var steam = player.SteamID;

        // If already passed (for current map), no need to re-test
        if (HasPassed(steam))
        {
            failMsg = "Ты уже прошёл тест (на этой карте).";
            return false;
        }

        if (_cooldowns.IsOnCooldown(steam, out var remain))
        {
            failMsg = $"После ошибки можно повторить через: {TimeUtil.Format(remain)}.";
            return false;
        }

        if (_cfg.Questions.Count < _cfg.QuestionsPerTest)
        {
            failMsg = $"Недостаточно вопросов в конфиге (нужно минимум {_cfg.QuestionsPerTest}).";
            return false;
        }

        var picked = _cfg.Questions
            .OrderBy(_ => Random.Shared.Next())
            .Take(_cfg.QuestionsPerTest)
            .ToList();

        _sessions[steam] = new QuizSession(picked);
        ShowCurrent(player);
        return true;
    }

    private void ShowCurrent(CCSPlayerController player)
    {
        var steam = player.SteamID;
        if (!_sessions.TryGetValue(steam, out var s)) return;

        if (s.Index >= s.Questions.Count)
        {
            _sessions.Remove(steam);
            _passed.Add(steam);
            Passed?.Invoke(player);
            return;
        }

        var q = s.Questions[s.Index];
        _ui.ShowQuestion(player, $"{_cfg.ChatPrefix} Вопрос {s.Index + 1}/{s.Questions.Count}", q);
    }

    private void OnAnswer(CCSPlayerController player, int chosenIndex)
    {
        var steam = player.SteamID;
        if (!_sessions.TryGetValue(steam, out var s)) return;

        var q = s.Questions[s.Index];

        if (chosenIndex != q.CorrectIndex)
        {
            _sessions.Remove(steam);

            if (_cfg.FailCooldownMinutes > 0)
                _cooldowns.SetCooldownMinutes(steam, _cfg.FailCooldownMinutes);

            player.PrintToChat($"{_cfg.ChatPrefix} ❌ Неверно. Повтор через {_cfg.FailCooldownMinutes} мин.");
            return;
        }

        player.PrintToChat($"{_cfg.ChatPrefix} ✅ Верно.");
        s.Index++;
        ShowCurrent(player);
    }
}
