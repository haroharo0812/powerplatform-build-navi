using System.Net;
using PpNavi.Core.Data;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.Tests;

[Collection("db")]
public class SpecUpdateServiceTests
{
    private readonly DatabaseFixture _db;
    private readonly SpecRepository _repository;
    private readonly MasterData _master;

    private const string Toc = """
        {"items":[{"toc_title":"キャンバス アプリ","children":[
          {"toc_title":"空白から作る","href":"canvas-apps/create-blank-app"},
          {"toc_title":"SharePoint から","href":"canvas-apps/app-from-sharepoint"},
          {"toc_title":"発行","href":"canvas-apps/save-publish-app"},
          {"toc_title":"新着","href":"../whats-new"}]}]}
        """;

    private const string Page = """
        <html><head><meta name="ms.date" content="2026-08-01T00:00:00Z"></head>
        <body><main><h1>ページ</h1><h2 id="a">手順</h2><ol><li><p>サインインします。</p></li><li><p>選びます。</p></li></ol></main></body></html>
        """;

    public SpecUpdateServiceTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
        _master = SmallMaster.Load();
        new MasterRepository(db.Database).Replace(_master, "H");
        _repository = new SpecRepository(db.Database);
    }

    private FakeFetcher HappyFetcher()
    {
        var fetcher = new FakeFetcher()
            .On(LearnUrls.TocUrl("power-apps/maker"), Toc)
            .On(LearnUrls.ReleasePlanUrl(1), """{"morerecords":true,"totalrecords":"2","results":[{"Release Plan ID":"r1","Product name":"Power Apps","Feature name":"機能1","GA date":"10/01/2026","GeographicAreasDetails":["Japan (10 2026)"]}]}""")
            .On(LearnUrls.ReleasePlanUrl(2), """{"morerecords":false,"totalrecords":"2","results":[{"Release Plan ID":"r2","Product name":"Power Automate","Feature name":"機能2","Public preview date":"05/01/2026"}]}""")
            .On(LearnUrls.CatalogUrl("dataverse"), """{"modules":[{"uid":"d1","title":"Dataverse 入門","url":"https://learn.microsoft.com/ja-jp/training/modules/d1/?WT.mc_id=x","duration_in_minutes":20,"popularity":0.5}]}""")
            .On(LearnUrls.CatalogUrl("power-apps"), """{"modules":[{"uid":"p1","title":"Power Apps 入門","url":"https://learn.microsoft.com/ja-jp/training/modules/p1/","duration_in_minutes":30,"popularity":0.9}]}""");
        fetcher.Fallback = url => url.StartsWith(LearnUrls.Base + "power-apps/", StringComparison.Ordinal) ? Page : null;
        return fetcher;
    }

    [Fact]
    public async Task 全部取得して内部に構築する()
    {
        var fetcher = HappyFetcher();
        var reports = new List<SpecProgress>();
        var service = new SpecUpdateService(_repository, fetcher);

        var result = await service.RunAsync(_master, new SpecUpdateOptions(), new SyncProgress(reports), CancellationToken.None);

        // 本文は「目次に無い・取れない」ページ（create-environment 等）が 404 になるので一部失敗
        Assert.Equal(4, result.TocPages);
        Assert.Equal(4, result.NewPages);
        Assert.Equal(2, result.ReleaseFeatures);
        Assert.Equal(2, result.Modules);
        Assert.Equal(SpecUpdateService.DetailKeys(_master).Count(k => k.StartsWith("power-apps/")), result.DetailPages);
        Assert.Equal("partial", result.Status);
        Assert.True(result.ErrorCount > 0);

        var run = _repository.GetLatestCompletedRun()!;
        Assert.Equal(result.RunId, run.RunId);
        Assert.Contains("目次 4 ページ", run.Message);
        Assert.Contains(_repository.GetRunLogs(run.RunId), l => l.Level == "WARN" && l.Message.Contains("404"));

        Assert.Contains(reports, r => r.Stage == "目次");
        Assert.Contains(reports, r => r.Stage == "本文");
        Assert.Contains(reports, r => r.Stage == "リリース計画");
        Assert.Equal("完了", reports[^1].Stage);
        Assert.All(reports, r => Assert.True(r.Done <= r.Total));

        var info = _repository.GetDocDetail("power-apps/maker/canvas-apps/create-blank-app")!;
        Assert.Equal(new DateTime(2026, 8, 1), info.MsDate);
        Assert.Equal(["サインインします。", "選びます。"], info.Steps.Select(s => s.Text));
        Assert.Equal("2026-10", _repository.GetReleaseFeatures(["Power Apps"]).Single().JapanAvailability);
        Assert.Equal("https://learn.microsoft.com/ja-jp/training/modules/d1/", _repository.GetTopModules("dataverse", 1).Single().Url);
    }

    [Fact]
    public async Task 取り込んだ最新仕様で手順書を照合できる()
    {
        await new SpecUpdateService(_repository, HappyFetcher()).RunAsync(_master, new SpecUpdateOptions(), null, CancellationToken.None);

        var selection = new GuideSelection();
        selection.Features.Add("APP");
        var guide = new GuideBuilder(_master).Build(selection, new DbSpecSnapshot(_repository), DateTime.Now);

        var create = guide.AllSteps.Single(s => s.Key == "APP.create").Doc!;
        Assert.Equal(DocStatus.Found, create.Status);
        Assert.Equal(new DateTime(2026, 8, 1), create.MsDate);
        Assert.Equal(["サインインします。", "選びます。"], create.Excerpt);
        Assert.Equal(DocStatus.Missing, guide.AllSteps.Single(s => s.Key == "LIST.create").Doc!.Status);
        Assert.Single(guide.ReleaseTopics);
        Assert.Equal("Power Apps 入門", guide.Learning.Single().Title);
        Assert.Equal(DocStatus.Found, guide.WhatsNew.Single().Status);
        Assert.NotNull(guide.SpecAsOf);
    }

    [Fact]
    public async Task 二回目は新規ゼロで更新日の変化を数える()
    {
        var service = new SpecUpdateService(_repository, HappyFetcher());
        await service.RunAsync(_master, new SpecUpdateOptions(), null, CancellationToken.None);

        var fetcher = HappyFetcher();
        fetcher.Fallback = url => url.StartsWith(LearnUrls.Base + "power-apps/", StringComparison.Ordinal)
            ? Page.Replace("2026-08-01", "2026-09-15")
            : null;
        var second = await new SpecUpdateService(_repository, fetcher).RunAsync(_master, new SpecUpdateOptions(), null, CancellationToken.None);

        Assert.Equal(0, second.NewPages);
        Assert.Equal(0, second.NewFeatures);
        Assert.Equal(second.DetailPages, second.ChangedPages);
        Assert.True(second.ChangedPages > 0);
    }

    [Fact]
    public async Task 目次の取得に失敗しても他は続ける()
    {
        var fetcher = HappyFetcher().Fail(LearnUrls.TocUrl("power-apps/maker"), HttpStatusCode.InternalServerError);
        var result = await new SpecUpdateService(_repository, fetcher).RunAsync(_master, new SpecUpdateOptions(), null, CancellationToken.None);

        Assert.Equal("partial", result.Status);
        Assert.Equal(0, result.TocPages);
        Assert.Equal(2, result.ReleaseFeatures);
        Assert.Contains(_repository.GetRunLogs(result.RunId), l => l.Level == "ERROR" && l.Message.Contains("目次"));
    }

    [Fact]
    public async Task リリース計画が途中で失敗したら反映しない()
    {
        var fetcher = HappyFetcher().Fail(LearnUrls.ReleasePlanUrl(2), HttpStatusCode.ServiceUnavailable);
        var options = new SpecUpdateOptions { IncludeToc = false, IncludeDetails = false, IncludeLearnModules = false };
        var result = await new SpecUpdateService(_repository, fetcher).RunAsync(_master, options, null, CancellationToken.None);

        Assert.Equal("failed", result.Status);
        Assert.Equal(0, result.ReleaseFeatures);
        Assert.Empty(_repository.GetReleaseFeatures(["Power Apps"]));
        Assert.Null(_repository.GetLatestCompletedRun());
    }

    [Fact]
    public async Task 取得元を絞れる()
    {
        var fetcher = HappyFetcher();
        var options = new SpecUpdateOptions { IncludeDetails = false, IncludeReleasePlans = false, IncludeLearnModules = false };
        options.SourceCodes.Add("NOPE");
        var result = await new SpecUpdateService(_repository, fetcher).RunAsync(_master, options, null, CancellationToken.None);
        Assert.Empty(fetcher.Requested);
        Assert.Equal("success", result.Status);
        Assert.Equal("目次:1件", options.Describe());
    }

    [Fact]
    public async Task 中止できる()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var result = await new SpecUpdateService(_repository, HappyFetcher()).RunAsync(_master, new SpecUpdateOptions(), null, cancel.Token);
        Assert.Equal("cancelled", result.Status);
        Assert.Equal("cancelled", _repository.GetRuns().Single().Status);
    }

    [Fact]
    public void 本文を取るページは手順と新機能欄の参照先()
    {
        var keys = SpecUpdateService.DetailKeys(_master);
        Assert.Contains("power-apps/maker/canvas-apps/create-blank-app", keys);
        Assert.Contains("power-apps/whats-new", keys);
        Assert.DoesNotContain(keys, k => k.StartsWith("http"));
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    /// <summary>Progress&lt;T&gt; は非同期に通知するので、テストでは同期で集める。</summary>
    private sealed class SyncProgress(List<SpecProgress> list) : IProgress<SpecProgress>
    {
        public void Report(SpecProgress value)
        {
            lock (list)
            {
                list.Add(value);
            }
        }
    }
}

[Collection("db")]
public class AppServicesTests
{
    private readonly DatabaseFixture _db;

    public AppServicesTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
    }

    [Fact]
    public void 手順書を作って保存する()
    {
        var services = new AppServices(new AppConfig { ConnectionString = _db.ConnectionString }, TestPaths.SeedDirectory);
        services.SyncMaster();
        var selection = new GuideSelection();
        selection.Features.AddRange(["CANVAS_APP", "CLOUD_FLOW"]);
        selection.Choices["notify"] = "teams";

        var guide = services.CreateGuide(selection);

        Assert.True(guide.GuideId > 0);
        Assert.Contains(guide.Notices, n => n.Message.Contains("最新仕様データがまだ取得されていません"));
        Assert.Equal(guide.StepCount, services.Guides.List().Single().StepCount);
    }
}
