using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PpNavi.Core.Models;

namespace PpNavi.Core.Spec;

/// <summary>
/// リリース プランナー（releaseplans.microsoft.com/ja-JP/allreleaseplans/?page=N）の JSON を読む。
/// 1 ページ 100 件で、morerecords が false になるまでページ番号を進める。
/// 日本語版は機能名・説明が日本語で、提供地域（GeographicAreasDetails）と提供言語も入っている。
/// </summary>
public static partial class ReleasePlanParser
{
    public sealed record Page(List<ReleaseFeature> Features, bool MoreRecords, int TotalRecords);

    // 配列 ["Japan (4 2026)", ...] と、文字列化された "['Japan (4 2026)', ...]" の両方に対応する
    [GeneratedRegex(@"[""'](?<name>[^""'(]+?)\s*\((?<month>\d{1,2})\s+(?<year>\d{4})\)[""']")]
    private static partial Regex AreaItem();

    public static Page Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("リリース計画 JSON に results がありません。");
        }

        var more = root.TryGetProperty("morerecords", out var moreElement)
                   && (moreElement.ValueKind == JsonValueKind.True
                       || (moreElement.ValueKind == JsonValueKind.String && moreElement.GetString() == "true"));
        var total = 0;
        if (root.TryGetProperty("totalrecords", out var totalElement))
        {
            total = totalElement.ValueKind == JsonValueKind.Number
                ? totalElement.GetInt32()
                : int.TryParse(totalElement.GetString(), out var parsed) ? parsed : 0;
        }

        var list = new List<ReleaseFeature>();
        foreach (var item in results.EnumerateArray())
        {
            var id = Get(item, "Release Plan ID");
            var product = Get(item, "Product name");
            var name = Get(item, "Feature name");
            if (id is null || product is null || name is null)
            {
                continue;
            }

            list.Add(new ReleaseFeature
            {
                Id = id,
                ProductName = product,
                FeatureName = HtmlText.Truncate(name, 600),
                InvestmentArea = Get(item, "Investment area"),
                EnabledFor = Get(item, "Enabled for"),
                PreviewDate = ParseDate(Get(item, "Public preview date")),
                GaDate = ParseDate(Get(item, "GA date")),
                PreviewWave = Get(item, "Public Preview Release Wave"),
                GaWave = Get(item, "GA Release Wave"),
                BusinessValue = HtmlText.ToParagraphs(Get(item, "Business value"), 4000),
                FeatureDetails = HtmlText.ToParagraphs(Get(item, "Feature details"), 8000),
                JapanAvailability = FindArea(Get(item, "GeographicAreasDetails"), "Japan"),
                JapaneseAvailability = FindArea(Get(item, "LanguageAreasDetails"), "Japanese"),
                LastGitCommit = ParseDate(Get(item, "Last Gitcommit date")),
            });
        }

        return new Page(list, more, total);
    }

    /// <summary>["Japan (4 2026)", ...] から該当地域を「2026-04」の形で取り出す。</summary>
    internal static string? FindArea(string? text, string name)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        foreach (Match match in AreaItem().Matches(text))
        {
            if (string.Equals(match.Groups["name"].Value.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                var month = int.Parse(match.Groups["month"].Value, CultureInfo.InvariantCulture);
                return $"{match.Groups["year"].Value}-{month:00}";
            }
        }

        return null;
    }

    internal static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTime.TryParseExact(value.Trim(), ["MM/dd/yyyy", "M/d/yyyy", "yyyy-MM-dd"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    private static string? Get(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return null;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.GetRawText(),
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
