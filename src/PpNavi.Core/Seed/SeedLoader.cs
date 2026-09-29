using System.Text.RegularExpressions;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;

namespace PpNavi.Core.Seed;

/// <summary>seed ブロックをマスタ（<see cref="MasterData"/>）に組み立て、整合性を検査する。</summary>
public static partial class SeedLoader
{
    private static readonly Dictionary<string, string[]> AllowedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["feature"] = ["brand", "name", "sort", "selectable", "summary", "license", "premium", "release", "catalog", "whatsnew", "requires", "keywords"],
        ["casesource"] = ["name", "toc", "include", "sort"],
        ["source"] = ["name", "feature", "toc", "sort"],
        ["question"] = ["text", "sort", "help"],
        ["choice"] = ["text", "default", "adds", "premium", "sort"],
        ["rule"] = ["level", "when", "message"],
        ["step"] = ["phase", "sort", "title", "when", "doc", "minutes", "body", "check"],
        ["scenario"] = ["category", "name", "sort", "features", "presets", "summary", "effect"],
        ["sstep"] = ["feature", "phase", "sort", "title", "when", "doc", "minutes", "body", "check"],
    };

    [GeneratedRegex(@"^[a-z0-9][a-z0-9\-]*(/[a-z0-9][a-z0-9\-\.]*)*$")]
    private static partial Regex DocKeyPattern();

    /// <summary>候補から追加したシナリオのコードの接頭辞（U0001 など）。seed では使えない。</summary>
    public const string CustomScenarioPrefix = "U0";

    public sealed class Result
    {
        public MasterData Master { get; } = new();
        public List<string> Errors { get; } = [];
        public string Hash { get; set; } = "";
        public bool IsValid => Errors.Count == 0;
    }

    public static Result LoadDirectory(string directory)
    {
        var result = new Result();
        var (blocks, hash) = SeedParser.ParseDirectory(directory, result.Errors);
        result.Hash = hash;
        Build(blocks, result);
        return result;
    }

    public static Result LoadText(string text, string fileName = "seed.txt")
    {
        var result = new Result();
        var blocks = SeedParser.Parse(text, fileName, result.Errors);
        Build(blocks, result);
        return result;
    }

    private static void Build(List<SeedBlock> blocks, Result result)
    {
        var master = result.Master;
        var errors = result.Errors;
        var ruleSort = 0;

        foreach (var block in blocks)
        {
            if (!AllowedFields.TryGetValue(block.Kind, out var allowed))
            {
                errors.Add($"{block.Location}: 未知の種類「@{block.Kind}」です");
                continue;
            }

            foreach (var name in block.Fields.Keys.Where(n => !allowed.Contains(n, StringComparer.OrdinalIgnoreCase)))
            {
                errors.Add($"{block.Location}: 「@{block.Kind}」に項目「{name}」は使えません");
            }

            try
            {
                switch (block.Kind)
                {
                    case "feature":
                        master.Features.Add(new FeatureDef
                        {
                            Code = block.Key,
                            Brand = Required(block, "brand"),
                            Name = Required(block, "name"),
                            Summary = Required(block, "summary"),
                            LicenseNote = block.Get("license"),
                            ReleaseProducts = SplitList(block.Get("release"), '|'),
                            CatalogProduct = block.Get("catalog"),
                            WhatsNewDoc = block.Get("whatsnew"),
                            Requires = SplitList(block.Get("requires"), ','),
                            Selectable = Flag(block, "selectable", true),
                            IsPremium = Flag(block, "premium", false),
                            SortNo = Int(block, "sort"),
                            Keywords = SplitList(block.Get("keywords"), ','),
                        });
                        break;

                    case "casesource":
                        master.CaseSources.Add(new CaseSource
                        {
                            Code = block.Key,
                            Name = Required(block, "name"),
                            TocPath = Required(block, "toc").Trim('/'),
                            Include = SplitList(Required(block, "include"), ','),
                            SortNo = Int(block, "sort"),
                        });
                        break;

                    case "source":
                        master.Sources.Add(new SpecSource
                        {
                            Code = block.Key,
                            Name = Required(block, "name"),
                            FeatureCode = block.Get("feature"),
                            TocPath = Required(block, "toc").Trim('/'),
                            SortNo = Int(block, "sort"),
                        });
                        break;

                    case "question":
                        master.Questions.Add(new QuestionDef
                        {
                            Code = block.Key,
                            Text = Required(block, "text"),
                            Help = block.Get("help"),
                            SortNo = Int(block, "sort"),
                        });
                        break;

                    case "choice":
                    {
                        var (questionCode, choiceCode) = SplitKey(block);
                        var question = master.FindQuestion(questionCode);
                        if (question is null)
                        {
                            errors.Add($"{block.Location}: 選択肢の質問「{questionCode}」が先に定義されていません");
                            break;
                        }

                        question.Choices.Add(new ChoiceDef
                        {
                            QuestionCode = question.Code,
                            Code = choiceCode,
                            Text = Required(block, "text"),
                            IsDefault = Flag(block, "default", false),
                            AddsFeatures = SplitList(block.Get("adds"), ','),
                            IsPremium = Flag(block, "premium", false),
                            SortNo = Int(block, "sort"),
                        });
                        break;
                    }

                    case "rule":
                        master.Rules.Add(new RuleDef
                        {
                            Key = block.Key,
                            Level = block.Get("level") ?? "注意",
                            When = Required(block, "when"),
                            Message = Required(block, "message"),
                            SortNo = ++ruleSort * 10,
                        });
                        break;

                    case "step":
                    {
                        var (featureCode, _) = SplitKey(block);
                        master.Steps.Add(BuildStep(block, featureCode, null));
                        break;
                    }

                    case "scenario":
                        master.Scenarios.Add(new ScenarioDef
                        {
                            Code = block.Key,
                            Category = Required(block, "category"),
                            Name = Required(block, "name"),
                            Summary = Required(block, "summary"),
                            Effect = block.Get("effect"),
                            Features = SplitList(block.Get("features"), ','),
                            Presets = ParsePresets(block.Get("presets")),
                            SortNo = Int(block, "sort"),
                        });
                        break;

                    case "sstep":
                    {
                        var (scenarioCode, _) = SplitKey(block);
                        master.ScenarioSteps.Add(BuildStep(block, Required(block, "feature"), scenarioCode));
                        break;
                    }
                }
            }
            catch (FormatException ex)
            {
                errors.Add($"{block.Location}: {ex.Message}");
            }
        }

        Sort(master);
        Validate(master, errors);
    }

    private static StepTemplate BuildStep(SeedBlock block, string featureCode, string? scenarioCode)
    {
        var phase = Int(block, "phase");
        if (phase is < 1 or > 5)
        {
            throw new FormatException($"phase は 1〜5 で指定してください（{phase}）");
        }

        return new StepTemplate
        {
            Key = block.Key,
            FeatureCode = featureCode,
            ScenarioCode = scenarioCode,
            Phase = (StepPhase)phase,
            SortNo = Int(block, "sort"),
            Title = Required(block, "title"),
            When = block.Get("when"),
            DocRef = block.Get("doc"),
            Minutes = block.Get("minutes") is null ? 0 : Int(block, "minutes"),
            Body = Required(block, "body"),
            Check = block.Get("check"),
        };
    }

    private static void Sort(MasterData master)
    {
        master.Features.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
        master.Sources.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
        master.CaseSources.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
        master.Questions.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
        foreach (var question in master.Questions)
        {
            question.Choices.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
        }

        master.Scenarios.Sort((a, b) => a.SortNo.CompareTo(b.SortNo));
    }

    /// <summary>参照の食い違い・重複・書式を検査する。起動時に 1 件でもあれば同期しない。</summary>
    public static void Validate(MasterData master, List<string> errors)
    {
        Duplicates(master.Features.Select(f => f.Code), "機能群", errors);
        Duplicates(master.Sources.Select(s => s.Code), "取得元", errors);
        Duplicates(master.Questions.Select(q => q.Code), "質問", errors);
        Duplicates(master.Rules.Select(r => r.Key), "注意ルール", errors);
        Duplicates(master.Steps.Concat(master.ScenarioSteps).Select(s => s.Key), "手順", errors);
        Duplicates(master.Scenarios.Select(s => s.Code), "シナリオ", errors);
        Duplicates(master.CaseSources.Select(s => s.Code), "公開シナリオ集", errors);
        foreach (var scenario in master.Scenarios.Where(s => s.Code.StartsWith(CustomScenarioPrefix, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add($"シナリオ {scenario.Code}: 「{CustomScenarioPrefix}」で始まるコードは候補から追加したシナリオ用です。別のコードにしてください");
        }

        if (master.FindFeature(FeatureDef.CommonCode) is null)
        {
            errors.Add($"機能群 {FeatureDef.CommonCode} がありません（共通手順の置き場）");
        }

        foreach (var feature in master.Features)
        {
            foreach (var required in feature.Requires.Where(r => master.FindFeature(r) is null))
            {
                errors.Add($"機能群 {feature.Code} の requires「{required}」がありません");
            }

            CheckDoc(feature.WhatsNewDoc, $"機能群 {feature.Code} の whatsnew", errors);
        }

        foreach (var source in master.Sources.Where(s => s.FeatureCode is not null && master.FindFeature(s.FeatureCode) is null))
        {
            errors.Add($"取得元 {source.Code} の機能群「{source.FeatureCode}」がありません");
        }

        foreach (var question in master.Questions)
        {
            Duplicates(question.Choices.Select(c => c.Code), $"質問 {question.Code} の選択肢", errors);
            if (question.Choices.Count == 0)
            {
                errors.Add($"質問 {question.Code} に選択肢がありません");
            }

            if (question.Choices.Count(c => c.IsDefault) != 1)
            {
                errors.Add($"質問 {question.Code} の既定の選択肢（default: yes）はちょうど 1 つにしてください");
            }

            foreach (var choice in question.Choices)
            {
                foreach (var adds in choice.AddsFeatures.Where(a => master.FindFeature(a) is null))
                {
                    errors.Add($"選択肢 {question.Code}.{choice.Code} の adds「{adds}」がありません");
                }
            }
        }

        foreach (var rule in master.Rules)
        {
            CheckCondition(rule.When, $"注意ルール {rule.Key}", master, errors);
        }

        foreach (var step in master.Steps.Concat(master.ScenarioSteps))
        {
            var label = $"手順 {step.Key}";
            if (master.FindFeature(step.FeatureCode) is null)
            {
                errors.Add($"{label} の機能群「{step.FeatureCode}」がありません");
            }

            if (step.ScenarioCode is not null)
            {
                var scenario = master.FindScenario(step.ScenarioCode);
                if (scenario is null)
                {
                    errors.Add($"{label} のシナリオ「{step.ScenarioCode}」がありません");
                }
            }

            CheckCondition(step.When, label, master, errors);
            CheckDoc(step.DocRef, label, errors);
        }

        foreach (var scenario in master.Scenarios)
        {
            if (scenario.Features.Count == 0)
            {
                errors.Add($"シナリオ {scenario.Code} に機能群がありません");
            }

            foreach (var code in scenario.Features.Where(c => master.FindFeature(c) is null))
            {
                errors.Add($"シナリオ {scenario.Code} の機能群「{code}」がありません");
            }

            foreach (var (questionCode, choiceCode) in scenario.Presets)
            {
                var question = master.FindQuestion(questionCode);
                if (question?.Find(choiceCode) is null)
                {
                    errors.Add($"シナリオ {scenario.Code} の presets「{questionCode}={choiceCode}」がありません");
                }
            }

            // シナリオ手順は、そのシナリオで使う機能群（または前提・自動追加で入る機能群）の章に入る
            foreach (var step in master.ScenarioSteps.Where(s => s.ScenarioCode == scenario.Code))
            {
                if (!scenario.Features.Contains(step.FeatureCode, StringComparer.OrdinalIgnoreCase)
                    && step.FeatureCode != FeatureDef.CommonCode)
                {
                    var implied = scenario.Features
                        .SelectMany(f => master.FindFeature(f)?.Requires ?? [])
                        .Concat(scenario.Presets.SelectMany(p => master.FindQuestion(p.Key)?.Find(p.Value)?.AddsFeatures ?? []));
                    if (!implied.Contains(step.FeatureCode, StringComparer.OrdinalIgnoreCase))
                    {
                        errors.Add($"シナリオ手順 {step.Key} の機能群 {step.FeatureCode} がシナリオ {scenario.Code} に含まれません");
                    }
                }
            }
        }
    }

    private static void CheckCondition(string? expression, string label, MasterData master, List<string> errors)
    {
        try
        {
            foreach (var problem in Condition.Parse(expression).Validate(master))
            {
                errors.Add($"{label}: {problem}");
            }
        }
        catch (FormatException ex)
        {
            errors.Add($"{label}: {ex.Message}");
        }
    }

    private static void CheckDoc(string? docRef, string label, List<string> errors)
    {
        if (docRef is null || docRef.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!DocKeyPattern().IsMatch(docRef))
        {
            errors.Add($"{label} の doc「{docRef}」は Learn のページキー（小文字・ja-jp/ 以降・末尾スラッシュ無し）で書いてください");
        }
    }

    private static void Duplicates(IEnumerable<string> keys, string label, List<string> errors)
    {
        foreach (var group in keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            errors.Add($"{label}「{group.Key}」が重複しています");
        }
    }

    private static string Required(SeedBlock block, string name) =>
        block.Get(name) ?? throw new FormatException($"「@{block.Kind} {block.Key}」に必須の項目「{name}」がありません");

    private static int Int(SeedBlock block, string name)
    {
        var text = Required(block, name);
        return int.TryParse(text, out var value)
            ? value
            : throw new FormatException($"項目「{name}」は整数で指定してください（{text}）");
    }

    private static bool Flag(SeedBlock block, string name, bool defaultValue)
    {
        var text = block.Get(name);
        return text is null
            ? defaultValue
            : text.Trim().ToLowerInvariant() switch
            {
                "yes" or "true" or "1" => true,
                "no" or "false" or "0" => false,
                _ => throw new FormatException($"項目「{name}」は yes / no で指定してください（{text}）"),
            };
    }

    private static (string Left, string Right) SplitKey(SeedBlock block)
    {
        var index = block.Key.IndexOf('.');
        if (index <= 0 || index == block.Key.Length - 1)
        {
            throw new FormatException($"キー「{block.Key}」は「親.子」の形で書いてください");
        }

        return (block.Key[..index], block.Key[(index + 1)..]);
    }

    public static IReadOnlyList<string> SplitList(string? text, char separator) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static Dictionary<string, string> ParsePresets(string? text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in SplitList(text, ';'))
        {
            var parts = pair.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            {
                throw new FormatException($"presets の書式が不正です: 「{pair}」（例: storage=sharepoint）");
            }

            map[parts[0]] = parts[1];
        }

        return map;
    }

    public static string FormatPresets(IReadOnlyDictionary<string, string> presets) =>
        string.Join(";", presets.Select(p => $"{p.Key}={p.Value}"));
}
