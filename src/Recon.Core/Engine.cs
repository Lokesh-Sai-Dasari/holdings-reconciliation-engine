namespace Recon.Core;

public sealed record PeriodResult(DateOnly From, DateOnly To, int Checked, decimal PublishedTotal, IReadOnlyList<Break> Breaks);

/// <summary>
/// Rebuilds each period's closing positions: last published position, plus trades that settled, minus what matured.
/// Every period starts from the published figure, so one error shows up in the period it happened and nowhere else.
/// </summary>
public sealed class Engine(Rules rules)
{
    public PeriodResult Run(Ledger ledger, DateOnly from, DateOnly to)
    {
        var expected = new Dictionary<string, decimal>();
        foreach (var p in ledger.On(from).Values)
            if (p.Maturity > to) expected[p.Security] = p.Amount;
        foreach (var t in ledger.Between(from, to))
        {
            var maturity = t.Maturity ?? (ledger.On(from).TryGetValue(t.Security, out var held) ? held.Maturity : null);
            if (maturity is { } m && m <= to) continue;
            expected[t.Security] = expected.GetValueOrDefault(t.Security) + t.Amount;
        }
        var published = ledger.On(to);
        var breaks = new List<Break>();
        var securities = expected.Keys.Union(published.Keys).Order(StringComparer.Ordinal).ToList();
        foreach (var s in securities)
        {
            var e = expected.GetValueOrDefault(s);
            var a = published.TryGetValue(s, out var p) ? p.Amount : 0;
            if (Math.Abs(a - e) > rules.Tolerance) breaks.Add(new Break(to, s, e, a));
        }
        return new PeriodResult(from, to, securities.Count, published.Values.Sum(p => p.Amount), breaks);
    }

    /// <summary>Every consecutive pair of dates, with a likely cause attached to each break.</summary>
    public List<PeriodResult> RunAll(Ledger ledger)
    {
        var dates = ledger.Dates.Where(d => d >= rules.From && d <= rules.To).ToList();
        var results = new List<PeriodResult>();
        for (var i = 1; i < dates.Count; i++) results.Add(Run(ledger, dates[i - 1], dates[i]));
        var explainer = new Explainer(rules);
        for (var i = 0; i < results.Count; i++)
            if (results[i].Breaks.Count > 0)
                results[i] = results[i] with
                {
                    Breaks = explainer.Explain(ledger, results[i], i > 0 ? results[i - 1] : null,
                                               i + 1 < results.Count ? results[i + 1] : null)
                };
        return results;
    }
}
