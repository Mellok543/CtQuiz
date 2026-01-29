using CounterStrikeSharp.API.Core;

namespace CtQuizGate.Util;

public static class PlayerUtil
{
    public static bool IsRealPlayer(CCSPlayerController? p)
        => p is { IsValid: true, IsBot: false, SteamID: > 0 };
}
