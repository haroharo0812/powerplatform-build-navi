using System.Text;
using PpNavi.Core.Data;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.Tests;

/// <summary>
/// 本物の Microsoft Learn / リリース プランナーから取得する実地検証。
/// 環境変数 PPNAVI_LIVE=1 のときだけ動く（通常のテスト実行ではネットワークに出ない）。
/// 取得先はテスト用 DB（PpBuildNaviDb_Test）。結果は %TEMP%\ppnavi-live-report.txt に書く。
/// </summary>
[Collection("db")]
public class LiveSpecTests(DatabaseFixture db)
{
    private static bool Enabled => Environment.GetEnvironmentVariable("PPNAVI_LIVE") == "1";

    [Fact]
    public async Task 本物の最新仕様を取り込み_手順の参照先がすべて目次にある()
    {
        if (!Enabled)
        {
            return;
        }

        db.Reset();
        var services = new AppServices(new AppConfig { ConnectionString = db.ConnectionString }, TestPaths.SeedDirectory);
        services.SyncMaster();
        using var fetcher = new HttpSpecFetcher();
        var started = DateTime.Now;
        var result = await services.CreateSpecUpdater(fetcher)
            .RunAsync(services.Master, new SpecUpdateOptions(), null, CancellationToken.None);

        var report = new StringBuilder();
        report.AppendLine($"status={result.Status} elapsed={(DateTime.Now - started).TotalSeconds:0}s");
        report.AppendLine(result.Message);
        foreach (var log in services.Specs.GetRunLogs(result.RunId).Where(l => l.Level != "INFO"))
        {
            report.AppendLine($"{log.Level} {log.Message}");
        }

        var keys = SpecUpdateService.DetailKeys(services.Master);
        var docs = services.Specs.GetDocInfos(keys);
        var missing = keys.Where(k => !docs.TryGetValue(k, out var d) || d.SourceCode == "DIRECT" || !d.IsCurrent).ToList();
        report.AppendLine($"参照ページ {keys.Count} 件 / 目次に無い {missing.Count} 件");
        foreach (var key in missing)
        {
            report.AppendLine("  MISSING " + key + (docs.TryGetValue(key, out var d) ? $" ({d.SourceCode}, {d.DetailStatus})" : ""));
        }

        var noSteps = keys.Where(k => docs.TryGetValue(k, out var d) && d.Steps.Count == 0).ToList();
        report.AppendLine($"手順の抜粋が取れなかったページ {noSteps.Count} 件");

        foreach (var scenario in services.Master.Scenarios)
        {
            var guide = services.BuildGuide(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = scenario.Code });
            report.AppendLine($"{scenario.Code}: {guide.StepCount} 手順 / 問題 {guide.DocProblemCount} / リリース {guide.ReleaseTopics.Count} / 学習 {guide.Learning.Count}");
        }

        File.WriteAllText(Path.Combine(Path.GetTempPath(), "ppnavi-live-report.txt"), report.ToString());

        Assert.NotEqual("failed", result.Status);
        Assert.True(result.TocPages > 5000, result.Message);
        Assert.True(result.ReleaseFeatures > 500, result.Message);
        Assert.True(result.Modules > 100, result.Message);
        Assert.Empty(missing);
    }

    [Fact]
    public async Task 本物の公開情報からシナリオ候補を集めて検索する()
    {
        if (!Enabled)
        {
            return;
        }

        db.Reset();
        var services = new AppServices(new AppConfig { ConnectionString = db.ConnectionString }, TestPaths.SeedDirectory);
        services.SyncMaster();
        using var fetcher = new HttpSpecFetcher();
        var service = services.CreateCandidateService(fetcher);
        var started = DateTime.Now;
        var catalog = await service.CollectCatalogAsync(services.Master, null, CancellationToken.None);
        var catalogSeconds = (DateTime.Now - started).TotalSeconds;
        var searches = new List<CandidateCollectResult>();
        foreach (var keyword in new[] { "請求書 自動化", "在庫 管理", "承認 ワークフロー" })
        {
            searches.Add(await service.SearchAsync(services.Master, keyword, CancellationToken.None));
        }

        var report = new StringBuilder();
        report.AppendLine($"catalog: {catalog.Message} ({catalogSeconds:0}s)");
        foreach (var search in searches)
        {
            report.AppendLine("search: " + search.Message);
        }

        foreach (var c in services.Candidates.List(null, null, null))
        {
            report.AppendLine($"[{c.KindText}] {c.Title} | {c.Category} | {string.Join(",", c.SuggestedFeatures)} | {c.PublishedDate:yyyy-MM-dd} | {c.SourceUrl}");
        }

        File.WriteAllText(Path.Combine(Path.GetTempPath(), "ppnavi-live-candidates.txt"), report.ToString());
        Assert.True(catalog.Found >= 40, catalog.Message);
        Assert.All(searches, s => Assert.True(s.Found > 0, s.Message));
        Assert.All(services.Candidates.List(null, null, null), c => Assert.StartsWith("https://", c.SourceUrl));
    }
}
