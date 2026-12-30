using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Recon.Core;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var smoke = args.Contains("--smoke");
var rules = Rules.Load("rules.json");
if (smoke) rules = rules with { From = new(2026, 11, 1) };
Directory.CreateDirectory("out");
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("holdings-reconciliation-engine/1.0");
var (positions, trades) = await new Feeds("data", http).LoadAsync(rules.From, rules.To);

switch (args.FirstOrDefault())
{
    case "run": Reconcile(); break;
    case "test-with-mistakes": TestWithMistakes(); break;
    default: Console.WriteLine("usage: run [--smoke] | test-with-mistakes [--smoke]"); return 2;
}
return 0;

void Reconcile()
{
    var clock = Stopwatch.StartNew();
    var results = new Engine(rules).RunAll(new Ledger(positions, trades));
    var seconds = clock.Elapsed.TotalSeconds;
    using (var store = new Store("out/recon.db")) store.Save(results);
    var breaks = results.SelectMany(r => r.Breaks).ToList();
    var last = results[^1];
    var summary = new
    {
        periods = results.Count, first = results[0].From, last = last.To, positions_checked = results.Sum(r => r.Checked),
        breaks = breaks.Count, trades = trades.Count(t => t.Settles > results[0].From),
        gross_traded = trades.Where(t => t.Settles > results[0].From).Sum(t => Math.Abs(t.Amount)),
        largest_published_total = results.Max(r => r.PublishedTotal), last_published_total = last.PublishedTotal, seconds
    };
    Write("out/summary.json", summary);
    var csv = new StringBuilder("as_of,security,expected,published,difference,cause,detail\n");
    foreach (var b in breaks) csv.AppendLine($"{b.AsOf:yyyy-MM-dd},{b.Security},{b.Expected},{b.Published},{b.Difference},{b.Cause},\"{b.Detail}\"");
    File.WriteAllText("out/breaks.csv", csv.ToString());
}

// Random weeks, random trades, one kind of mistake at a time; then five mistakes in the same week.
void TestWithMistakes()
{
    var dates = new Ledger(positions, trades).Dates;
    var engine = new Engine(rules);
    var rng = new Random(20261230);
    var perKind = smoke ? 10 : 300;
    var tables = new Dictionary<string, object>();
    foreach (var together in new[] { 1, 5 })
    {
        var rows = new SortedDictionary<string, (int planted, int noticed, int named)>(StringComparer.Ordinal);
        foreach (var kind in Mistakes.Kinds) rows[kind] = default;
        var wrong = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var extra = 0;
        while (rows.Values.Any(r => r.planted < perKind))
        {
            var i = rng.Next(1, dates.Count - 2);
            var window = dates.Skip(i - 1).Take(4).ToHashSet();
            var p = positions.Where(x => window.Contains(x.AsOf)).ToList();
            var t = trades.Where(x => x.Settles > dates[i - 1] && x.Settles <= dates[i + 2]).ToList();
            var touched = new HashSet<string>();
            var planted = new List<(string kind, string[] where)>();
            for (var k = 0; k < together; k++)
            {
                var open = rows.Where(r => r.Value.planted + planted.Count(x => x.kind == r.Key) < perKind).Select(r => r.Key).ToList();
                if (open.Count == 0) break;
                var kind = open[rng.Next(open.Count)];
                if (Mistakes.Plant(kind, p, t, dates[i], dates[i + 1], dates[i + 2], rng, touched) is not { } where) continue;
                planted.Add((kind, where));
                touched.UnionWith(where);
            }
            if (planted.Count == 0) continue;
            var breaks = engine.RunAll(new Ledger(p, t)).SelectMany(r => r.Breaks).ToList();
            extra += breaks.Count(b => !touched.Contains(b.Security));
            foreach (var (kind, where) in planted)
            {
                var mine = breaks.Where(b => where.Contains(b.Security)).ToList();
                var r = rows[kind];
                var named = mine.Count > 0 && mine.All(b => b.Cause == kind);
                rows[kind] = (r.planted + 1, r.noticed + (mine.Count > 0 ? 1 : 0), r.named + (named ? 1 : 0));
                if (!named)
                {
                    var key = $"{kind} -> {(mine.Count == 0 ? "not noticed" : string.Join(" + ", mine.Select(b => b.Cause).Distinct().Order()))}";
                    wrong[key] = wrong.GetValueOrDefault(key) + 1;
                }
            }
        }
        tables[$"{together}_per_week"] = new
        {
            kinds = rows.ToDictionary(r => r.Key, r => new { r.Value.planted, r.Value.noticed, r.Value.named }),
            planted = rows.Values.Sum(r => r.planted), noticed = rows.Values.Sum(r => r.noticed), named = rows.Values.Sum(r => r.named),
            breaks_in_untouched_securities = extra, not_named = wrong
        };
    }
    Write("out/mistakes.json", tables);
}

static void Write(string path, object value)
{
    var json = JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    File.WriteAllText(path, json);
    Console.WriteLine(json);
}
