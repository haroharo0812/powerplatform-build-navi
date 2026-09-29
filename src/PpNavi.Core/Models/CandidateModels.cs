namespace PpNavi.Core.Models;

/// <summary>公開情報から見つけたシナリオ候補（出典 URL ごとに 1 件）。</summary>
public sealed class ScenarioCandidate
{
    public const string CatalogKind = "catalog";
    public const string SearchKind = "search";

    public const string NewStatus = "new";
    public const string AddedStatus = "added";
    public const string DismissedStatus = "dismissed";

    public int CandidateId { get; set; }
    public required string SourceUrl { get; init; }
    public required string SourceKind { get; init; }
    public required string SourceName { get; init; }
    public required string Title { get; init; }
    public string? Category { get; init; }
    public string? Description { get; init; }
    public DateTime? PublishedDate { get; init; }
    public string? SearchKeyword { get; init; }
    public IReadOnlyList<string> SuggestedFeatures { get; init; } = [];
    public string Status { get; init; } = NewStatus;
    public DateTime FoundAt { get; init; }
    public DateTime CheckedAt { get; init; }

    public string KindText => SourceKind == CatalogKind ? "公開シナリオ集" : "キーワード検索";

    public string StatusText => Status switch
    {
        AddedStatus => "追加済み",
        DismissedStatus => "除外",
        _ => "未追加",
    };
}

/// <summary>候補をシナリオとして追加するときの内容（画面で編集した値）。</summary>
public sealed class CustomScenarioInput
{
    public int? CandidateId { get; set; }
    public string Category { get; set; } = "公開事例から追加";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string? Effect { get; set; }
    public List<string> Features { get; } = [];
    public Dictionary<string, string> Presets { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string SourceUrl { get; set; } = "";
    public string SourceTitle { get; set; } = "";
    public string? SourceName { get; set; }
    public DateTime? SourceDate { get; set; }
}

/// <summary>候補集めの結果。</summary>
public sealed record CandidateCollectResult(int Found, int New, int Errors, string Message);
