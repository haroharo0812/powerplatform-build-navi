using System.Collections.Concurrent;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Spec;

namespace PpNavi.Core.Services;

/// <summary>
/// 公開情報からシナリオ候補を探し、利用者が選んだものだけをシナリオとして追加する。
/// <list type="bullet">
/// <item>公開シナリオ集: Microsoft Learn の目次（アーキテクチャ センター・ケース スタディなど）の配下ページを集める</item>
/// <item>キーワード検索: Microsoft Learn 検索 API で探し、Power Platform / Dynamics 365 関連のページだけ残す</item>
/// <item>URL 指定: 利用者が見つけたページを 1 件だけ候補に加える</item>
/// </list>
/// 候補は出典 URL・出典名・出典の更新日・見つけた日時を必ず記録する。ボタン操作でだけ動く。
/// </summary>
public sealed class ScenarioCandidateService(CandidateRepository repository, ISpecFetcher fetcher)
{
    public const string SearchSourceName = "Microsoft Learn 検索";
    public const string UrlSourceName = "URL 指定";
    public const int SearchPages = 2;
    public const int SearchPageSize = 25;
    public const int MaxSearchCandidates = 30;

    /// <summary>検索結果として残すページの場所（ja-jp/ 直後の段）。</summary>
    private static readonly string[] AllowedRoots =
    [
        "power-apps", "power-automate", "power-platform", "power-pages", "microsoft-copilot-studio", "ai-builder",
        "power-bi", "dynamics365", "sharepoint", "dataverse", "training",
    ];

    private static readonly string[] Dynamics365Apps = ["sales", "customer-service", "contact-center", "field-service", "business-central"];

    /// <summary>2 段目が製品・領域の入口になる場所（power-platform/guidance など）。</summary>
    private static readonly string[] HubRoots = ["power-platform", "dynamics365", "power-bi", "power-apps", "sharepoint", "training"];

    /// <summary>シナリオになりにくいページ（管理・ライセンス・リファレンス・新着情報など）。</summary>
    private static readonly string[] ExcludedSegments =
    [
        "admin", "licensing", "reference", "whats-new", "release-plan", "release-plans", "faq", "troubleshoot", "limits",
        "credentials", "api", "sdk",
    ];

    /// <summary>シナリオらしさを示す場所（加点）。</summary>
    private static readonly string[] ScenarioMarkers =
    [
        "case-studies", "reference-architectures", "solution-ideas", "guidance", "scenario", "tutorial", "how-to", "howto",
        "sample", "template", "training/modules", "training/paths",
    ];

    // ------------------------------------------------------------------
    // 公開シナリオ集
    // ------------------------------------------------------------------

    public async Task<CandidateCollectResult> CollectCatalogAsync(MasterData master, IProgress<SpecProgress>? progress,
        CancellationToken cancellationToken, int parallelism = 4)
    {
        var entries = new List<(CaseSource Source, TocEntry Entry)>();
        var errors = 0;
        var messages = new ConcurrentBag<string>();

        foreach (var source in master.CaseSources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new SpecProgress("目次", 0, 1, $"{source.Name} の目次を取得中…"));
            try
            {
                var json = await fetcher.GetStringAsync(LearnUrls.TocUrl(source.TocPath), cancellationToken).ConfigureAwait(false);
                foreach (var entry in TocParser.Parse(json, source.TocPath))
                {
                    if (IsCatalogPage(source, entry.Key) && entries.All(e => e.Entry.Key != entry.Key))
                    {
                        entries.Add((source, entry));
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors++;
                messages.Add($"{source.Name}: {ex.Message}");
            }
        }

        var found = 0;
        var added = 0;
        var done = 0;
        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        var tasks = entries.Select(async item =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var (source, entry) = item;
                PageDetail? detail = null;
                try
                {
                    detail = PageParser.Parse(await fetcher.GetStringAsync(entry.Url, cancellationToken).ConfigureAwait(false));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Interlocked.Increment(ref errors);
                    messages.Add($"{entry.Key}: {ex.Message}");
                }

                var text = string.Join(" ", new[] { entry.Title, detail?.Title, detail?.Description }
                    .Concat(detail?.Headings.Select(h => h.Text) ?? []));
                var candidate = new ScenarioCandidate
                {
                    SourceUrl = entry.Url,
                    SourceKind = ScenarioCandidate.CatalogKind,
                    SourceName = source.Name,
                    Title = detail?.Title ?? entry.Title,
                    Category = CategoryOf(entry.Breadcrumb),
                    Description = detail?.Description,
                    PublishedDate = detail?.MsDate,
                    SuggestedFeatures = FeatureGuesser.Guess(master, text),
                };
                if (repository.Upsert(candidate))
                {
                    Interlocked.Increment(ref added);
                }

                Interlocked.Increment(ref found);
            }
            finally
            {
                gate.Release();
                var current = Interlocked.Increment(ref done);
                progress?.Report(new SpecProgress("公開シナリオ集", current, entries.Count, $"事例ページ {current}/{entries.Count} 件を確認中…"));
            }
        }).ToList();
        await Task.WhenAll(tasks).ConfigureAwait(false);

        var message = $"公開シナリオ集から {found} 件の候補を確認しました（新しい候補 {added} 件、エラー {errors} 件）。";
        if (!messages.IsEmpty)
        {
            message += Environment.NewLine + string.Join(Environment.NewLine, messages.Take(10));
        }

        return new CandidateCollectResult(found, added, errors, message);
    }

    /// <summary>公開シナリオ集の対象ページか（include の配下で、一覧ページそのものではない）。</summary>
    internal static bool IsCatalogPage(CaseSource source, string key)
    {
        foreach (var include in source.Include)
        {
            var prefix = source.TocPath + "/" + include.Trim('/');
            if (key.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>パンくずの先頭（目次名）と末尾（ページ名）を落とした分類。</summary>
    internal static string? CategoryOf(string breadcrumb)
    {
        var parts = breadcrumb.Split(" > ");
        return parts.Length <= 2 ? null : string.Join(" > ", parts[1..^1]);
    }

    // ------------------------------------------------------------------
    // キーワード検索
    // ------------------------------------------------------------------

    public async Task<CandidateCollectResult> SearchAsync(MasterData master, string keyword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            throw new ArgumentException("検索するキーワードを入れてください。", nameof(keyword));
        }

        var words = keyword.Split([' ', '　'], StringSplitOptions.RemoveEmptyEntries);
        var hits = new List<LearnSearchHit>();
        for (var page = 0; page < SearchPages; page++)
        {
            var json = await fetcher.GetStringAsync(LearnUrls.SearchUrl(keyword.Trim(), page * SearchPageSize, SearchPageSize), cancellationToken)
                .ConfigureAwait(false);
            var result = LearnSearchParser.Parse(json);
            hits.AddRange(result);
            if (result.Count < SearchPageSize)
            {
                break;
            }
        }

        // 機能群を 1 つも推定できないページ（Azure の研修など）は手順書にできないので候補にしない
        var ranked = hits
            .Select(h => (Hit: h, Key: LearnUrls.KeyFromUrl(h.Url)))
            .Where(x => x.Key is not null && IsScenarioLike(x.Key!, x.Hit.Category))
            .DistinctBy(x => x.Key)
            .Select(x => (x.Hit, x.Key, Score: Score(x.Hit, x.Key!, words),
                Features: FeatureGuesser.Guess(master, x.Hit.Title + " " + x.Hit.Description + " " + string.Join(" ", x.Hit.Products))))
            .Where(x => x.Score > 0 && x.Features.Count > 0)
            .OrderByDescending(x => x.Score)
            .Take(MaxSearchCandidates)
            .ToList();

        var added = 0;
        foreach (var (hit, key, _, features) in ranked)
        {
            var candidate = new ScenarioCandidate
            {
                SourceUrl = LearnUrls.PageUrl(key!),
                SourceKind = ScenarioCandidate.SearchKind,
                SourceName = SearchSourceName,
                Title = hit.Title,
                Category = hit.Category,
                Description = hit.Description,
                PublishedDate = hit.LastUpdated,
                SearchKeyword = keyword.Trim(),
                SuggestedFeatures = features,
            };
            if (repository.Upsert(candidate))
            {
                added++;
            }
        }

        return new CandidateCollectResult(ranked.Count, added, 0,
            $"「{keyword.Trim()}」で {hits.Count} 件見つかり、Power Platform / Dynamics 365 のシナリオになりそうな {ranked.Count} 件を候補にしました（新しい候補 {added} 件）。");
    }

    /// <summary>検索結果のうち、シナリオ候補として残すページか。</summary>
    internal static bool IsScenarioLike(string key, string? category)
    {
        if (category is not null && category is not ("Documentation" or "Training"))
        {
            return false;
        }

        var segments = key.Split('/');
        if (!AllowedRoots.Contains(segments[0], StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        // 製品の入口ページ（power-apps、power-platform/guidance、dynamics365/finance など）は除く。
        // ai-builder/flow-invoice-processing のように 2 段でも実ページのものは残す
        if (segments.Length == 1
            || (segments.Length == 2 && HubRoots.Contains(segments[0], StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (segments[0] == "training" && !(key.StartsWith("training/modules/", StringComparison.Ordinal) || key.StartsWith("training/paths/", StringComparison.Ordinal)))
        {
            return false;
        }

        // Dynamics 365 は、このアプリで手順を持つアプリ（Sales / Customer Service / Field Service / Business Central）だけ
        if (segments[0] == "dynamics365" && !Dynamics365Apps.Contains(segments[1], StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return !segments.Any(s => ExcludedSegments.Contains(s, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>キーワードの一致とシナリオらしい場所で点を付ける。</summary>
    internal static int Score(LearnSearchHit hit, string key, IReadOnlyList<string> words)
    {
        var text = hit.Title + " " + hit.Description;
        var score = words.Sum(w => (hit.Title.Contains(w, StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                                   + (text.Contains(w, StringComparison.OrdinalIgnoreCase) ? 1 : 0));
        if (score == 0)
        {
            return 0;
        }

        if (ScenarioMarkers.Any(m => key.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            score += 2;
        }

        return score;
    }

    // ------------------------------------------------------------------
    // URL 指定
    // ------------------------------------------------------------------

    /// <summary>利用者が指定した公開ページを 1 件だけ候補に加える。戻り値は候補。</summary>
    public async Task<ScenarioCandidate> AddUrlAsync(MasterData master, string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("http:// または https:// で始まる URL を入れてください。", nameof(url));
        }

        var canonical = LearnUrls.CanonicalUrl(uri.ToString());
        var detail = PageParser.Parse(await fetcher.GetStringAsync(canonical, cancellationToken).ConfigureAwait(false));
        var text = string.Join(" ", new[] { detail.Title, detail.Description }.Concat(detail.Headings.Select(h => h.Text)));
        var candidate = new ScenarioCandidate
        {
            SourceUrl = canonical,
            SourceKind = ScenarioCandidate.SearchKind,
            SourceName = UrlSourceName + "（" + uri.Host + "）",
            Title = string.IsNullOrWhiteSpace(detail.Title) ? canonical : detail.Title,
            Description = detail.Description,
            PublishedDate = detail.MsDate,
            SuggestedFeatures = FeatureGuesser.Guess(master, text),
        };
        repository.Upsert(candidate);
        return repository.FindByUrl(canonical) ?? candidate;
    }

    // ------------------------------------------------------------------
    // 追加・除外
    // ------------------------------------------------------------------

    /// <summary>候補をシナリオとして追加する。出典 URL は必須。</summary>
    public string AddScenario(MasterData master, CustomScenarioInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var problems = Validate(master, input);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, problems));
        }

        return repository.AddScenario(input);
    }

    public static List<string> Validate(MasterData master, CustomScenarioInput input)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            problems.Add("シナリオ名を入れてください。");
        }

        if (string.IsNullOrWhiteSpace(input.Summary))
        {
            problems.Add("概要を入れてください。");
        }

        if (string.IsNullOrWhiteSpace(input.Category))
        {
            problems.Add("分類を入れてください。");
        }

        if (!Uri.TryCreate(input.SourceUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            problems.Add("出典 URL（http/https）が必要です。");
        }

        if (string.IsNullOrWhiteSpace(input.SourceTitle))
        {
            problems.Add("出典の題名が必要です。");
        }

        var features = input.Features.Where(f => master.FindFeature(f) is { Selectable: true }).ToList();
        if (features.Count == 0)
        {
            problems.Add("使う機能群を 1 つ以上選んでください。");
        }

        if (features.Count != input.Features.Count)
        {
            problems.Add("マスタに無い機能群が含まれています: " + string.Join("、", input.Features.Except(features)));
        }

        foreach (var (question, choice) in input.Presets)
        {
            if (master.FindQuestion(question)?.Find(choice) is null)
            {
                problems.Add($"希望の初期値「{question}={choice}」がマスタにありません。");
            }
        }

        if (master.Scenarios.Any(s => string.Equals(s.Name, input.Name?.Trim(), StringComparison.Ordinal)))
        {
            problems.Add($"同じ名前のシナリオ「{input.Name}」がすでにあります。");
        }

        return problems;
    }

    public void Dismiss(int candidateId) => repository.SetStatus(candidateId, ScenarioCandidate.DismissedStatus);

    public void Restore(int candidateId) => repository.SetStatus(candidateId, ScenarioCandidate.NewStatus);

    public bool DeleteScenario(string scenarioCode) => repository.DeleteScenario(scenarioCode);
}
