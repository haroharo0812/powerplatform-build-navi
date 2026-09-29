namespace PpNavi.Core.Models;

/// <summary>目次（toc.json）の 1 項目を平らにしたもの。</summary>
public sealed record TocEntry(string Key, string Title, string Breadcrumb, int Depth, string Url);

/// <summary>公式ページ本文から取り出した要点。</summary>
public sealed class PageDetail
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public DateTime? MsDate { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? GitUrl { get; set; }
    public List<PageHeading> Headings { get; } = [];
    public List<PageStep> Steps { get; } = [];
}

public sealed record PageHeading(int Level, string Text);

/// <summary>公式ページの番号付き手順（ol &gt; li の先頭段落）。</summary>
public sealed record PageStep(string? Heading, string Text);

/// <summary>リリース計画（リリース プランナー）の 1 機能。</summary>
public sealed class ReleaseFeature
{
    public required string Id { get; init; }
    public required string ProductName { get; init; }
    public required string FeatureName { get; init; }
    public string? InvestmentArea { get; init; }
    public string? EnabledFor { get; init; }
    public DateTime? PreviewDate { get; init; }
    public DateTime? GaDate { get; init; }
    public string? PreviewWave { get; init; }
    public string? GaWave { get; init; }
    public string? BusinessValue { get; init; }
    public string? FeatureDetails { get; init; }
    public string? JapanAvailability { get; init; }
    public string? JapaneseAvailability { get; init; }
    public DateTime? LastGitCommit { get; init; }

    /// <summary>基準日から見た状態（一般提供済み / 一般提供予定 / プレビュー中 / 予定）。</summary>
    public string StatusText(DateTime today)
    {
        if (GaDate is { } ga)
        {
            return ga.Date <= today.Date ? $"一般提供済み（{ga:yyyy-MM}）" : $"一般提供予定（{ga:yyyy-MM}）";
        }

        if (PreviewDate is { } preview)
        {
            return preview.Date <= today.Date ? $"プレビュー中（{preview:yyyy-MM}～）" : $"プレビュー予定（{preview:yyyy-MM}）";
        }

        return "予定";
    }

    /// <summary>並べ替え用の基準日（GA 日 → プレビュー日）。</summary>
    public DateTime? KeyDate => GaDate ?? PreviewDate;
}

/// <summary>Microsoft Learn のトレーニング モジュール。</summary>
public sealed class LearnModule
{
    public required string Uid { get; init; }
    public required string Product { get; init; }
    public required string Title { get; init; }
    public string? Summary { get; init; }
    public required string Url { get; init; }
    public int DurationMinutes { get; init; }
    public string? Levels { get; init; }
    public string? Roles { get; init; }
    public double Popularity { get; init; }
    public DateTime? LastModified { get; init; }
}

/// <summary>取込 1 回分の記録。</summary>
public sealed class SpecRunInfo
{
    public int RunId { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? FinishedAt { get; init; }
    public string Status { get; init; } = "";
    public string? Options { get; init; }
    public int TocPages { get; init; }
    public int NewPages { get; init; }
    public int RemovedPages { get; init; }
    public int DetailPages { get; init; }
    public int ChangedPages { get; init; }
    public int ReleaseFeatures { get; init; }
    public int NewFeatures { get; init; }
    public int Modules { get; init; }
    public int ErrorCount { get; init; }
    public string? Message { get; init; }

    public string StatusText => Status switch
    {
        "running" => "実行中",
        "success" => "成功",
        "partial" => "一部失敗",
        "failed" => "失敗",
        "cancelled" => "中止",
        _ => Status,
    };
}

/// <summary>手順書に載せる公式ページ情報（DB から引いたもの）。</summary>
public sealed class DocInfo
{
    public required string Key { get; init; }
    public required string Url { get; init; }
    public required string TocTitle { get; init; }
    public required string Breadcrumb { get; init; }
    public bool IsCurrent { get; init; }
    public string? PageTitle { get; init; }
    public DateTime? MsDate { get; init; }
    public DateTime? PrevMsDate { get; init; }
    public DateTime? DetailFetchedAt { get; init; }
    public string? DetailStatus { get; init; }
    public string? Description { get; init; }
    public string SourceCode { get; init; } = "";
    public int FirstSeenRun { get; init; }
    public List<PageStep> Steps { get; } = [];
    public List<PageHeading> Headings { get; } = [];

    public string StateText => !IsCurrent ? "目次から削除" : DetailFetchedAt is null ? "目次のみ" : "本文取得済み";
}

/// <summary>取得元ごとの件数（画面の一覧用）。</summary>
public sealed class SourceStat
{
    public string SourceCode { get; init; } = "";
    public string Name { get; init; } = "";
    public string TocPath { get; init; } = "";
    public int CurrentPages { get; init; }
    public int RemovedPages { get; init; }
    public int DetailPages { get; init; }
    public DateTime? LastSeenAt { get; init; }
}

public sealed class SpecRunLog
{
    public DateTime LoggedAt { get; init; }
    public string Level { get; init; } = "";
    public string Message { get; init; } = "";
}

/// <summary>取込の進み具合（画面のプログレスバー用）。</summary>
public sealed record SpecProgress(string Stage, int Done, int Total, string Message);

/// <summary>取込の指定。</summary>
public sealed class SpecUpdateOptions
{
    /// <summary>目次を取得する取得元（空なら全部）。</summary>
    public List<string> SourceCodes { get; } = [];
    public bool IncludeToc { get; set; } = true;
    /// <summary>手順テンプレートが参照する公式ページの本文（要点）を取得する。</summary>
    public bool IncludeDetails { get; set; } = true;
    public bool IncludeReleasePlans { get; set; } = true;
    public bool IncludeLearnModules { get; set; } = true;
    public int Parallelism { get; set; } = 4;

    public string Describe()
    {
        var parts = new List<string>();
        if (IncludeToc)
        {
            parts.Add(SourceCodes.Count == 0 ? "目次:全取得元" : $"目次:{SourceCodes.Count}件");
        }

        if (IncludeDetails)
        {
            parts.Add("手順ページ本文");
        }

        if (IncludeReleasePlans)
        {
            parts.Add("リリース計画");
        }

        if (IncludeLearnModules)
        {
            parts.Add("Learnモジュール");
        }

        return string.Join(" / ", parts);
    }
}
