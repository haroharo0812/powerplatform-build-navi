using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using PpNavi.Core.Models;

namespace PpNavi.Core.Spec;

/// <summary>
/// Microsoft Learn のページ HTML から、更新日・説明・見出し・番号付き手順を取り出す。
/// 本文は &lt;main&gt; の中の、フィードバック欄（id="ms--feedback"）より前だけを見る。
/// 手順は「一番外側の &lt;ol&gt; の &lt;li&gt;」の先頭段落。入れ子の箇条・コード・表は含めない。
/// </summary>
public static partial class PageParser
{
    public const int MaxStepLength = 300;

    [GeneratedRegex(@"<meta\s+name=""(?<name>[^""]+)""\s+content=""(?<value>[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex Meta();

    [GeneratedRegex(@"<h1\b[^>]*>(?<text>.*?)</h1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex H1();

    [GeneratedRegex(@"<title>(?<text>.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TitleTag();

    [GeneratedRegex(@"<h(?<level>[23])\b(?<attrs>[^>]*)>(?<text>.*?)</h\k<level>>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Heading();

    [GeneratedRegex(@"<(?<close>/?)(?<tag>ol|ul|li|p|pre|table)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListTag();

    public static PageDetail Parse(string html)
    {
        var detail = new PageDetail();

        foreach (Match meta in Meta().Matches(html))
        {
            var value = WebUtility.HtmlDecode(meta.Groups["value"].Value).Trim();
            switch (meta.Groups["name"].Value.ToLowerInvariant())
            {
                case "description":
                    detail.Description ??= HtmlText.Truncate(value, 1000);
                    break;
                case "ms.date":
                    detail.MsDate ??= ParseDate(value);
                    break;
                case "updated_at":
                    detail.UpdatedAt ??= ParseDate(value);
                    break;
                case "original_content_git_url":
                    detail.GitUrl ??= value;
                    break;
            }
        }

        var content = MainContent(html);
        var h1 = H1().Match(content.Length > 0 ? content : html);
        if (h1.Success)
        {
            detail.Title = HtmlText.ToPlain(h1.Groups["text"].Value, 400);
        }
        else
        {
            var title = TitleTag().Match(html);
            if (title.Success)
            {
                detail.Title = HtmlText.ToPlain(title.Groups["text"].Value.Split('|')[0], 400);
            }
        }

        var headings = new List<(int Position, PageHeading Heading)>();
        foreach (Match match in Heading().Matches(content))
        {
            if (match.Groups["attrs"].Value.Contains("id=\"ms--", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var text = HtmlText.ToPlain(match.Groups["text"].Value, 400);
            if (text.Length == 0)
            {
                continue;
            }

            var heading = new PageHeading(int.Parse(match.Groups["level"].Value, CultureInfo.InvariantCulture), text);
            headings.Add((match.Index, heading));
            detail.Headings.Add(heading);
        }

        ExtractSteps(content, headings, detail.Steps);
        return detail;
    }

    /// <summary>&lt;main&gt; の中身のうち、フィードバック欄より前。main が無ければ全体。</summary>
    internal static string MainContent(string html)
    {
        var start = html.IndexOf("<main", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return html;
        }

        var end = html.IndexOf("</main>", start, StringComparison.OrdinalIgnoreCase);
        var main = end < 0 ? html[start..] : html[start..end];

        foreach (var marker in new[] { "id=\"ms--feedback\"", "id=\"ms--additional-resources" })
        {
            var cut = main.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (cut > 0)
            {
                // 印の付いた見出しタグの開始位置まで戻す
                var tagStart = main.LastIndexOf('<', cut);
                main = main[..(tagStart > 0 ? tagStart : cut)];
            }
        }

        return main;
    }

    private static void ExtractSteps(string content, List<(int Position, PageHeading Heading)> headings, List<PageStep> steps)
    {
        var stack = new List<string>();
        var capturing = false;
        var captureStart = 0;
        var captureDepth = 0;
        string? captureHeading = null;

        foreach (Match match in ListTag().Matches(content))
        {
            var tag = match.Groups["tag"].Value.ToLowerInvariant();
            var isClose = match.Groups["close"].Value == "/";

            if (capturing && stack.Count == captureDepth)
            {
                var ends = (!isClose && tag is "ol" or "ul" or "pre" or "table")
                           || (isClose && tag == "li")
                           || (isClose && tag == "p");
                if (ends)
                {
                    var text = HtmlText.ToPlain(content[captureStart..match.Index], MaxStepLength);
                    // 段落が閉じても中身が空なら、次の段落まで待つ
                    if (text.Length > 0 || !(isClose && tag == "p"))
                    {
                        if (text.Length > 0)
                        {
                            steps.Add(new PageStep(captureHeading, text));
                        }

                        capturing = false;
                    }
                }
            }

            switch (tag)
            {
                case "ol" or "ul" when !isClose:
                    stack.Add(tag);
                    break;
                case "ol" or "ul":
                    var index = stack.LastIndexOf(tag);
                    if (index >= 0)
                    {
                        stack.RemoveRange(index, stack.Count - index);
                    }

                    break;
                case "li" when !isClose:
                    // 一番外側の番号付きリストの項目だけを手順として拾う
                    if (stack is ["ol"])
                    {
                        capturing = true;
                        captureStart = match.Index + match.Length;
                        captureDepth = stack.Count;
                        captureHeading = headings.LastOrDefault(h => h.Position < match.Index).Heading?.Text;
                    }

                    break;
            }
        }
    }

    private static DateTime? ParseDate(string value)
    {
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date))
        {
            return date;
        }

        if (DateTime.TryParseExact(value, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            return date;
        }

        return null;
    }
}
