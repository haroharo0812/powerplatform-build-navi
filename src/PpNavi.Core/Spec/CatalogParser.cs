using System.Globalization;
using System.Text.Json;
using PpNavi.Core.Models;

namespace PpNavi.Core.Spec;

/// <summary>Learn カタログ API（type=modules）の JSON を読む。</summary>
public static class CatalogParser
{
    public static List<LearnModule> Parse(string json, string product)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("modules", out var modules) || modules.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("カタログ JSON に modules がありません。");
        }

        var list = new List<LearnModule>();
        foreach (var item in modules.EnumerateArray())
        {
            var uid = Text(item, "uid");
            var title = Text(item, "title");
            var url = Text(item, "url");
            if (uid is null || title is null || url is null)
            {
                continue;
            }

            list.Add(new LearnModule
            {
                Uid = uid,
                Product = product,
                Title = HtmlText.Truncate(title, 400),
                Summary = HtmlText.ToPlain(Text(item, "summary"), 2000),
                Url = StripTracking(url),
                DurationMinutes = (int)Number(item, "duration_in_minutes"),
                Levels = Join(item, "levels"),
                Roles = Join(item, "roles"),
                Popularity = Number(item, "popularity"),
                LastModified = DateTime.TryParse(Text(item, "last_modified"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal, out var modified) ? modified : null,
            });
        }

        return list;
    }

    /// <summary>URL の計測用クエリ（?WT.mc_id=...）を外す。</summary>
    internal static string StripTracking(string url)
    {
        var index = url.IndexOf("?WT.", StringComparison.OrdinalIgnoreCase);
        return index > 0 ? url[..index] : url;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double Number(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return 0;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            _ => 0,
        };
    }

    private static string? Join(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var parts = value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()).ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}
