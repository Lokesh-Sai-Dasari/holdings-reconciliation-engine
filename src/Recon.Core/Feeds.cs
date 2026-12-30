using System.Globalization;
using System.Text.Json;

namespace Recon.Core;

/// <summary>Downloads and reads the three public feeds. Files are kept in the data folder and fetched only once.</summary>
public sealed class Feeds(string folder, HttpClient http)
{
    private const string Fed = "https://markets.newyorkfed.org/api";
    private const string Auctions = "https://www.treasurydirect.gov/TA_WS/securities/search?dateFieldName=issueDate&format=json";

    public async Task<(List<Position>, List<Trade>)> LoadAsync(DateOnly from, DateOnly to)
    {
        Directory.CreateDirectory(folder);
        using var list = await Get($"{Fed}/soma/asofdates/list.json", $"dates_{to:yyyyMMdd}.json");
        var dates = list.RootElement.GetProperty("soma").GetProperty("asOfDates").EnumerateArray()
            .Select(d => Day(d.GetString()!)).Where(d => d >= from && d <= to).Order().ToList();
        var positions = new List<Position>();
        foreach (var chunk in dates.Chunk(4))
            foreach (var part in await Task.WhenAll(chunk.Select(Holdings))) positions.AddRange(part);
        var trades = new List<Trade>();
        for (var start = from.AddDays(-14); start <= to; start = start.AddDays(30))  // the API refuses long ranges
            trades.AddRange(await Operations(start, Min(start.AddDays(29), to)));
        for (var year = from.Year; year <= to.Year; year++)
            trades.AddRange(await AuctionAwards(new(year, 1, 1), Min(new(year, 12, 31), to)));
        return (positions, trades);
    }

    private async Task<List<Position>> Holdings(DateOnly d)
    {
        using var doc = await Get($"{Fed}/soma/tsy/get/all/asof/{d:yyyy-MM-dd}.json", $"holdings_{d:yyyyMMdd}.json");
        return ReadHoldings(doc.RootElement);
    }

    public static List<Position> ReadHoldings(JsonElement root) =>
        [.. root.GetProperty("soma").GetProperty("holdings").EnumerateArray().Select(h =>
            new Position(Day(Text(h, "asOfDate")), Text(h, "cusip"), Money(Text(h, "parValue")), Day(Text(h, "maturityDate"))))];

    private async Task<List<Trade>> Operations(DateOnly a, DateOnly b)
    {
        using var doc = await Get($"{Fed}/tsy/all/results/details/search.json?startDate={a:yyyy-MM-dd}&endDate={b:yyyy-MM-dd}",
                                  $"trades_{a:yyyyMMdd}_{b:yyyyMMdd}.json");
        return ReadOperations(doc.RootElement);
    }

    public static List<Trade> ReadOperations(JsonElement root)
    {
        var trades = new List<Trade>();
        foreach (var op in root.GetProperty("treasury").GetProperty("auctions").EnumerateArray())
        {
            if (!op.TryGetProperty("details", out var lines) || lines.ValueKind != JsonValueKind.Array) continue;
            var sign = Text(op, "operationDirection") switch { "P" => 1, "S" => -1, var x => throw new InvalidDataException($"direction {x}") };
            foreach (var line in lines.EnumerateArray())
                if (Money(Text(line, "parAmountAccepted")) is > 0 and var amount)
                    trades.Add(new Trade($"{Text(op, "operationId")}/{Text(line, "cusip")}", Day(Text(op, "settlementDate")),
                                         Text(line, "cusip"), sign * amount, null, "market operation"));
        }
        return trades;
    }

    private async Task<List<Trade>> AuctionAwards(DateOnly a, DateOnly b)
    {
        using var doc = await Get($"{Auctions}&startDate={a:yyyy-MM-dd}&endDate={b:yyyy-MM-dd}", $"auctions_{a:yyyy}_{b:yyyyMMdd}.json");
        return ReadAuctions(doc.RootElement);
    }

    public static List<Trade> ReadAuctions(JsonElement root) =>
        [.. from x in root.EnumerateArray()
            let amount = Money(Text(x, "somaNoncompetitiveParAwarded"))
            where amount > 0
            select new Trade($"AUCTION {Text(x, "cusip")} {Text(x, "issueDate")[..10]}", Day(Text(x, "issueDate")),
                             Text(x, "cusip"), amount, Day(Text(x, "maturityDate")), "treasury auction")];

    private async Task<JsonDocument> Get(string url, string file)
    {
        var path = Path.Combine(folder, file);
        if (!File.Exists(path))
        {
            var bytes = await http.GetByteArrayAsync(url);
            await File.WriteAllBytesAsync(path + ".part", bytes);
            File.Move(path + ".part", path, true);
        }
        await using var s = File.OpenRead(path);
        return await JsonDocument.ParseAsync(s);
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";
    private static DateOnly Day(string s) => DateOnly.ParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static decimal Money(string s) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0;
}
