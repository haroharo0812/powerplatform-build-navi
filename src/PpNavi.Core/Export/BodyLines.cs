using System.Text.RegularExpressions;

namespace PpNavi.Core.Export;

/// <summary>
/// 手順本文（「1. …」の番号付き行と、字下げした継続行）を構造に分ける。
/// 番号の無い行は段落として扱う。
/// </summary>
public static partial class BodyLines
{
    public sealed record Item(bool Numbered, string Text, List<string> SubLines);

    [GeneratedRegex(@"^(?<num>\d+)[\.\)．]\s*(?<text>.*)$")]
    private static partial Regex Numbered();

    public static List<Item> Parse(string body)
    {
        var items = new List<Item>();
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Trim().Length == 0)
            {
                continue;
            }

            var indented = raw.StartsWith(' ') || raw.StartsWith('\t') || raw.StartsWith('　');
            if (indented && items.Count > 0)
            {
                items[^1].SubLines.Add(raw.Trim());
                continue;
            }

            var match = Numbered().Match(raw.Trim());
            items.Add(match.Success
                ? new Item(true, match.Groups["text"].Value.Trim(), [])
                : new Item(false, raw.Trim(), []));
        }

        return items;
    }
}
