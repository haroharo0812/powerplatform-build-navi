namespace PpNavi.Core.Models;

/// <summary>手順書の段階。章立てと並び順を決める。</summary>
public enum StepPhase
{
    Preparation = 1,
    Build = 2,
    Configure = 3,
    TestDeploy = 4,
    Operate = 5,
}

public static class StepPhaseText
{
    public static string ToJapanese(StepPhase phase) => phase switch
    {
        StepPhase.Preparation => "事前準備",
        StepPhase.Build => "構築",
        StepPhase.Configure => "設定・連携",
        StepPhase.TestDeploy => "テスト・展開",
        StepPhase.Operate => "運用",
        _ => phase.ToString(),
    };
}

/// <summary>機能群（Power Apps キャンバス アプリ / Dynamics 365 Sales など）。</summary>
public sealed class FeatureDef
{
    public required string Code { get; init; }
    public required string Brand { get; init; }
    public required string Name { get; init; }
    public required string Summary { get; init; }
    public string? LicenseNote { get; init; }
    /// <summary>リリース計画の製品名（複数可）。</summary>
    public IReadOnlyList<string> ReleaseProducts { get; init; } = [];
    public string? CatalogProduct { get; init; }
    public string? WhatsNewDoc { get; init; }
    public IReadOnlyList<string> Requires { get; init; } = [];
    public bool Selectable { get; init; } = true;
    public bool IsPremium { get; init; }
    public int SortNo { get; init; }
    /// <summary>公開事例の本文からこの機能群を使っていると推定するためのキーワード。</summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    public const string CommonCode = "COMMON";
}

/// <summary>最新仕様の取得元（Microsoft Learn の目次）。</summary>
public sealed class SpecSource
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public string? FeatureCode { get; init; }
    public required string TocPath { get; init; }
    public int SortNo { get; init; }
}

/// <summary>公開シナリオ集（シナリオ候補の取得元）。Learn の目次のうち include 配下のページを候補にする。</summary>
public sealed class CaseSource
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string TocPath { get; init; }
    public IReadOnlyList<string> Include { get; init; } = [];
    public int SortNo { get; init; }
}

public sealed class QuestionDef
{
    public required string Code { get; init; }
    public required string Text { get; init; }
    public string? Help { get; init; }
    public int SortNo { get; init; }
    public List<ChoiceDef> Choices { get; } = [];

    public ChoiceDef? DefaultChoice => Choices.FirstOrDefault(c => c.IsDefault) ?? Choices.FirstOrDefault();

    public ChoiceDef? Find(string? choiceCode) =>
        Choices.FirstOrDefault(c => string.Equals(c.Code, choiceCode, StringComparison.OrdinalIgnoreCase));
}

public sealed class ChoiceDef
{
    public required string QuestionCode { get; init; }
    public required string Code { get; init; }
    public required string Text { get; init; }
    public bool IsDefault { get; init; }
    public IReadOnlyList<string> AddsFeatures { get; init; } = [];
    public bool IsPremium { get; init; }
    public int SortNo { get; init; }
}

/// <summary>選択の組み合わせで手順書の冒頭に出す注意。</summary>
public sealed class RuleDef
{
    public required string Key { get; init; }
    public required string Level { get; init; }
    public required string When { get; init; }
    public required string Message { get; init; }
    public int SortNo { get; init; }
}

/// <summary>手順テンプレート。機能群共通の手順とシナリオ固有の手順の両方に使う。</summary>
public sealed class StepTemplate
{
    public required string Key { get; init; }
    public required string FeatureCode { get; init; }
    /// <summary>シナリオ固有の手順なら、そのシナリオのコード。</summary>
    public string? ScenarioCode { get; init; }
    public StepPhase Phase { get; init; }
    public int SortNo { get; init; }
    public required string Title { get; init; }
    public string? When { get; init; }
    public string? DocRef { get; init; }
    public int Minutes { get; init; }
    public required string Body { get; init; }
    public string? Check { get; init; }

    /// <summary>⑦ で MS Learn の最新手順を反映した場合の説明（seed のままなら null）。</summary>
    public string? ContentNote { get; init; }

    public bool IsScenarioStep => ScenarioCode is not null;

    /// <summary>本文などを差し替えた写しを作る（元のテンプレートは変えない）。</summary>
    public StepTemplate WithContent(string title, string body, string? check, string note) => new()
    {
        Key = Key,
        FeatureCode = FeatureCode,
        ScenarioCode = ScenarioCode,
        Phase = Phase,
        SortNo = SortNo,
        Title = title,
        When = When,
        DocRef = DocRef,
        Minutes = Minutes,
        Body = body,
        Check = check,
        ContentNote = note,
    };
}

public sealed class ScenarioDef
{
    public required string Code { get; init; }
    public required string Category { get; init; }
    public required string Name { get; init; }
    public required string Summary { get; init; }
    public string? Effect { get; init; }
    public IReadOnlyList<string> Features { get; init; } = [];
    /// <summary>希望の初期値（質問コード → 選択肢コード）。</summary>
    public IReadOnlyDictionary<string, string> Presets { get; init; } = new Dictionary<string, string>();
    public int SortNo { get; init; }

    /// <summary>公開情報の候補から利用者が追加したシナリオか（seed 由来なら false）。</summary>
    public bool IsCustom { get; init; }
    /// <summary>出典（候補から追加したシナリオでは必ず入る）。</summary>
    public string? SourceUrl { get; init; }
    public string? SourceTitle { get; init; }
    public string? SourceName { get; init; }
    public DateTime? SourceDate { get; init; }
    public DateTime? AddedAt { get; init; }
}

/// <summary>マスタ一式。seed ファイルから読み込み、DB に同期し、DB から読み戻す。</summary>
public sealed class MasterData
{
    public List<FeatureDef> Features { get; } = [];
    public List<SpecSource> Sources { get; } = [];
    public List<QuestionDef> Questions { get; } = [];
    public List<RuleDef> Rules { get; } = [];
    public List<StepTemplate> Steps { get; } = [];
    public List<ScenarioDef> Scenarios { get; } = [];
    public List<StepTemplate> ScenarioSteps { get; } = [];
    public List<CaseSource> CaseSources { get; } = [];

    public FeatureDef? FindFeature(string code) =>
        Features.FirstOrDefault(f => string.Equals(f.Code, code, StringComparison.OrdinalIgnoreCase));

    public QuestionDef? FindQuestion(string code) =>
        Questions.FirstOrDefault(q => string.Equals(q.Code, code, StringComparison.OrdinalIgnoreCase));

    public ScenarioDef? FindScenario(string code) =>
        Scenarios.FirstOrDefault(s => string.Equals(s.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>全質問の既定値（質問コード → 選択肢コード）。</summary>
    public Dictionary<string, string> DefaultChoices()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var question in Questions)
        {
            var choice = question.DefaultChoice;
            if (choice is not null)
            {
                map[question.Code] = choice.Code;
            }
        }

        return map;
    }

    public string Describe() =>
        $"機能群 {Features.Count} / 取得元 {Sources.Count} / 質問 {Questions.Count} / 注意ルール {Rules.Count} / " +
        $"手順 {Steps.Count} / シナリオ {Scenarios.Count} / シナリオ手順 {ScenarioSteps.Count}";
}
