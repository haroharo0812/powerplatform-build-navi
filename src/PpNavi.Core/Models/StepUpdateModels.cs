namespace PpNavi.Core.Models;

/// <summary>公式ページと比べた手順の状態。</summary>
public enum StepReviewStatus
{
    /// <summary>公式ページの本文をまだ取得していない。</summary>
    NotFetched,
    /// <summary>前回確認したときから公式の内容が変わっていない（初回は基準として登録）。</summary>
    UpToDate,
    /// <summary>前回確認したときから公式の手順・見出しが変わった。</summary>
    Changed,
    /// <summary>公式ページが最新の目次から消えた。</summary>
    Removed,
}

/// <summary>⑦ の一覧 1 行（手順 1 つ分の照合結果）。</summary>
public sealed class StepReviewRow
{
    public required string StepKey { get; init; }
    public required string Title { get; init; }
    public required string FeatureName { get; init; }
    public string? ScenarioCode { get; init; }
    public required string DocKey { get; init; }
    public required string DocUrl { get; init; }
    public string? DocTitle { get; init; }
    public DateTime? DocDate { get; init; }
    public DateTime? BaselineDate { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public StepReviewStatus Status { get; init; }
    public bool IsNewBaseline { get; init; }
    public StepUpdateRecord? ActiveUpdate { get; init; }
    public List<PageStep> OfficialSteps { get; init; } = [];
    public List<PageHeading> OfficialHeadings { get; init; } = [];

    public string StatusText => Status switch
    {
        StepReviewStatus.NotFetched => "公式本文が未取得",
        StepReviewStatus.Changed => "公式が更新された",
        StepReviewStatus.Removed => "公式ページが目次から削除",
        _ => IsNewBaseline ? "基準を登録（初回）" : "最新と一致",
    };

    public bool NeedsAttention => Status is StepReviewStatus.Changed or StepReviewStatus.Removed;

    public string AppliedText => ActiveUpdate is null ? "" : $"{ActiveUpdate.CreatedAt:yyyy-MM-dd}（{ActiveUpdate.ModeText}）";
}

/// <summary>手順本文の更新 1 件（t_step_update）。</summary>
public sealed class StepUpdateRecord
{
    public const string AppendMode = "append";
    public const string ReplaceMode = "replace";
    public const string ManualMode = "manual";
    public const string ImportMode = "import";

    public int UpdateId { get; init; }
    public required string StepKey { get; init; }
    public required string Mode { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public string? Check { get; init; }
    public string? DocKey { get; init; }
    public string? DocUrl { get; init; }
    public DateTime? DocDate { get; init; }
    public string? Note { get; init; }
    public bool IsActive { get; init; } = true;
    public DateTime CreatedAt { get; init; }

    public string ModeText => Mode switch
    {
        AppendMode => "公式手順を追記",
        ReplaceMode => "公式手順で置き換え",
        ManualMode => "手で編集",
        ImportMode => "JSON から読み込み",
        _ => Mode,
    };

    /// <summary>手順書に出す説明。</summary>
    public string GuideNote =>
        $"MS Learn の最新手順を反映（{CreatedAt:yyyy-MM-dd}・{ModeText}" + (DocDate is { } d ? $"・公式の最終更新 {d:yyyy-MM-dd}" : "") + "）";
}

/// <summary>JSON に書き出す／読み込む更新内容。</summary>
public sealed class StepUpdateExport
{
    public string Application { get; set; } = "Power Platform 構築手順ナビ";
    public DateTime ExportedAt { get; set; }
    public List<StepUpdateExportItem> Updates { get; set; } = [];
}

public sealed class StepUpdateExportItem
{
    public string StepKey { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string? Check { get; set; }
    public string? DocKey { get; set; }
    public string? DocUrl { get; set; }
    public DateTime? DocDate { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}
