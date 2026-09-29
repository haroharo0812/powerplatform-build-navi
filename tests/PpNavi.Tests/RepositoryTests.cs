using PpNavi.Core.Data;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Services;

namespace PpNavi.Tests;

[Collection("db")]
public class MasterRepositoryTests
{
    private readonly DatabaseFixture _db;

    public MasterRepositoryTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
    }

    [Fact]
    public void 本番のseedを入れて読み戻すと同じ内容になる()
    {
        var master = TestPaths.RealMaster();
        var repository = new MasterRepository(_db.Database);
        repository.Replace(master, "HASH1");

        var loaded = repository.Load();
        Assert.Equal(master.Describe(), loaded.Describe());
        Assert.Equal("HASH1", repository.GetSeedHash());
        Assert.NotNull(repository.GetSeedLoadedAt());

        var original = master.Steps.Single(s => s.Key == "CLOUD_FLOW.approval");
        var roundTrip = loaded.Steps.Single(s => s.Key == "CLOUD_FLOW.approval");
        Assert.Equal(original.Body, roundTrip.Body);
        Assert.Equal(original.Phase, roundTrip.Phase);
        Assert.Equal(original.DocRef, roundTrip.DocRef);

        var scenario = loaded.FindScenario("EXPENSE")!;
        Assert.Equal(master.FindScenario("EXPENSE")!.Presets, scenario.Presets);
        Assert.Equal(["CANVAS_APP", "CLOUD_FLOW", "SP_LISTS"], scenario.Features);
        Assert.All(loaded.ScenarioSteps, s => Assert.NotNull(s.ScenarioCode));
        Assert.All(loaded.Steps, s => Assert.Null(s.ScenarioCode));
        Assert.Equal(master.FindQuestion("storage")!.Choices.Select(c => c.Code), loaded.FindQuestion("storage")!.Choices.Select(c => c.Code));
        Assert.True(loaded.FindQuestion("storage")!.Find("dataverse")!.IsPremium);
        Assert.Equal(["DATAVERSE"], loaded.FindFeature("MODEL_APP")!.Requires);
        Assert.Equal(["Dynamics 365 Customer Service", "Dynamics 365 Contact Center"], loaded.FindFeature("D365_CS")!.ReleaseProducts);
    }

    [Fact]
    public void 読み戻したマスタでも同じ手順書になる()
    {
        var master = TestPaths.RealMaster();
        var repository = new MasterRepository(_db.Database);
        repository.Replace(master, "H");
        var selection = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "INVOICE_OCR" };
        var now = new DateTime(2026, 9, 23);

        var fromSeed = new GuideBuilder(master).Build(selection, EmptySpecSnapshot.Instance, now);
        var fromDb = new GuideBuilder(repository.Load()).Build(selection, EmptySpecSnapshot.Instance, now);
        Assert.Equal(GuideRepository.ToJson(fromSeed), GuideRepository.ToJson(fromDb));
    }

    [Fact]
    public void 入れ替えは何度でもできる()
    {
        var repository = new MasterRepository(_db.Database);
        repository.Replace(SmallMaster.Load(), "A");
        repository.Replace(TestPaths.RealMaster(), "B");
        repository.Replace(SmallMaster.Load(), "C");
        Assert.Equal(SmallMaster.Load().Describe(), repository.Load().Describe());
        Assert.Equal("C", repository.GetSeedHash());
    }

    [Fact]
    public void 起動時の同期は内容が変わったときだけ入れ替える()
    {
        var services = new AppServices(new AppConfig { ConnectionString = _db.ConnectionString }, TestPaths.SeedDirectory);
        Assert.True(services.SyncMaster().Changed);
        Assert.False(services.SyncMaster().Changed);
        Assert.True(services.SyncMaster(force: true).Changed);
        Assert.Equal(TestPaths.RealMaster().Describe(), services.Master.Describe());
    }

    [Fact]
    public void seedに誤りがあれば入れ替えない()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ppnavi-badseed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "a.txt"), "@feature X\nname: 名前だけ");
            var services = new AppServices(new AppConfig { ConnectionString = _db.ConnectionString }, directory);
            var ex = Assert.Throws<InvalidDataException>(() => services.SyncMaster());
            Assert.Contains("brand", ex.Message);
            Assert.Null(new MasterRepository(_db.Database).GetSeedHash());
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}

[Collection("db")]
public class SpecRepositoryTests
{
    private readonly DatabaseFixture _db;
    private readonly SpecRepository _repository;

    public SpecRepositoryTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
        _repository = new SpecRepository(db.Database);
        new MasterRepository(db.Database).Replace(SmallMaster.Load(), "H");
    }

    private static List<TocEntry> Entries(params string[] keys) =>
        keys.Select(k => new TocEntry(k, "題:" + k, "パン > " + k, 1, "https://learn.microsoft.com/ja-jp/" + k)).ToList();

    [Fact]
    public void 目次の新規と消えたページを数える()
    {
        var run1 = _repository.StartRun("t");
        Assert.Equal((3, 3), _repository.UpsertTocPages("SRC_APPS", Entries("a/1", "a/2", "a/3"), run1));
        Assert.Equal(0, _repository.MarkRemovedPages(run1, ["SRC_APPS"]));

        var run2 = _repository.StartRun("t");
        Assert.Equal((3, 1), _repository.UpsertTocPages("SRC_APPS", Entries("a/1", "a/2", "a/4"), run2));
        Assert.Equal(1, _repository.MarkRemovedPages(run2, ["SRC_APPS"]));

        var docs = _repository.GetDocInfos(["a/1", "a/3", "a/4", "zzz"]);
        Assert.Equal(3, docs.Count);
        Assert.True(docs["a/1"].IsCurrent);
        Assert.False(docs["a/3"].IsCurrent);
        Assert.Equal(run2, docs["a/4"].FirstSeenRun);

        // 取得に失敗した取得元のページは「消えた」扱いにしない
        var run3 = _repository.StartRun("t");
        Assert.Equal(0, _repository.MarkRemovedPages(run3, []));
        Assert.Equal(0, _repository.MarkRemovedPages(run3, ["OTHER"]));

        // 戻ってきたら現行に戻る
        _repository.UpsertTocPages("SRC_APPS", Entries("a/3"), run3);
        Assert.True(_repository.GetDocInfos(["a/3"])["a/3"].IsCurrent);
    }

    [Fact]
    public void ページ本文の更新日の変化を検出する()
    {
        var run = _repository.StartRun("t");
        _repository.UpsertTocPages("SRC_APPS", Entries("p/x"), run);

        var detail = new PageDetail { Title = "題名", MsDate = new DateTime(2026, 1, 10) };
        detail.Headings.Add(new PageHeading(2, "見出し"));
        detail.Steps.Add(new PageStep("見出し", "手順1"));
        detail.Steps.Add(new PageStep("見出し", "手順2"));
        Assert.False(_repository.SaveDetail("p/x", "u", detail, run));   // 初回は比較対象が無い
        Assert.False(_repository.SaveDetail("p/x", "u", detail, run));   // 同じ日付

        var newer = new PageDetail { Title = "新しい題名", MsDate = new DateTime(2026, 8, 1) };
        newer.Steps.Add(new PageStep(null, "新しい手順"));
        Assert.True(_repository.SaveDetail("p/x", "u", newer, run));

        var info = _repository.GetDocDetail("p/x")!;
        Assert.Equal("新しい題名", info.PageTitle);
        Assert.Equal(new DateTime(2026, 8, 1), info.MsDate);
        Assert.Equal(new DateTime(2026, 1, 10), info.PrevMsDate);
        Assert.Equal(["新しい手順"], info.Steps.Select(s => s.Text));
        Assert.Empty(info.Headings);
        Assert.Equal("本文取得済み", info.StateText);
    }

    [Fact]
    public void 目次に無いページも本文を保存できる()
    {
        var run = _repository.StartRun("t");
        _repository.SaveDetail("outside/page", "https://learn.microsoft.com/ja-jp/outside/page", new PageDetail { Title = "外" }, run);
        var info = _repository.GetDocDetail("outside/page")!;
        Assert.Equal(SpecRepository.DirectSourceCode, info.SourceCode);
        Assert.True(info.IsCurrent);

        // 後で目次に現れたら、その取得元に付け替わる
        _repository.UpsertTocPages("SRC_APPS", Entries("outside/page"), run);
        Assert.Equal("SRC_APPS", _repository.GetDocDetail("outside/page")!.SourceCode);
    }

    [Fact]
    public void 取得失敗を記録する()
    {
        var run = _repository.StartRun("t");
        _repository.UpsertTocPages("SRC_APPS", Entries("p/y"), run);
        _repository.SaveDetailFailure("p/y", "404 ページが見つからない");
        Assert.Equal("404 ページが見つからない", _repository.GetDocDetail("p/y")!.DetailStatus);
    }

    [Fact]
    public void 手順の抜粋は上限までに絞る()
    {
        var run = _repository.StartRun("t");
        _repository.UpsertTocPages("SRC_APPS", Entries("p/z"), run);
        var detail = new PageDetail();
        for (var i = 1; i <= 20; i++)
        {
            detail.Steps.Add(new PageStep(null, $"手順{i}"));
        }

        _repository.SaveDetail("p/z", "u", detail, run);
        Assert.Equal(5, _repository.GetDocInfos(["p/z"], maxSteps: 5)["p/z"].Steps.Count);
        Assert.Equal(20, _repository.GetDocDetail("p/z")!.Steps.Count);
    }

    [Fact]
    public void ページ検索()
    {
        var run = _repository.StartRun("t");
        _repository.UpsertTocPages("SRC_APPS", Entries("power-apps/maker/canvas-apps/share-app", "power-apps/maker/x_y"), run);
        Assert.Single(_repository.SearchPages("share", null, false, false));
        Assert.Single(_repository.SearchPages("x_y", null, false, false));          // _ はワイルドカードにしない
        Assert.Empty(_repository.SearchPages("x%y", null, false, false));
        Assert.Equal(2, _repository.SearchPages(null, "SRC_APPS", false, false).Count);
        Assert.Empty(_repository.SearchPages(null, null, true, false));
        Assert.Empty(_repository.SearchPages(null, null, false, true));

        var stats = _repository.GetSourceStats();
        Assert.Equal(2, stats.Single(s => s.SourceCode == "SRC_APPS").CurrentPages);
    }

    [Fact]
    public void リリース計画の新規と消えた機能()
    {
        ReleaseFeature F(string id, string product = "Power Apps") => new()
        {
            Id = id, ProductName = product, FeatureName = "機能" + id, GaDate = new DateTime(2026, 10, 1), JapanAvailability = "2026-10",
            BusinessValue = new string('あ', 5000),
        };

        var run1 = _repository.StartRun("t");
        Assert.Equal((3, 3), _repository.UpsertReleaseFeatures([F("1"), F("2"), F("3", "Power Automate")], run1));
        var run2 = _repository.StartRun("t");
        Assert.Equal((2, 1), _repository.UpsertReleaseFeatures([F("1"), F("4")], run2));

        var apps = _repository.GetReleaseFeatures(["Power Apps"]);
        Assert.Equal(["1", "4"], apps.Select(a => a.Id).Order());
        Assert.Equal(5000, apps[0].BusinessValue!.Length);
        Assert.Empty(_repository.GetReleaseFeatures(["Power Automate"]));
        Assert.Equal(["Power Apps"], _repository.GetReleaseProducts());
        Assert.Equal(2, _repository.SearchReleases("機能", null, true).Count);
        Assert.Single(_repository.SearchReleases("機能4", "Power Apps", false));
    }

    [Fact]
    public void Learnモジュールは製品ごとに入れ替える()
    {
        var run = _repository.StartRun("t");
        LearnModule M(string uid, double popularity) => new() { Uid = uid, Product = "power-apps", Title = "題" + uid, Url = "https://x/" + uid, Popularity = popularity, DurationMinutes = 10 };
        Assert.Equal(3, _repository.ReplaceModules("power-apps", [M("a", 1), M("b", 3), M("c", 2)], run));
        Assert.Equal(["b", "c"], _repository.GetTopModules("power-apps", 2).Select(m => m.Uid));
        Assert.Equal(1, _repository.ReplaceModules("power-apps", [M("z", 1)], run));
        Assert.Equal(["z"], _repository.GetTopModules("power-apps", 5).Select(m => m.Uid));
        Assert.Equal((0, 0, 0, 1), _repository.GetTotals());
    }

    [Fact]
    public void 取込の記録と中途半端な記録の後始末()
    {
        var run = _repository.StartRun("オプション");
        _repository.Log(run, "INFO", "ログ" + new string('x', 3000));
        Assert.Null(_repository.GetLatestCompletedRun());
        Assert.Equal(1, _repository.CloseStaleRuns());
        Assert.Equal("cancelled", _repository.GetRuns().Single().Status);

        var run2 = _repository.StartRun("オプション");
        _repository.FinishRun(run2, "partial", new SpecRunInfo { TocPages = 10, ErrorCount = 1 }, "メッセージ");
        var latest = _repository.GetLatestCompletedRun()!;
        Assert.Equal(run2, latest.RunId);
        Assert.Equal("一部失敗", latest.StatusText);
        Assert.Equal(10, latest.TocPages);
        Assert.NotNull(latest.FinishedAt);
        Assert.Equal(2000, _repository.GetRunLogs(run).Single().Message.Length);
    }
}

[Collection("db")]
public class GuideRepositoryTests
{
    private readonly GuideRepository _repository;

    public GuideRepositoryTests(DatabaseFixture db)
    {
        db.Reset();
        _repository = new GuideRepository(db.Database);
    }

    [Fact]
    public void 保存して一覧と本文を読み戻せる()
    {
        var guide = new GuideBuilder(SmallMaster.Load()).Build(
            new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "EXP" }, new FakeSnapshot(), new DateTime(2026, 9, 23, 8, 30, 0));
        var id = _repository.Save(guide);

        Assert.Equal(id, guide.GuideId);
        var summary = Assert.Single(_repository.List());
        Assert.Equal("経費精算 構築手順書", summary.Title);
        Assert.Equal("シナリオ", summary.ModeText);
        Assert.Equal("EXP", summary.ScenarioCode);
        Assert.Equal(guide.StepCount, summary.StepCount);
        Assert.Equal(guide.TotalMinutes, summary.TotalMinutes);
        Assert.Equal(new DateTime(2026, 9, 23, 8, 30, 0), summary.CreatedAt);

        var loaded = _repository.Load(id)!;
        Assert.Equal(id, loaded.GuideId);
        Assert.Equal(GuideRepository.ToJson(guide), GuideRepository.ToJson(loaded));

        Assert.True(_repository.Delete(id));
        Assert.False(_repository.Delete(id));
        Assert.Null(_repository.Load(id));
    }
}
