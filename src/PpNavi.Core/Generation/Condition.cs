namespace PpNavi.Core.Generation;

/// <summary>
/// 手順テンプレートの when: 条件。
/// <list type="bullet">
/// <item><c>storage=sharepoint</c> … 質問 storage の答えが sharepoint</item>
/// <item><c>notify=teams,both</c> … どちらか（OR）</item>
/// <item><c>license!=m365</c> … m365 以外</item>
/// <item><c>feature=CLOUD_FLOW</c> … 手順書に機能群 CLOUD_FLOW が含まれる</item>
/// <item><c>a=x;b=y</c> … 両方（AND）</item>
/// </list>
/// </summary>
public sealed class Condition
{
    public const string FeatureKey = "feature";

    private Condition(IReadOnlyList<Clause> clauses) => Clauses = clauses;

    public IReadOnlyList<Clause> Clauses { get; }

    public static Condition Always { get; } = new([]);

    public sealed record Clause(string Key, bool Negate, IReadOnlyList<string> Values);

    public static Condition Parse(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return Always;
        }

        var clauses = new List<Clause>();
        foreach (var raw in expression.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var negate = raw.Contains("!=", StringComparison.Ordinal);
            var parts = raw.Split(negate ? "!=" : "=", 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                throw new FormatException($"条件の書式が不正です: 「{raw}」（例: storage=sharepoint）");
            }

            var values = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (values.Length == 0)
            {
                throw new FormatException($"条件に値がありません: 「{raw}」");
            }

            clauses.Add(new Clause(parts[0], negate, values));
        }

        return new Condition(clauses);
    }

    /// <summary>選択内容に当てはまるか。</summary>
    public bool Evaluate(IReadOnlyDictionary<string, string> choices, IReadOnlySet<string> features)
    {
        foreach (var clause in Clauses)
        {
            bool hit;
            if (string.Equals(clause.Key, FeatureKey, StringComparison.OrdinalIgnoreCase))
            {
                hit = clause.Values.Any(features.Contains);
            }
            else
            {
                hit = choices.TryGetValue(clause.Key, out var answer)
                      && clause.Values.Any(v => string.Equals(v, answer, StringComparison.OrdinalIgnoreCase));
            }

            if (hit == clause.Negate)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>条件が参照する質問・選択肢・機能群がマスタに存在するかを調べる。</summary>
    public IEnumerable<string> Validate(Models.MasterData master)
    {
        foreach (var clause in Clauses)
        {
            if (string.Equals(clause.Key, FeatureKey, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var value in clause.Values.Where(v => master.FindFeature(v) is null))
                {
                    yield return $"条件の機能群「{value}」がありません";
                }

                continue;
            }

            var question = master.FindQuestion(clause.Key);
            if (question is null)
            {
                yield return $"条件の質問「{clause.Key}」がありません";
                continue;
            }

            foreach (var value in clause.Values.Where(v => question.Find(v) is null))
            {
                yield return $"条件の選択肢「{clause.Key}={value}」がありません";
            }
        }
    }
}
