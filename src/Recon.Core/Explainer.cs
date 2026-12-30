using System.Globalization;

namespace Recon.Core;

/// <summary>
/// Suggests why a break happened from the pattern it leaves. Checks run in the order given in rules.json,
/// most specific first, and the first one that fits wins.
/// </summary>
public sealed class Explainer(Rules rules)
{
    private sealed record Case(Break B, Ledger Ledger, PeriodResult Now, PeriodResult? Before, PeriodResult? After)
    {
        public List<Trade> Trades { get; } =
            [.. Ledger.Between(Now.From, Now.To).Where(t => t.Security == B.Security && t.Amount != 0)];
    }

    public List<Break> Explain(Ledger ledger, PeriodResult now, PeriodResult? before, PeriodResult? after) =>
        [.. now.Breaks.Select(b =>
        {
            var c = new Case(b, ledger, now, before, after);
            foreach (var cause in rules.Causes)
                if (Check(cause, c) is { } detail) return b with { Cause = cause, Detail = detail };
            return b with { Cause = "unexplained", Detail = "no pattern fits; look at it by hand" };
        })];

    private string? Check(string cause, Case c) => cause switch
    {
        "wrong security" => WrongSecurity(c),
        "late trade" => Late(c),
        "position typo" => PositionTypo(c),
        "wrong sign" => c.Trades.FirstOrDefault(t => Same(c.B.Difference, -2 * t.Amount)) is { } t
            ? $"off by exactly twice trade {t.Id}" : null,
        "duplicate trade" => Duplicate(c),
        "digits swapped" => c.Trades.FirstOrDefault(t => OneSwapApart(t.Amount, t.Amount + c.B.Difference)) is { } t
            ? $"trade {t.Id} would fit with two digits exchanged" : null,
        "missing trade" => c.B.Difference != 0 && c.Trades.Count == 0 || c.B.Difference > 0
            ? $"no trade in the ledger accounts for {c.B.Difference:N0}" : null,
        _ => throw new InvalidDataException($"rules.json names an unknown cause: {cause}")
    };

    /// <summary>One security is short by the amount another is over, and the ledger has a trade of that size.</summary>
    private string? WrongSecurity(Case c)
    {
        var other = c.Now.Breaks.FirstOrDefault(o => o.Security != c.B.Security && Same(o.Difference, -c.B.Difference));
        if (other is null) return null;
        var over = c.B.Difference < 0 ? c.B : other;
        var size = Math.Abs(c.B.Difference);
        var trade = c.Ledger.Between(c.Now.From, c.Now.To)
            .FirstOrDefault(t => (t.Security == over.Security || t.Security == c.B.Security) && Same(Math.Abs(t.Amount), size));
        return trade is null ? null : $"trade {trade.Id} looks booked to the wrong one of {c.B.Security} and {other.Security}";
    }

    /// <summary>The break reverses in the next (or previous) period, and a trade of that size explains it.</summary>
    private string? Late(Case c)
    {
        if (Reversal(c.After, c.B) is not null &&
            TradeOf(c, c.After!, c.B.Difference) is { } next) return $"trade {next.Id} settles a period later in the ledger";
        if (Reversal(c.Before, c.B) is not null &&
            TradeOf(c, c.Now, -c.B.Difference) is { } now) return $"trade {now.Id} belongs to the period before";
        return null;
    }

    private string? PositionTypo(Case c)
    {
        if (Reversal(c.After, c.B) is not null) return $"the published figure for {c.B.AsOf:yyyy-MM-dd} looks wrong; it reverses next time";
        if (Reversal(c.Before, c.B) is not null) return "follows from a wrong published figure the period before";
        return null;
    }

    private string? Duplicate(Case c)
    {
        var twice = c.Trades.GroupBy(t => (t.Settles, t.Amount)).FirstOrDefault(g => g.Count() > 1 && Same(c.B.Difference, -g.Key.Amount));
        return twice is null ? null : $"trade {twice.First().Id} is in the ledger {twice.Count()} times";
    }

    private Break? Reversal(PeriodResult? other, Break b) =>
        other?.Breaks.FirstOrDefault(o => o.Security == b.Security && Same(o.Difference, -b.Difference));

    private Trade? TradeOf(Case c, PeriodResult p, decimal amount) =>
        c.Ledger.Between(p.From, p.To).FirstOrDefault(t => t.Security == c.B.Security && Same(t.Amount, amount));

    private bool Same(decimal a, decimal b) => Math.Abs(a - b) <= rules.Tolerance;

    public static bool OneSwapApart(decimal a, decimal b)
    {
        if (a == b || Math.Sign(a) != Math.Sign(b)) return false;
        var x = Math.Abs(a).ToString("0.##", CultureInfo.InvariantCulture);
        var y = Math.Abs(b).ToString("0.##", CultureInfo.InvariantCulture);
        if (x.Length != y.Length) return false;
        var differ = Enumerable.Range(0, x.Length).Where(i => x[i] != y[i]).ToList();
        return differ is [var i1, var i2] && i2 == i1 + 1 && x[i1] == y[i2] && x[i2] == y[i1];
    }
}
