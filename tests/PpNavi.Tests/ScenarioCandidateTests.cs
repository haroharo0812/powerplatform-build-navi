using System.Net;
using PpNavi.Core.Data;
using PpNavi.Core.Export;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Seed;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.Tests;

public class CandidateLogicTests
{
    [Fact]
    public void seedに公開シナリオ集とキーワードがある()
    {
        var master = TestPaths.RealMaster();
        Assert.Equal(3, master.CaseSources.Count);
        Assert.Contains(master.CaseSources, c => c.TocPath == "power-platform/architecture" && c.Include.Contains("solution-ideas/"));
        Assert.All(master.Features.Where(f => f.Selectable), f => Assert.NotEmpty(f.Keywords));
    }

    [Fact]
    public void 利用者追加用のコードはseedで使えない()
    {
        var result = SeedLoader.LoadText(SmallMaster.Text.Replace("@scenario EXP", "@scenario U0001").Replace("@sstep EXP.columns", "@sstep U0001.columns"));
        Assert.Contains(result.Errors, e => e.Contains("U0001") && e.Contains("候補から追加したシナリオ用"));
    }

    [Fact]
    public void LearnのURLを扱う()
    {
        Assert.Equal("power-platform/architecture/solution-ideas/app-evvie",
            LearnUrls.KeyFromUrl("https://learn.microsoft.com/ja-jp/power-platform/architecture/solution-ideas/app-evvie?source=x#top"));
        Assert.Null(LearnUrls.KeyFromUrl("https://learn.microsoft.com/en-us/power-apps/"));
        Assert.Null(LearnUrls.KeyFromUrl("https://example.com/ja-jp/a"));
        Assert.Equal("https://learn.microsoft.com/ja-jp/training/modules/x", LearnUrls.CanonicalUrl("https://learn.microsoft.com/ja-jp/training/modules/x/?WT.mc_id=1"));
        Assert.Equal("https://example.com/case", LearnUrls.CanonicalUrl(" https://example.com/case?utm=1 "));
        Assert.Contains("search=%E8%AB%8B%E6%B1%82%E6%9B%B8", LearnUrls.SearchUrl("請求書", 25, 25));
        Assert.Contains("&$skip=25", LearnUrls.SearchUrl("請求書", 25, 25));
    }

    [Fact]
    public void 実物の検索結果を読む()
    {
        var hits = LearnSearchParser.Parse(TestPaths.ReadData("learn-search-invoice.json"));
        Assert.Equal(25, hits.Count);
        Assert.All(hits, h => Assert.StartsWith("https://learn.microsoft.com/ja-jp/", h.Url));
        Assert.Contains(hits, h => h.Url.Contains("ai-builder/flow-invoice-processing") && h.LastUpdated is not null);
        Assert.Throws<FormatException>(() => LearnSearchParser.Parse("{\"x\":1}"));
    }

    [Theory]
    [InlineData("power-platform/architecture/reference-architectures/vendor-invoice-integration", "Documentation", true)]
    [InlineData("ai-builder/flow-invoice-processing", "Documentation", true)]
    [InlineData("training/modules/ai-builder-invoice-processing", "Training", true)]
    [InlineData("training/paths/work-automation-flow", "Training", true)]
    [InlineData("training/powerplatform", "Training", false)]
    [InlineData("power-apps", "Documentation", false)]
    [InlineData("dynamics365/finance", "Documentation", false)]
    [InlineData("dynamics365/finance/accounts-payable/vendor-invoice-automation", "Documentation", false)]
    [InlineData("dynamics365/sales/create-edit-invoice-sales", "Documentation", true)]
    [InlineData("microsoft-365/commerce/billing-and-payments/understand-your-invoice", "Documentation", false)]
    [InlineData("azure/ai-services/document-intelligence/overview", "Documentation", false)]
    [InlineData("power-platform/admin/environments-overview", "Documentation", false)]
    [InlineData("dynamics365/release-plan/2026wave1/smb/x", "Documentation", false)]
    [InlineData("power-automate/add-condition", "Credential", false)]
    public void 検索結果からシナリオらしいページだけ残す(string key, string category, bool expected)
    {
        Assert.Equal(expected, ScenarioCandidateService.IsScenarioLike(key, category));
    }

    [Fact]
    public void 題名の一致とシナリオらしい場所で点を付ける()
    {
        var hit = new LearnSearchHit("請求書の自動化", "u", "ベンダーの請求書", null, "Documentation", []);
        Assert.Equal(3 + 1 + 2, ScenarioCandidateService.Score(hit, "power-platform/architecture/reference-architectures/x", ["請求書"]));
        Assert.Equal(4, ScenarioCandidateService.Score(hit, "ai-builder/overview", ["請求書"]));
        Assert.Equal(0, ScenarioCandidateService.Score(hit, "power-platform/guidance/x", ["在庫"]));
    }

    [Fact]
    public void 公開シナリオ集の対象ページと分類()
    {
        var source = new CaseSource { Code = "A", Name = "n", TocPath = "power-platform/architecture", Include = ["solution-ideas/", "reference-architectures"] };
        Assert.True(ScenarioCandidateService.IsCatalogPage(source, "power-platform/architecture/solution-ideas/app-evvie"));
        Assert.True(ScenarioCandidateService.IsCatalogPage(source, "power-platform/architecture/reference-architectures/x"));
        Assert.False(ScenarioCandidateService.IsCatalogPage(source, "power-platform/architecture/solution-ideas"));
        Assert.False(ScenarioCandidateService.IsCatalogPage(source, "power-platform/architecture/key-concepts/x"));
        Assert.Equal("ソリューションのアイデア > 医療", ScenarioCandidateService.CategoryOf("センター > ソリューションのアイデア > 医療 > ページ"));
        Assert.Null(ScenarioCandidateService.CategoryOf("センター > ページ"));
    }

    [Fact]
    public void 本文から機能群を推定する()
    {
        var master = TestPaths.RealMaster();
        Assert.Equal(["CLOUD_FLOW", "AI_BUILDER"],
            FeatureGuesser.Guess(master, "Power Automate と AI Builder を使用してベンダーの請求を自動化する"));
        Assert.Equal(["MODEL_APP", "COPILOT_STUDIO"],
            FeatureGuesser.Guess(master, "モデル駆動型アプリで Copilot Studio エージェントを使用する（Power Apps）"));
        Assert.Contains("CANVAS_APP", FeatureGuesser.Guess(master, "キャンバス アプリとモデル駆動型アプリ"));
        Assert.DoesNotContain("D365_CS", FeatureGuesser.Guess(master, "実際のケース スタディ"));
        Assert.Empty(FeatureGuesser.Guess(master, null));
    }

    [Fact]
    public void 機能群から希望の初期値を推定する()
    {
        var master = TestPaths.RealMaster();
        var portal = FeatureGuesser.GuessPresets(master, ["POWER_PAGES", "CLOUD_FLOW"]);
        Assert.Equal("dataverse", portal["storage"]);
        Assert.Equal("external", portal["users"]);
        Assert.Equal("premium", portal["license"]);

        var lists = FeatureGuesser.GuessPresets(master, ["CANVAS_APP", "SP_LISTS"]);
        Assert.Empty(lists);   // SharePoint・M365 はどちらも既定値なので初期値として持たない

        var bot = FeatureGuesser.GuessPresets(master, ["COPILOT_STUDIO"]);
        Assert.Equal("yes", bot["ai"]);
        Assert.False(FeatureGuesser.GuessPresets(master, ["D365_BC"]).ContainsKey("storage"));
    }

    [Fact]
    public void 追加前の検査()
    {
        var master = TestPaths.RealMaster();
        var input = new CustomScenarioInput { Name = "経費精算の申請・承認", Summary = "", SourceUrl = "ftp://x", SourceTitle = "" };
        input.Features.Add("NOPE");
        input.Presets["storage"] = "nas";
        var problems = ScenarioCandidateService.Validate(master, input);
        Assert.Contains(problems, p => p.Contains("概要"));
        Assert.Contains(problems, p => p.Contains("出典 URL"));
        Assert.Contains(problems, p => p.Contains("出典の題名"));
        Assert.Contains(problems, p => p.Contains("1 つ以上"));
        Assert.Contains(problems, p => p.Contains("NOPE"));
        Assert.Contains(problems, p => p.Contains("storage=nas"));
        Assert.Contains(problems, p => p.Contains("同じ名前"));
    }
}

[Collection("db")]
public class ScenarioCandidateServiceTests
{
    private readonly DatabaseFixture _db;
    private readonly AppServices _services;

    private const string ArchToc = """
        {"items":[{"toc_title":"センター","href":"./","children":[
          {"toc_title":"ソリューションのアイデア","children":[
            {"toc_title":"Overview","href":"solution-ideas/"},
            {"toc_title":"Operations","children":[{"toc_title":"車両検査","href":"solution-ideas/app-evvie"}]}]},
          {"toc_title":"参照アーキテクチャ","children":[
            {"toc_title":"ビジネス プロセスを自動化する","children":[{"toc_title":"請求の自動化","href":"reference-architectures/vendor-invoice-integration"}]}]},
          {"toc_title":"主要な概念","children":[{"toc_title":"ExpressRoute","href":"key-concepts/expressroute/overview"}]}]}]}
        """;

    private const string CaseToc = """
        {"items":[{"toc_title":"ガイダンス","children":[{"toc_title":"実際のケース スタディ","children":[
          {"toc_title":"Overview","href":"case-studies/"},
          {"toc_title":"コールセンターの改善","href":"case-studies/contact-center"}]}]}]}
        """;

    private static string Page(string title, string description, string date) => $"""
        <html><head><meta name="description" content="{description}"><meta name="ms.date" content="{date}T00:00:00Z"></head>
        <body><main><h1>{title}</h1><h2 id="a">アーキテクチャ</h2></main></body></html>
        """;

    public ScenarioCandidateServiceTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
        _services = new AppServices(new AppConfig { ConnectionString = db.ConnectionString }, TestPaths.SeedDirectory);
        _services.SyncMaster();
    }

    private FakeFetcher Fetcher()
    {
        var fetcher = new FakeFetcher()
            .On(LearnUrls.TocUrl("power-platform/architecture"), ArchToc)
            .On(LearnUrls.TocUrl("power-platform/guidance"), CaseToc)
            .On(LearnUrls.PageUrl("power-platform/architecture/solution-ideas/app-evvie"),
                Page("EVVIE で車両検査に革命を起こす", "Power Apps のキャンバス アプリと Dataverse で車両検査を行う", "2026-05-01"))
            .On(LearnUrls.PageUrl("power-platform/architecture/reference-architectures/vendor-invoice-integration"),
                Page("Power Automate と AI Builder を使用してベンダーの請求を自動化する", "請求書を読み取り、承認に回す", "2026-06-10"))
            .On(LearnUrls.PageUrl("power-platform/guidance/case-studies/contact-center"),
                Page("コールセンターの改善", "Copilot Studio のエージェントで問い合わせに回答", "2025-12-01"));
        return fetcher;
    }

    [Fact]
    public async Task 公開シナリオ集から出典つきの候補を集める()
    {
        var fetcher = Fetcher();
        var service = _services.CreateCandidateService(fetcher);

        var result = await service.CollectCatalogAsync(_services.Master, null, CancellationToken.None);

        Assert.Equal(3, result.Found);
        Assert.Equal(3, result.New);
        Assert.Equal(0, result.Errors);
        var list = _services.Candidates.List(null, null, null);
        Assert.Equal(3, list.Count);
        var invoice = list.Single(c => c.SourceUrl.EndsWith("vendor-invoice-integration"));
        Assert.Equal("https://learn.microsoft.com/ja-jp/power-platform/architecture/reference-architectures/vendor-invoice-integration", invoice.SourceUrl);
        Assert.Equal("Power Platform アーキテクチャ センター（参照アーキテクチャ）", invoice.SourceName);
        Assert.Equal(ScenarioCandidate.CatalogKind, invoice.SourceKind);
        Assert.Equal("参照アーキテクチャ > ビジネス プロセスを自動化する", invoice.Category);
        Assert.Equal(new DateTime(2026, 6, 10), invoice.PublishedDate);
        Assert.Equal("請求書を読み取り、承認に回す", invoice.Description);
        Assert.Equal(["CLOUD_FLOW", "AI_BUILDER"], invoice.SuggestedFeatures);
        Assert.Equal(["COPILOT_STUDIO"], list.Single(c => c.SourceUrl.EndsWith("contact-center")).SuggestedFeatures);
        Assert.DoesNotContain(list, c => c.SourceUrl.Contains("key-concepts"));
        Assert.DoesNotContain(fetcher.Requested, u => u.EndsWith("/solution-ideas") || u.EndsWith("/case-studies"));

        // 除外した候補は、集め直しても除外のまま（新規にも数えない）
        service.Dismiss(invoice.CandidateId);
        var again = await service.CollectCatalogAsync(_services.Master, null, CancellationToken.None);
        Assert.Equal(0, again.New);
        Assert.Equal(ScenarioCandidate.DismissedStatus, _services.Candidates.Get(invoice.CandidateId)!.Status);
        Assert.Equal((2, 0, 1), _services.Candidates.Counts());
        service.Restore(invoice.CandidateId);
        Assert.Equal(ScenarioCandidate.NewStatus, _services.Candidates.Get(invoice.CandidateId)!.Status);
    }

    [Fact]
    public async Task ページが取れなくても目次の題名で候補にする()
    {
        var fetcher = Fetcher().Fail(LearnUrls.PageUrl("power-platform/architecture/solution-ideas/app-evvie"), HttpStatusCode.InternalServerError);
        var result = await _services.CreateCandidateService(fetcher).CollectCatalogAsync(_services.Master, null, CancellationToken.None);
        Assert.Equal(3, result.Found);
        Assert.Equal(1, result.Errors);
        Assert.Contains("app-evvie", result.Message);
        Assert.Equal("車両検査", _services.Candidates.List("車両", null, null).Single().Title);
    }

    [Fact]
    public async Task キーワード検索の結果を絞り込んで候補にする()
    {
        var keyword = "請求書 自動化";
        var fetcher = new FakeFetcher()
            .On(LearnUrls.SearchUrl(keyword, 0, ScenarioCandidateService.SearchPageSize), TestPaths.ReadData("learn-search-invoice.json"))
            .On(LearnUrls.SearchUrl(keyword, 25, ScenarioCandidateService.SearchPageSize), """{"results":[]}""");

        var result = await _services.CreateCandidateService(fetcher).SearchAsync(_services.Master, keyword, CancellationToken.None);

        var list = _services.Candidates.List(null, null, ScenarioCandidate.SearchKind);
        Assert.Equal(result.Found, list.Count);
        Assert.True(list.Count >= 5, result.Message);
        Assert.All(list, c =>
        {
            Assert.StartsWith("https://learn.microsoft.com/ja-jp/", c.SourceUrl);
            Assert.Equal(keyword, c.SearchKeyword);
            Assert.Equal(ScenarioCandidateService.SearchSourceName, c.SourceName);
        });
        Assert.Contains(list, c => c.SourceUrl.EndsWith("power-platform/architecture/reference-architectures/vendor-invoice-integration"));
        Assert.Contains(list, c => c.SourceUrl.EndsWith("ai-builder/flow-invoice-processing"));
        Assert.DoesNotContain(list, c => c.SourceUrl.Contains("microsoft-365") || c.SourceUrl.Contains("/azure/") || c.SourceUrl.Contains("release-plan")
                                         || c.SourceUrl.Contains("dynamics365/finance"));
        Assert.All(list, c => Assert.NotEmpty(c.SuggestedFeatures));
        await Assert.ThrowsAsync<ArgumentException>(() => _services.CreateCandidateService(fetcher).SearchAsync(_services.Master, " ", CancellationToken.None));
    }

    [Fact]
    public async Task URLを指定して候補に加える()
    {
        var fetcher = new FakeFetcher().On("https://example.com/cases/inventory", Page("在庫管理の事例", "SharePoint リストと Power Automate で在庫を管理", "2026-01-20"));
        var candidate = await _services.CreateCandidateService(fetcher).AddUrlAsync(_services.Master, "https://example.com/cases/inventory?utm=1", CancellationToken.None);
        Assert.True(candidate.CandidateId > 0);
        Assert.Equal("https://example.com/cases/inventory", candidate.SourceUrl);
        Assert.Equal("URL 指定（example.com）", candidate.SourceName);
        Assert.Equal(["SP_LISTS", "CLOUD_FLOW"], candidate.SuggestedFeatures);
        await Assert.ThrowsAsync<ArgumentException>(() => _services.CreateCandidateService(fetcher).AddUrlAsync(_services.Master, "file://c:/x", CancellationToken.None));
    }

    [Fact]
    public async Task 選んだ候補だけをシナリオとして追加し出典が手順書まで届く()
    {
        var service = _services.CreateCandidateService(Fetcher());
        await service.CollectCatalogAsync(_services.Master, null, CancellationToken.None);
        var candidate = _services.Candidates.List("請求", null, null).Single();

        var input = new CustomScenarioInput
        {
            CandidateId = candidate.CandidateId,
            Category = "公開事例から追加",
            Name = "ベンダー請求の自動化（公開事例）",
            Summary = candidate.Description!,
            SourceUrl = candidate.SourceUrl,
            SourceTitle = candidate.Title,
            SourceName = candidate.SourceName,
            SourceDate = candidate.PublishedDate,
        };
        input.Features.AddRange(candidate.SuggestedFeatures);
        input.Presets["license"] = "premium";
        var code = service.AddScenario(_services.Master, input);

        Assert.Equal("U0001", code);
        Assert.Equal(ScenarioCandidate.AddedStatus, _services.Candidates.Get(candidate.CandidateId)!.Status);
        _services.InvalidateMaster();
        var scenario = _services.Master.FindScenario(code)!;
        Assert.True(scenario.IsCustom);
        Assert.Equal(candidate.SourceUrl, scenario.SourceUrl);
        Assert.Equal(new DateTime(2026, 6, 10), scenario.SourceDate);
        Assert.Contains("power-platform/architecture/reference-architectures/vendor-invoice-integration", SpecUpdateService.DetailKeys(_services.Master));

        // 手順書: 出典が概要に載り、事前準備の最初に出典を読む手順が入る
        var guide = _services.BuildGuide(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = code });
        Assert.Equal(candidate.SourceUrl, guide.ScenarioSourceUrl);
        Assert.True(guide.ScenarioIsCustom);
        var first = guide.Chapters[0].Steps[0];
        Assert.Equal(code + GuideBuilder.SourceStepSuffix, first.Key);
        Assert.Equal(DocStatus.Reference, first.Doc!.Status);
        Assert.Equal(candidate.SourceUrl, first.Doc.Url);
        Assert.Equal(0, guide.DocProblemCount);
        Assert.Contains(guide.Features, f => f.Code == "AI_BUILDER");
        Assert.Contains(guide.Choices, c => c.Question == "ライセンスの前提" && c.FromScenario);
        Assert.Contains(candidate.SourceUrl, HtmlExporter.Export(guide));
        Assert.Contains($"**出典:** [{candidate.Title}]({candidate.SourceUrl})", MarkdownExporter.Export(guide));
        Assert.Contains(candidate.SourceUrl, TextExporter.Export(guide));

        // 2 件目は U0002、同名は拒否
        var second = _services.Candidates.List("車両", null, null).Single();
        var input2 = new CustomScenarioInput { CandidateId = second.CandidateId, Name = "車両点検", Summary = "s", SourceUrl = second.SourceUrl, SourceTitle = second.Title };
        input2.Features.Add("CANVAS_APP");
        Assert.Equal("U0002", service.AddScenario(_services.Master, input2));
        _services.InvalidateMaster();
        Assert.Throws<InvalidOperationException>(() => service.AddScenario(_services.Master, input2));

        // seed を入れ替えても追加したシナリオは残る
        _services.SyncMaster(force: true);
        Assert.NotNull(_services.Master.FindScenario("U0001"));

        // 削除すると候補は未追加に戻る
        Assert.True(service.DeleteScenario(code));
        Assert.Equal(ScenarioCandidate.NewStatus, _services.Candidates.Get(candidate.CandidateId)!.Status);
        _services.InvalidateMaster();
        Assert.Null(_services.Master.FindScenario(code));
    }
}
