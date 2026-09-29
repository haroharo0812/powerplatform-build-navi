using System.Globalization;
using System.Text.Json;

namespace PpNavi.Core.Spec;

/// <summary>Microsoft Learn 検索 API の 1 件。</summary>
public sealed record LearnSearchHit(string Title, string Url, string? Description, DateTime? LastUpdated, string? Category,
    IReadOnlyList<string> Products);

/// <summary>
/// Microsoft Learn 検索 API（https://learn.microsoft.com/api/search?search=…&amp;locale=ja-jp）の JSON を読む。
/// 認証不要の公開 API。results[] に title / url / description / lastUpdatedDate / category / products がある。
/// </summary>
public static class LearnSearchParser
{
    public static List<LearnSearchHit> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("検索結果の JSON に results がありません。");
        }

        var list = new List<LearnSearchHit>();
        foreach (var item in results.EnumerateArray())
        {
            var title = Text(item, "title");
            var url = Text(item, "url");
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            var products = new List<string>();
            if (item.TryGetProperty("products", out var array) && array.ValueKind == JsonValueKind.Array)
            {
                products.AddRange(array.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.String).Select(p => p.GetString()!));
            }

            DateTime? updated = DateTime.TryParse(Text(item, "lastUpdatedDate"), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal, out var date) ? date : null;
            list.Add(new LearnSearchHit(HtmlText.ToPlain(title, 400), url.Trim(), HtmlText.ToPlain(Text(item, "description"), 1000),
                updated, Text(item, "category"), products));
        }

        return list;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
