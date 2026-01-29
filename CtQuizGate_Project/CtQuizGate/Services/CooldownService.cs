using CtQuizGate.Storage;

namespace CtQuizGate.Services;

public sealed class CooldownService
{
    private readonly Dictionary<ulong, DateTime> _cache = new();
    private readonly SqliteCooldownStore _store;

    public CooldownService(SqliteCooldownStore store) => _store = store;

    public void Warmup(ulong steamId)
    {
        var until = _store.GetCooldownUntilUtc(steamId);
        if (until is DateTime dt) _cache[steamId] = dt;
        else _cache.Remove(steamId);
    }

    public bool IsOnCooldown(ulong steamId, out TimeSpan remain)
    {
        remain = TimeSpan.Zero;

        if (!_cache.TryGetValue(steamId, out var until))
        {
            var db = _store.GetCooldownUntilUtc(steamId);
            if (db is null) return false;
            until = db.Value;
            _cache[steamId] = until;
        }

        var now = DateTime.UtcNow;
        if (until <= now)
        {
            _cache.Remove(steamId);
            _store.ClearCooldown(steamId);
            return false;
        }

        remain = until - now;
        return true;
    }

    public void SetCooldownMinutes(ulong steamId, int minutes)
    {
        if (minutes <= 0) return;
        var until = DateTime.UtcNow.AddMinutes(minutes);
        _cache[steamId] = until;
        _store.UpsertCooldown(steamId, until);
    }

    public void Clear(ulong steamId)
    {
        _cache.Remove(steamId);
        _store.ClearCooldown(steamId);
    }
}
