namespace PpNavi.Core.Models;

/// <summary>画面で選んだ内容。</summary>
public sealed class GuideSelection
{
    public const string FeatureMode = "feature";
    public const string ScenarioMode = "scenario";

    public string Mode { get; set; } = FeatureMode;
    public string? ScenarioCode { get; set; }
    /// <summary>利用者が選んだ機能群（自動追加分は含まない）。</summary>
    public List<string> Features { get; } = [];
    /// <summary>希望（質問コード → 選択肢コード）。未指定の質問は既定値になる。</summary>
    public Dictionary<string, string> Choices { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>手順書の表題（空なら自動）。</summary>
    public string? Title { get; set; }
}

/// <summary>公式ドキュメントとの照合結果。</summary>
public enum DocStatus
{
    /// <summary>参照先なし。</summary>
    None,
    /// <summary>最新仕様データが未取得のため照合していない。</summary>
    NotChecked,
    /// <summary>最新の目次にある。</summary>
    Found,
    /// <summary>以前の目次にはあったが最新の目次から消えた。</summary>
    Removed,
    /// <summary>最新の目次に見つからない。</summary>
    Missing,
    /// <summary>Learn 以外の外部リンク（照合対象外）。</summary>
    External,
    /// <summary>候補から追加したシナリオの出典（目次に無くても問題にしない）。</summary>
    Reference,
}

public sealed class GuideDocRef
{
    public string Key { get; set; } = "";
    public string Url { get; set; } = "";
    public string? Title { get; set; }
    public string? Breadcrumb { get; set; }
    public DateTime? MsDate { get; set; }
    public DateTime? PrevMsDate { get; set; }
    public DocStatus Status { get; set; }
    public List<string> Excerpt { get; set; } = [];
    public string? ExcerptHeading { get; set; }

    public string StatusText => Status switch
    {
        DocStatus.NotChecked => "未照合（最新仕様データ未取得）",
        DocStatus.Found => "最新の目次で確認済み",
        DocStatus.Removed => "最新の目次から削除（移動・廃止の可能性）",
        DocStatus.Missing => "最新の目次に見つからない",
        DocStatus.External => "外部リンク",
        DocStatus.Reference => "シナリオの出典",
        _ => "",
    };

    /// <summary>前回取得時から公式ページの更新日が変わったか。</summary>
    public bool IsUpdatedSincePrevious => MsDate is not null && PrevMsDate is not null && MsDate != PrevMsDate;
}

public sealed class GuideStep
{
    public string Number { get; set; } = "";
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Check { get; set; }
    public int Minutes { get; set; }
    public string FeatureCode { get; set; } = "";
    public string FeatureName { get; set; } = "";
    public StepPhase Phase { get; set; }
    public bool IsScenarioStep { get; set; }
    public GuideDocRef? Doc { get; set; }
    /// <summary>MS Learn の最新手順を反映した手順なら、その説明。</summary>
    public string? ContentNote { get; set; }
}

public sealed class GuideChapter
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string? Lead { get; set; }
    public string? FeatureCode { get; set; }
    public string? LicenseNote { get; set; }
    public bool IsPremium { get; set; }
    public List<GuideStep> Steps { get; set; } = [];

    public int TotalMinutes => Steps.Sum(s => s.Minutes);
}

public sealed class GuideNotice
{
    public string Level { get; set; } = "注意";
    public string Message { get; set; } = "";
}

/// <summary>手順書に含めた機能群と、含めた理由。</summary>
public sealed class GuideFeature
{
    public string Code { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Name { get; set; } = "";
    public string Reason { get; set; } = "";
    public bool IsPremium { get; set; }
    public string? LicenseNote { get; set; }
}

public sealed class GuideChoice
{
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
    public bool FromScenario { get; set; }
}

public sealed class GuideReleaseTopic
{
    public string Product { get; set; } = "";
    public string Feature { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Area { get; set; }
    public string? EnabledFor { get; set; }
    public string? Japan { get; set; }
    public string? Summary { get; set; }
    public DateTime? KeyDate { get; set; }
}

public sealed class GuideLearning
{
    public string Product { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public int Minutes { get; set; }
    public string? Levels { get; set; }
}

/// <summary>生成した構築手順書 1 冊。DB には JSON で保存し、各形式へ書き出す。</summary>
public sealed class GuideDocument
{
    public int GuideId { get; set; }
    public string Title { get; set; } = "";
    public string Mode { get; set; } = GuideSelection.FeatureMode;
    public string? ScenarioCode { get; set; }
    public string? ScenarioName { get; set; }
    public string? ScenarioSummary { get; set; }
    public string? ScenarioEffect { get; set; }
    /// <summary>候補から追加したシナリオの出典。</summary>
    public string? ScenarioSourceUrl { get; set; }
    public string? ScenarioSourceTitle { get; set; }
    public string? ScenarioSourceName { get; set; }
    public DateTime? ScenarioSourceDate { get; set; }
    public bool ScenarioIsCustom { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? SpecRunId { get; set; }
    public DateTime? SpecAsOf { get; set; }
    public List<GuideFeature> Features { get; set; } = [];
    public List<GuideChoice> Choices { get; set; } = [];
    public List<GuideNotice> Notices { get; set; } = [];
    public List<GuideChapter> Chapters { get; set; } = [];
    public List<GuideReleaseTopic> ReleaseTopics { get; set; } = [];
    public List<string> ReleaseNotCovered { get; set; } = [];
    public List<GuideDocRef> WhatsNew { get; set; } = [];
    public List<GuideLearning> Learning { get; set; } = [];

    public IEnumerable<GuideStep> AllSteps => Chapters.SelectMany(c => c.Steps);
    public int StepCount => AllSteps.Count();
    public int TotalMinutes => AllSteps.Sum(s => s.Minutes);

    /// <summary>照合で問題が見つかった公式ページ（削除・未検出）の数。</summary>
    public int DocProblemCount => AllSteps.Count(s => s.Doc is { Status: DocStatus.Removed or DocStatus.Missing });

    /// <summary>重複を除いた参照ドキュメント一覧（付録用）。</summary>
    public List<GuideDocRef> References()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<GuideDocRef>();
        foreach (var step in AllSteps)
        {
            if (step.Doc is { } doc && seen.Add(doc.Key))
            {
                list.Add(doc);
            }
        }

        return list;
    }
}

/// <summary>保存済み手順書の一覧行。</summary>
public sealed class GuideSummary
{
    public int GuideId { get; init; }
    public string Title { get; init; } = "";
    public string Mode { get; init; } = "";
    public string? ScenarioCode { get; init; }
    public int ChapterCount { get; init; }
    public int StepCount { get; init; }
    public int WarningCount { get; init; }
    public int TotalMinutes { get; init; }
    public DateTime? SpecAsOf { get; init; }
    public DateTime CreatedAt { get; init; }

    public string ModeText => Mode == GuideSelection.ScenarioMode ? "シナリオ" : "機能群";
}
