using System.Text.Json;
using PpNavi.Core.Models;

namespace PpNavi.Core.Spec;

/// <summary>
/// Microsoft Learn の目次（toc.json）を平らな一覧にする。
/// 形式: { "items": [ { "toc_title": "...", "href": "...", "children": [ ... ] } ] }
/// href の無い項目は見出し（グループ）なので、パンくずにだけ使う。
/// 同じページが目次の複数個所に出てくる場合は最初の 1 件だけ残す。
/// </summary>
public static class TocParser
{
    public static List<TocEntry> Parse(string json, string tocPath)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<TocEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("items", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("目次 JSON に items がありません。");
        }

        Walk(items, tocPath, [], 0, result, seen);
        return result;
    }

    private static void Walk(JsonElement items, string tocPath, List<string> path, int depth,
        List<TocEntry> result, HashSet<string> seen)
    {
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var title = GetString(item, "toc_title")?.Trim() ?? "";
            var href = GetString(item, "href");
            var key = LearnUrls.NormalizeKey(href, tocPath);

            path.Add(title);
            if (key is not null && title.Length > 0 && seen.Add(key))
            {
                result.Add(new TocEntry(key, title, string.Join(" > ", path.Where(p => p.Length > 0)), depth,
                    LearnUrls.PageUrl(key)));
            }

            if (item.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                Walk(children, tocPath, path, depth + 1, result, seen);
            }

            path.RemoveAt(path.Count - 1);
        }
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
