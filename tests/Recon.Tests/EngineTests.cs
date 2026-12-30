using System.Text.Json;
using Recon.Core;

namespace Recon.Tests;

public class EngineTests
{
    static readonly DateOnly W0 = new(2026, 1, 7), W1 = new(2026, 1, 14), W2 = new(2026, 1, 21), Far = new(2030, 1, 1);
    static readonly Rules R = new(1, W0, W2, 
        ["wrong security", "late trade", "position typo", "wrong sign", "duplicate trade", "digits swapped", "missing trade"]);

    static List<Position> Positions(decimal a1 = 150, decimal a2 = 150) =>
    [
        new(W0, "A", 100, Far), new(W1, "A", a1, Far), new(W2, "A", a2, Far),
        new(W0, "B", 700, Far), new(W1, "B", 700, Far), new(W2, "B", 700, Far),
        new(W0, "OLD", 40, W1)
    ];
    static List<Trade> Trades(decimal amount = 50) => [new("t1", new(2026, 1, 9), "A", amount, Far, "x")];
    static List<Break> Breaks(List<Position> p, List<Trade> t) => [.. new Engine(R).RunAll(new Ledger(p, t)).SelectMany(r => r.Breaks)];

    [Fact] public void A_clean_ledger_has_no_breaks_and_matured_securities_drop_out() => Assert.Empty(Breaks(Positions(), Trades()));

    [Fact]
    public void Settlement_on_the_closing_date_counts_and_on_the_opening_date_does_not()
    {
        Assert.Empty(Breaks(Positions(), [new("t", W1, "A", 50, Far, "x")]));
        Assert.NotEmpty(Breaks(Positions(), [new("t", W0, "A", 50, Far, "x")]));
    }

    [Fact]
    public void Missing_trade_is_named_and_stays_in_its_own_week()
    {
        var b = Assert.Single(Breaks(Positions(), []));
        Assert.Equal((W1, "A", 50m, "missing trade"), (b.AsOf, b.Security, b.Difference, b.Cause));
    }

    [Fact] public void Duplicate_is_named() => Assert.Equal("duplicate trade", Assert.Single(Breaks(Positions(), [.. Trades(), .. Trades()])).Cause);
    [Fact] public void Wrong_sign_is_named() => Assert.Equal("wrong sign", Assert.Single(Breaks(Positions(), Trades(-50))).Cause);
    [Fact] public void Swapped_digits_are_named() => Assert.Equal("digits swapped", Assert.Single(Breaks(Positions(152, 152), Trades(25))).Cause);

    [Fact]
    public void Late_trade_is_named_in_both_weeks()
    {
        var b = Breaks(Positions(), [new("t1", new(2026, 1, 15), "A", 50, Far, "x")]);
        Assert.Equal(["late trade", "late trade"], b.Select(x => x.Cause));
    }

    [Fact]
    public void Wrong_published_figure_is_named_in_both_weeks()
    {
        var b = Breaks(Positions(a1: 510), Trades());
        Assert.Equal(["position typo", "position typo"], b.Select(x => x.Cause));
    }

    [Fact]
    public void Trade_booked_to_another_security_is_named_on_both_sides()
    {
        var b = Breaks(Positions(), [new("t1", new(2026, 1, 9), "B", 50, Far, "x")]);
        Assert.Equal(["wrong security", "wrong security"], b.Select(x => x.Cause));
    }

    [Theory]
    [InlineData(1234, 1324, true)] [InlineData(1234, 1234, false)] [InlineData(1234, 4231, false)]
    [InlineData(1234, 1235, false)] [InlineData(-1234, 1324, false)] [InlineData(12, 123, false)]
    public void Swap_check(int a, int b, bool expected) => Assert.Equal(expected, Explainer.OneSwapApart(a, b));

    [Fact]
    public void Saving_twice_leaves_no_duplicates()
    {
        var path = Path.GetTempFileName();
        var results = new Engine(R).RunAll(new Ledger(Positions(), []));
        using (var s = new Store(path)) { s.Save(results); s.Save(results); Assert.Equal((2L, 1L), (s.Count("periods"), s.Count("breaks"))); }
        File.Delete(path);
    }

    [Fact]
    public void Sales_are_negative_and_unfilled_lines_are_skipped()
    {
        var json = """{"treasury":{"auctions":[{"operationId":"X","operationDirection":"S","settlementDate":"2026-01-09","details":[{"cusip":"A","parAmountAccepted":"25"},{"cusip":"B","parAmountAccepted":"0"}]},{"operationId":"Y","operationDirection":"P","settlementDate":"2026-01-09"}]}}""";
        var t = Assert.Single(Feeds.ReadOperations(JsonDocument.Parse(json).RootElement));
        Assert.Equal(-25, t.Amount);
    }

    [Fact]
    public void Unknown_cause_in_the_rules_is_an_error() =>
        Assert.Throws<InvalidDataException>(() => new Engine(R with { Causes = ["typo"] }).RunAll(new Ledger(Positions(), [])));
}
