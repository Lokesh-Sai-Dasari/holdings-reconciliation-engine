using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Recon.Core;

/// <summary>Keeps every run and its breaks in SQL tables, so an accountant can query what was open on any date.</summary>
public sealed class Store : IDisposable
{
    private readonly SqliteConnection _db;

    public Store(string path)
    {
        _db = new SqliteConnection($"Data Source={path};Pooling=False");
        _db.Open();
        Execute("""
            CREATE TABLE IF NOT EXISTS periods (from_date TEXT, to_date TEXT PRIMARY KEY, checked INTEGER, breaks INTEGER, published TEXT);
            CREATE TABLE IF NOT EXISTS breaks (as_of TEXT REFERENCES periods(to_date), security TEXT, expected TEXT, published TEXT,
                difference TEXT, cause TEXT, detail TEXT, PRIMARY KEY (as_of, security));
            """);
    }

    /// <summary>Saving the same period again replaces it, so a rerun never leaves duplicates.</summary>
    public void Save(IEnumerable<PeriodResult> results)
    {
        using var tx = _db.BeginTransaction();
        foreach (var r in results)
        {
            Execute("DELETE FROM breaks WHERE as_of = $d", ("$d", Iso(r.To)));
            Execute("INSERT OR REPLACE INTO periods VALUES ($f, $t, $c, $b, $p)", ("$f", Iso(r.From)), ("$t", Iso(r.To)),
                    ("$c", r.Checked), ("$b", r.Breaks.Count), ("$p", Num(r.PublishedTotal)));
            foreach (var b in r.Breaks)
                Execute("INSERT INTO breaks VALUES ($d, $s, $e, $p, $x, $c, $n)", ("$d", Iso(b.AsOf)), ("$s", b.Security),
                        ("$e", Num(b.Expected)), ("$p", Num(b.Published)), ("$x", Num(b.Difference)), ("$c", b.Cause), ("$n", b.Detail));
        }
        tx.Commit();
    }

    public long Count(string table)
    {
        if (table is not ("periods" or "breaks")) throw new ArgumentException(table);
        using var c = _db.CreateCommand();
        c.CommandText = $"SELECT count(*) FROM {table}";
        return (long)c.ExecuteScalar()!;
    }

    private void Execute(string sql, params (string, object)[] values)
    {
        using var c = _db.CreateCommand();
        c.CommandText = sql;
        foreach (var (name, value) in values) c.Parameters.AddWithValue(name, value);
        c.ExecuteNonQuery();
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Num(decimal d) => d.ToString(CultureInfo.InvariantCulture);  // SQLite has no exact decimal type
    public void Dispose() => _db.Dispose();
}
