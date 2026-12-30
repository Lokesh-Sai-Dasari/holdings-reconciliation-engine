namespace Recon.Core;

/// <summary>Plants one realistic bookkeeping mistake in a clean ledger, to find out whether the engine notices.</summary>
public static class Mistakes
{
    public static readonly string[] Kinds =
        ["missing trade", "duplicate trade", "wrong security", "late trade", "digits swapped", "wrong sign", "position typo"];

    /// <summary>Changes the lists in place. Returns the securities it touched, or null if this pick cannot carry the mistake.</summary>
    public static string[]? Plant(string kind, List<Position> positions, List<Trade> trades, DateOnly from, DateOnly to,
                                  DateOnly next, Random rng, IReadOnlySet<string>? avoid = null)
    {
        avoid ??= new HashSet<string>();
        var alive = positions.Where(p => p.AsOf == to).ToDictionary(p => p.Security);
        if (kind == "position typo")
        {
            var pick = alive.Values.Where(p => p.Maturity > next && p.Amount > 0 && !avoid.Contains(p.Security)).ToList();
            if (pick.Count == 0) return null;
            var p = pick[rng.Next(pick.Count)];
            if (SwapDigits(p.Amount, rng) is not { } wrong) return null;
            positions[positions.IndexOf(p)] = p with { Amount = wrong };
            return [p.Security];
        }
        var options = trades.Where(t => t.Settles > from && t.Settles <= to && t.Amount != 0 && !avoid.Contains(t.Security)).ToList();
        if (options.Count == 0) return null;
        var t = options[rng.Next(options.Count)];
        var at = trades.IndexOf(t);
        switch (kind)
        {
            case "missing trade": trades.RemoveAt(at); break;
            case "duplicate trade": trades.Add(t); break;
            case "late trade": trades[at] = t with { Settles = to.AddDays(1) }; break;
            case "wrong sign": trades[at] = t with { Amount = -t.Amount }; break;
            case "digits swapped":
                if (SwapDigits(t.Amount, rng) is not { } amount) return null;
                trades[at] = t with { Amount = amount };
                break;
            case "wrong security":
                var others = alive.Values.Where(p => p.Security != t.Security && !avoid.Contains(p.Security)).ToList();
                var o = others[rng.Next(others.Count)];
                trades[at] = t with { Security = o.Security, Maturity = o.Maturity };
                return [t.Security, o.Security];
            default: throw new ArgumentException(kind);
        }
        return [t.Security];
    }

    private static decimal? SwapDigits(decimal amount, Random rng)
    {
        var s = Math.Abs(amount).ToString("0").ToCharArray();
        var spots = Enumerable.Range(0, s.Length - 1).Where(i => s[i] != s[i + 1] && !(i == 0 && s[1] == '0')).ToList();
        if (spots.Count == 0) return null;
        var at = spots[rng.Next(spots.Count)];
        (s[at], s[at + 1]) = (s[at + 1], s[at]);
        return Math.Sign(amount) * decimal.Parse(new string(s));
    }
}
