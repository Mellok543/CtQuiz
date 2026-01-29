using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace CtQuizGate.Services;

public sealed class TeamGateService
{
    private readonly Func<ulong, bool> _isAllowedCt;
    private readonly string _prefix;

    public TeamGateService(Func<ulong, bool> isAllowedCt, string prefix)
    {
        _isAllowedCt = isAllowedCt;
        _prefix = prefix;
    }

    public void Enforce(CCSPlayerController player)
    {
        var steam = player.SteamID;
        var allowed = _isAllowedCt(steam);

        if (!allowed && player.Team == CsTeam.CounterTerrorist)
        {
            player.PrintToChat($"{_prefix} За CT можно только после теста: /ct");
            player.SwitchTeam(CsTeam.Terrorist);
            return;
        }

        if (!allowed && player.Team != CsTeam.Terrorist)
        {
            player.SwitchTeam(CsTeam.Terrorist);
        }
    }
}
