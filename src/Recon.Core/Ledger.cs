namespace Recon.Core;

/// <summary>Everything needed to reconcile: published positions by date, and trades in settlement order.</summary>
public sealed class Ledger
{
    private readonly SortedList<DateOnly, Dictionary<string, Position>> _positions = [];
    private readonly List<Trade> _trades;
    private readonly DateOnly[] _settles;

    public Ledger(IEnumerable<Position> positions, IEnumerable<Trade> trades)
    {
        foreach (var day in positions.GroupBy(p => p.AsOf))
            _positions[day.Key] = day.ToDictionary(p => p.Security);
        _trades = [.. trades.OrderBy(t => t.Settles).ThenBy(t => t.Id, StringComparer.Ordinal)];
        _settles = [.. _trades.Select(t => t.Settles)];
    }

    public IList<DateOnly> Dates => _positions.Keys;
    public IReadOnlyList<Trade> Trades => _trades;
    public IReadOnlyDictionary<string, Position> On(DateOnly date) => _positions[date];

    /// <summary>Trades settling after <paramref name="after"/>, up to and including <paramref name="until"/>.</summary>
    public IEnumerable<Trade> Between(DateOnly after, DateOnly until)
    {
        for (var i = FirstAfter(after); i < _trades.Count && _trades[i].Settles <= until; i++) yield return _trades[i];
    }

    private int FirstAfter(DateOnly date)
    {
        int lo = 0, hi = _settles.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (_settles[mid] <= date) lo = mid + 1; else hi = mid;
        }
        return lo;
    }
}
