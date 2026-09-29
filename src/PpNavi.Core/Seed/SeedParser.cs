using System.Text;
using System.Text.RegularExpressions;

namespace PpNavi.Core.Seed;

/// <summary>seed テキストの 1 ブロック（@kind KEY から次の @ まで）。</summary>
public sealed class SeedBlock
{
    public required string Kind { get; init; }
    public required string Key { get; init; }
    public required string FileName { get; init; }
    public int LineNumber { get; init; }
    public Dictionary<string, string> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string Location => $"{FileName}:{LineNumber}";

    public string? Get(string name)
    {
        if (!Fields.TryGetValue(name, out var value))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

/// <summary>
/// 手順テンプレートなどを書く独自の簡易テキスト形式の読み取り。
/// <code>
/// @step CANVAS_APP.create      ← ブロックの開始（種類とキー）
/// title: アプリを作成する       ← 「項目名: 値」
/// body:                        ← 値を次の行から書くと複数行になる
/// 1. ...
/// # 行頭が # の行はコメント
/// </code>
/// 項目名は行頭の半角英小文字と _ だけで、直後に「:」が来るもの。
/// 本文の行は番号や記号で始まるので項目名と取り違えない。
/// </summary>
public static partial class SeedParser
{
    [GeneratedRegex(@"^@(?<kind>[a-z]+)\s+(?<key>\S+)\s*$")]
    private static partial Regex BlockHeader();

    [GeneratedRegex(@"^(?<name>[a-z_]+):(?:\s(?<value>.*)|)$")]
    private static partial Regex FieldLine();

    public static List<SeedBlock> Parse(string text, string fileName, List<string> errors)
    {
        var blocks = new List<SeedBlock>();
        SeedBlock? current = null;
        string? currentField = null;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var lineNumber = i + 1;

            if (line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('@'))
            {
                var header = BlockHeader().Match(line);
                if (!header.Success)
                {
                    errors.Add($"{fileName}:{lineNumber}: ブロックの開始行の書式が不正です: {line}");
                    current = null;
                    currentField = null;
                    continue;
                }

                FinishBlock(current);
                current = new SeedBlock
                {
                    Kind = header.Groups["kind"].Value,
                    Key = header.Groups["key"].Value,
                    FileName = fileName,
                    LineNumber = lineNumber,
                };
                blocks.Add(current);
                currentField = null;
                continue;
            }

            if (current is null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    errors.Add($"{fileName}:{lineNumber}: ブロックの外に文字があります: {line}");
                }

                continue;
            }

            var field = FieldLine().Match(line);
            if (field.Success)
            {
                currentField = field.Groups["name"].Value;
                if (current.Fields.ContainsKey(currentField))
                {
                    errors.Add($"{fileName}:{lineNumber}: 項目「{currentField}」が重複しています（{current.Kind} {current.Key}）");
                }

                current.Fields[currentField] = field.Groups["value"].Value.TrimEnd();
                continue;
            }

            if (currentField is null)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    errors.Add($"{fileName}:{lineNumber}: 項目名の無い行です: {line}");
                }

                continue;
            }

            // 継続行: 直前の項目に改行でつなぐ（空行も段落区切りとして残す）
            var existing = current.Fields[currentField];
            current.Fields[currentField] = existing.Length == 0 ? line.TrimEnd() : existing + "\n" + line.TrimEnd();
        }

        FinishBlock(current);
        return blocks;
    }

    /// <summary>複数行の値の末尾の空行を落とす。</summary>
    private static void FinishBlock(SeedBlock? block)
    {
        if (block is null)
        {
            return;
        }

        foreach (var name in block.Fields.Keys.ToList())
        {
            block.Fields[name] = block.Fields[name].Trim('\n').TrimEnd();
        }
    }

    /// <summary>フォルダー内の *.txt を名前順に読み、内容のハッシュ（変更検知用）も返す。</summary>
    public static (List<SeedBlock> Blocks, string Hash) ParseDirectory(string directory, List<string> errors)
    {
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"seed フォルダーが見つかりません: {directory}");
        }

        var blocks = new List<SeedBlock>();
        using var sha = System.Security.Cryptography.SHA256.Create();
        var all = new StringBuilder();
        foreach (var path in Directory.GetFiles(directory, "*.txt").OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            all.Append(Path.GetFileName(path)).Append('\n').Append(text).Append('\n');
            blocks.AddRange(Parse(text, Path.GetFileName(path), errors));
        }

        var hash = Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())));
        return (blocks, hash);
    }
}
