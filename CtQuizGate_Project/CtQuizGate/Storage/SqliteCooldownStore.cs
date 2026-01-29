using Microsoft.Data.Sqlite;

namespace CtQuizGate.Storage;

public sealed class SqliteCooldownStore : IDisposable
{
    private readonly string _cs;
    private SqliteConnection? _conn;

    public SqliteCooldownStore(string dbPath)
    {
        _cs = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public void OpenAndMigrate()
    {
        _conn = new SqliteConnection(_cs);
        _conn.Open();

        using var cmd = _conn.CreateCommand();
        cmd.CommandText = """
        CREATE TABLE IF NOT EXISTS ctquiz_cooldowns (
            steam_id INTEGER PRIMARY KEY,
            cooldown_until_utc TEXT NOT NULL
        );
        """;
        cmd.ExecuteNonQuery();
    }

    public DateTime? GetCooldownUntilUtc(ulong steamId)
    {
        EnsureOpen();

        using var cmd = _conn!.CreateCommand();
        cmd.CommandText = "SELECT cooldown_until_utc FROM ctquiz_cooldowns WHERE steam_id = $id;";
        cmd.Parameters.AddWithValue("$id", (long)steamId);

        var val = cmd.ExecuteScalar() as string;
        if (string.IsNullOrWhiteSpace(val)) return null;

        if (DateTime.TryParse(val, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);

        return null;
    }

    public void UpsertCooldown(ulong steamId, DateTime untilUtc)
    {
        EnsureOpen();

        using var cmd = _conn!.CreateCommand();
        cmd.CommandText = """
        INSERT INTO ctquiz_cooldowns (steam_id, cooldown_until_utc)
        VALUES ($id, $until)
        ON CONFLICT(steam_id) DO UPDATE SET cooldown_until_utc = excluded.cooldown_until_utc;
        """;
        cmd.Parameters.AddWithValue("$id", (long)steamId);
        cmd.Parameters.AddWithValue("$until", untilUtc.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void ClearCooldown(ulong steamId)
    {
        EnsureOpen();

        using var cmd = _conn!.CreateCommand();
        cmd.CommandText = "DELETE FROM ctquiz_cooldowns WHERE steam_id = $id;";
        cmd.Parameters.AddWithValue("$id", (long)steamId);
        cmd.ExecuteNonQuery();
    }

    private void EnsureOpen()
    {
        if (_conn is null) throw new InvalidOperationException("DB is not opened. Call OpenAndMigrate().");
    }

    public void Dispose()
    {
        _conn?.Dispose();
        _conn = null;
    }
}
