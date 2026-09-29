using System.Net;
using System.Text.RegularExpressions;

namespace PpNavi.Core.Spec;

/// <summary>HTML 断片から読める文字だけを取り出す小道具。</summary>
public static partial class HtmlText
{
    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<br\s*/?>|</(p|li|div|h[1-6]|tr)>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemStart();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    /// <summary>
    /// 文中で使われる装飾タグ。外すときに空白を入れない（「、&lt;strong&gt;ホーム&lt;/strong&gt;を」→「、ホームを」）。
    /// Microsoft の日本語表記は「クラウド フロー」のように語の間に空白を入れるため、元からある空白は詰めない。
    /// </summary>
    [GeneratedRegex(@"</?(a|b|strong|em|i|u|span|code|kbd|sup|sub|mark|abbr|small)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex InlineTag();

    [GeneratedRegex(@"[ \t 　]*\n[ \t 　\n]*")]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"[ \t ]+")]
    private static partial Regex InlineSpaces();

    [GeneratedRegex(@"[ \t \r\n]+")]
    private static partial Regex Spaces();

    /// <summary>タグを外して 1 行にまとめる（連続する空白は 1 つに）。</summary>
    public static string ToPlain(string? html, int maxLength = 0)
    {
        if (string.IsNullOrEmpty(html))
        {
            return "";
        }

        var text = ScriptOrStyle().Replace(html, " ");
        text = InlineTag().Replace(text, "");
        text = Tag().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = Spaces().Replace(text, " ").Trim();
        return Truncate(text, maxLength);
    }

    /// <summary>段落・箇条の区切りを改行として残しながらタグを外す。</summary>
    public static string ToParagraphs(string? html, int maxLength = 0)
    {
        if (string.IsNullOrEmpty(html))
        {
            return "";
        }

        var text = ScriptOrStyle().Replace(html, " ");
        text = BlockEnd().Replace(text, "\n");
        text = ListItemStart().Replace(text, "・");
        text = InlineTag().Replace(text, "");
        text = Tag().Replace(text, " ");
        text = WebUtility.HtmlDecode(text);
        text = InlineSpaces().Replace(text, " ");
        text = LineBreaks().Replace(text, "\n").Trim();
        text = string.Join("\n", text.Split('\n').Select(line => line.Trim()));
        return Truncate(text, maxLength);
    }

    public static string Truncate(string text, int maxLength)
    {
        if (maxLength <= 0 || text.Length <= maxLength)
        {
            return text;
        }

        return text[..(maxLength - 1)] + "…";
    }
}
