using System.Text.Json;

namespace Recon.Core;

/// <summary>What one party says it holds in one security on one day.</summary>
public sealed record Position(DateOnly AsOf, string Security, decimal Amount, DateOnly Maturity);

/// <summary>A purchase (positive) or sale (negative) that changes a position on its settlement date.</summary>
public sealed record Trade(string Id, DateOnly Settles, string Security, decimal Amount, DateOnly? Maturity, string Source);

/// <summary>A security where the ledger and the published position disagree.</summary>
public sealed record Break(DateOnly AsOf, string Security, decimal Expected, decimal Published)
{
    public decimal Difference => Published - Expected;
    public string Cause { get; init; } = "";
    public string Detail { get; init; } = "";
}

/// <summary>Settings a non-programmer can change without touching the code.</summary>
public sealed record Rules(decimal Tolerance, DateOnly From, DateOnly To, IReadOnlyList<string> Causes)
{
    public static Rules Load(string path) =>
        JsonSerializer.Deserialize<Rules>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ?? throw new InvalidDataException($"{path} is empty");
}
