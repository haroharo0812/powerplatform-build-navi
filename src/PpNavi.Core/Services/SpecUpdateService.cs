using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Spec;

namespace PpNavi.Core.Services;

/// <summary>
/// 「最新仕様をダウンロードして内部に構築する」処理。画面のボタンからだけ呼ばれる（自動実行しない）。
/// <list type="number">
/// <item>Microsoft Learn の目次（取得元ごとの toc.json）→ t_doc_page。消えたページには印を付ける</item>
/// <item>手順テンプレートが参照する公式ページの本文 → 更新日・見出し・番号付き手順</item>
/// <item>リリース プランナー（日本語）→ t_release_feature</item>
/// <item>Learn カタログのトレーニング モジュール → t_learn_module</item>
/// </list>
/// 1 か所で失敗しても止めずに次へ進み、最後に「成功 / 一部失敗 / 失敗」を記録する。
/// </summary>
public sealed class SpecUpdateService(SpecRepository repository, ISpecFetcher fetcher)
{
    /// <summary>リリース計画のページ数の上限（無限ループ防止。現状は 13 ページ程度）。</summary>
    public const int MaxReleasePages = 60;

    public async Task<SpecRunInfo> RunAsync(MasterData master, SpecUpdateOptions options, IProgress<SpecProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(options);

        repository.CloseStaleRuns();
        var runId = repository.StartRun(options.Describe());
        var watch = Stopwatch.StartNew();

        var sources = master.Sources
            .Where(s => options.SourceCodes.Count == 0 || options.SourceCodes.Contains(s.Code, StringComparer.OrdinalIgnoreCase))
            .ToList();
        var detailKeys = DetailKeys(master);
        var products = master.Features.Where(f => f.CatalogProduct is not null).Select(f => f.CatalogProduct!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var tracker = new ProgressTracker(progress,
            (options.IncludeToc ? sources.Count : 0)
            + (options.IncludeDetails ? detailKeys.Count : 0)
            + (options.IncludeReleasePlans ? 14 : 0)
            + (options.IncludeLearnModules ? products.Count : 0));

        var tocPages = 0;
        var newPages = 0;
        var removedPages = 0;
        var detailPages = 0;
        var changedPages = 0;
        var releaseCount = 0;
        var newFeatures = 0;
        var moduleCount = 0;
        var errors = 0;
        var succeeded = 0;
        string status;
        string? message = null;

        void Log(string level, string text)
        {
            try
            {
                repository.Log(runId, level, text);
            }
            catch (Exception)
            {
                // ログの書き込み失敗で取込自体を止めない
            }
        }

        Log("INFO", $"取込を開始しました（{options.Describe()}）");

        try
        {
            if (options.IncludeToc)
            {
                var fetched = new List<string>();
                foreach (var source in sources)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    tracker.Report("目次", $"{source.Name} の目次を取得中…");
                    try
                    {
                        var json = await fetcher.GetStringAsync(LearnUrls.TocUrl(source.TocPath), cancellationToken).ConfigureAwait(false);
                        var entries = TocParser.Parse(json, source.TocPath);
                        var (total, added) = repository.UpsertTocPages(source.Code, entries, runId);
                        tocPages += total;
                        newPages += added;
                        fetched.Add(source.Code);
                        succeeded++;
                        Log("INFO", $"目次 {source.Name}: {total} ページ（新規 {added}）");
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        errors++;
                        Log("ERROR", $"目次 {source.Name} の取得に失敗: {ex.Message}");
                    }

                    tracker.Step();
                }

                removedPages = repository.MarkRemovedPages(runId, fetched);
                if (removedPages > 0)
                {
                    Log("WARN", $"最新の目次から消えたページ: {removedPages} 件");
                }
            }

            if (options.IncludeDetails)
            {
                tracker.Report("本文", $"手順で参照する公式ページ {detailKeys.Count} 件の本文を取得中…");
                var changed = new ConcurrentBag<string>();
                var detailErrors = 0;
                var done = 0;
                using var gate = new SemaphoreSlim(Math.Max(1, options.Parallelism));
                var tasks = detailKeys.Select(async key =>
                {
                    await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        var url = LearnUrls.PageUrl(key);
                        var html = await fetcher.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                        var detail = PageParser.Parse(html);
                        if (repository.SaveDetail(key, url, detail, runId))
                        {
                            changed.Add(key);
                        }

                        Interlocked.Increment(ref done);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Interlocked.Increment(ref detailErrors);
                        var status404 = ex is SpecFetchException { Status: HttpStatusCode.NotFound };
                        try
                        {
                            repository.SaveDetailFailure(key, status404 ? "404 ページが見つからない" : ex.Message);
                        }
                        catch (Exception)
                        {
                            // 目次に無いキーは更新対象が無いので無視してよい
                        }

                        Log(status404 ? "WARN" : "ERROR", $"本文 {key}: {ex.Message}");
                    }
                    finally
                    {
                        gate.Release();
                        tracker.Step($"本文 {Volatile.Read(ref done)}/{detailKeys.Count} 件");
                    }
                }).ToList();
                await Task.WhenAll(tasks).ConfigureAwait(false);

                detailPages = done;
                changedPages = changed.Count;
                errors += detailErrors;
                if (done > 0)
                {
                    succeeded++;
                }

                Log(detailErrors == 0 ? "INFO" : "WARN",
                    $"本文: {done} 件取得（公式の更新日が変わったページ {changed.Count} 件、失敗 {detailErrors} 件）");
                foreach (var key in changed.OrderBy(k => k))
                {
                    Log("INFO", $"公式ページが更新されています: {key}");
                }
            }

            if (options.IncludeReleasePlans)
            {
                var all = new List<ReleaseFeature>();
                var complete = false;
                try
                {
                    for (var page = 1; page <= MaxReleasePages; page++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        tracker.Report("リリース計画", $"リリース計画 {page} ページ目を取得中…（{all.Count} 件）");
                        var json = await fetcher.GetStringAsync(LearnUrls.ReleasePlanUrl(page), cancellationToken).ConfigureAwait(false);
                        var result = ReleasePlanParser.Parse(json);
                        all.AddRange(result.Features);
                        tracker.Step();
                        if (!result.MoreRecords || result.Features.Count == 0)
                        {
                            complete = true;
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errors++;
                    Log("ERROR", $"リリース計画の取得に失敗（{all.Count} 件まで取得済み・今回は反映しません）: {ex.Message}");
                }

                if (complete)
                {
                    (releaseCount, newFeatures) = repository.UpsertReleaseFeatures(all, runId);
                    succeeded++;
                    Log("INFO", $"リリース計画: {releaseCount} 件（新規 {newFeatures} 件）");
                }
            }

            if (options.IncludeLearnModules)
            {
                foreach (var product in products)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    tracker.Report("学習リソース", $"Learn モジュール（{product}）を取得中…");
                    try
                    {
                        var json = await fetcher.GetStringAsync(LearnUrls.CatalogUrl(product), cancellationToken).ConfigureAwait(false);
                        var modules = CatalogParser.Parse(json, product);
                        moduleCount += repository.ReplaceModules(product, modules, runId);
                        succeeded++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        errors++;
                        Log("ERROR", $"Learn モジュール {product} の取得に失敗: {ex.Message}");
                    }

                    tracker.Step();
                }

                Log("INFO", $"Learn モジュール: {moduleCount} 件");
            }

            status = errors == 0 ? "success" : succeeded > 0 ? "partial" : "failed";
            message = $"{watch.Elapsed.TotalSeconds:0} 秒で完了。目次 {tocPages} ページ（新規 {newPages}・削除 {removedPages}）、" +
                      $"本文 {detailPages} 件（更新 {changedPages}）、リリース計画 {releaseCount} 件、Learn {moduleCount} 件、エラー {errors} 件";
        }
        catch (OperationCanceledException)
        {
            status = "cancelled";
            message = $"利用者の操作で中止しました（{watch.Elapsed.TotalSeconds:0} 秒経過）";
        }
        catch (Exception ex)
        {
            status = "failed";
            errors++;
            message = "予期しないエラーで中断しました: " + ex.Message;
        }

        Log(status is "success" ? "INFO" : "WARN", message);
        var info = new SpecRunInfo
        {
            RunId = runId,
            Status = status,
            TocPages = tocPages,
            NewPages = newPages,
            RemovedPages = removedPages,
            DetailPages = detailPages,
            ChangedPages = changedPages,
            ReleaseFeatures = releaseCount,
            NewFeatures = newFeatures,
            Modules = moduleCount,
            ErrorCount = errors,
            Message = message,
        };
        repository.FinishRun(runId, status, info, message);
        tracker.Report("完了", message);
        return info;
    }

    /// <summary>本文を取得するページ = 手順テンプレートと「新機能」欄が参照する Learn ページ。</summary>
    public static List<string> DetailKeys(MasterData master) =>
        master.Steps.Concat(master.ScenarioSteps).Select(s => s.DocRef)
            .Concat(master.Features.Select(f => f.WhatsNewDoc))
            .Concat(master.Scenarios.Select(s => LearnUrls.KeyFromUrl(s.SourceUrl)))
            .Where(d => !string.IsNullOrWhiteSpace(d) && !LearnUrls.IsExternal(d))
            .Select(d => d!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();

    /// <summary>全体の進み具合を 1 本のバーにまとめる。</summary>
    private sealed class ProgressTracker(IProgress<SpecProgress>? progress, int total)
    {
        private int _done;
        private string _stage = "";
        private int _total = Math.Max(1, total);

        public void Report(string stage, string message)
        {
            _stage = stage;
            progress?.Report(new SpecProgress(stage, Math.Min(Volatile.Read(ref _done), _total), _total, message));
        }

        public void Step(string? message = null)
        {
            var done = Interlocked.Increment(ref _done);
            if (done > _total)
            {
                _total = done;
            }

            if (message is not null)
            {
                progress?.Report(new SpecProgress(_stage, done, _total, message));
            }
        }
    }
}
