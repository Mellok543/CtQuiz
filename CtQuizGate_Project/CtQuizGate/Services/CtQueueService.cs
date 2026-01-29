using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace CtQuizGate.Services;

public sealed class CtQueueService
{
    private readonly Func<int> _getTPerCt;
    private readonly string _prefix;

    private readonly Queue<ulong> _queue = new();
    private readonly HashSet<ulong> _queued = new();

    public CtQueueService(Func<int> getTPerCt, string prefix)
    {
        _getTPerCt = getTPerCt;
        _prefix = prefix;
    }

    public void Clear()
    {
        _queue.Clear();
        _queued.Clear();
    }

    public void Remove(ulong steamId) => _queued.Remove(steamId);

    public bool IsQueued(ulong steamId) => _queued.Contains(steamId);

    public int GetQueueSize() => _queued.Count;

    public int GetQueuePosition(ulong steamId)
    {
        if (!_queued.Contains(steamId)) return 0;
        var list = _queue.Where(id => _queued.Contains(id)).ToList();
        var idx = list.IndexOf(steamId);
        return idx >= 0 ? idx + 1 : 0;
    }

    public (int tCount, int ctCount, int allowedCt, int tPerCt) GetTeamStatus()
    {
        var tPerCt = Math.Max(1, _getTPerCt());

        var tCount = Utilities.GetPlayers()
            .Count(p => p is { IsValid: true } && !p.IsBot && p.Team == CsTeam.Terrorist);

        var ctCount = Utilities.GetPlayers()
            .Count(p => p is { IsValid: true } && !p.IsBot && p.Team == CsTeam.CounterTerrorist);

        var allowedCt = tCount / tPerCt;
        return (tCount, ctCount, allowedCt, tPerCt);
    }

    private void Enqueue(CCSPlayerController player)
    {
        var steam = player.SteamID;
        if (_queued.Contains(steam)) return;

        _queue.Enqueue(steam);
        _queued.Add(steam);
    }

    public bool TryMoveOrQueueWithMessage(CCSPlayerController player, out string msg)
    {
        msg = "";
        var (tCount, ctCount, allowedCt, tPerCt) = GetTeamStatus();

        if (ctCount < allowedCt)
        {
            player.SwitchTeam(CsTeam.CounterTerrorist);
            msg = $"✅ Перевод за CT. Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount + 1}/{allowedCt}";
            return true;
        }

        if (allowedCt == 0)
            msg = $"❌ CT сейчас недоступны: нужно минимум {tPerCt} T для 1 CT. Сейчас T:{tCount}.";
        else
            msg = $"⏳ CT заполнены по балансу 1:{tPerCt}. Сейчас T:{tCount} CT:{ctCount}/{allowedCt}.";

        Enqueue(player);
        var pos = GetQueuePosition(player.SteamID);
        var size = GetQueueSize();
        msg += $" Ты в очереди: {pos}/{size}.";
        return false;
    }

    // Call ONLY when CT slot likely freed (CT->T or CT disconnect)
    public void TryPromoteNext(Func<ulong, bool> isAllowedCt)
    {
        var (tCount, ctCount, allowedCt, tPerCt) = GetTeamStatus();
        if (ctCount >= allowedCt) return;

        while (_queue.Count > 0)
        {
            var steam = _queue.Dequeue();
            if (!_queued.Contains(steam)) continue; // removed
            _queued.Remove(steam);

            if (!isAllowedCt(steam)) continue;

            var target = Utilities.GetPlayers()
                .FirstOrDefault(p => p is { IsValid: true } && !p.IsBot && p.SteamID == steam);

            if (target == null) continue;

            // re-check capacity at the moment of promotion
            (tCount, ctCount, allowedCt, tPerCt) = GetTeamStatus();
            if (ctCount >= allowedCt)
            {
                _queued.Add(steam);
                _queue.Enqueue(steam);
                return;
            }

            target.SwitchTeam(CsTeam.CounterTerrorist);
            target.PrintToChat($"{_prefix} ✅ Очередь подошла! Перевожу за CT. Баланс 1:{tPerCt} | T:{tCount} CT:{ctCount + 1}/{allowedCt}");
            return;
        }
    }
}
