using PpNavi.Core.Data;
using PpNavi.Core.Export;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Services;

namespace PpNavi.Tests;

public class StepBodyTests
{
    private static StepReviewRow Row(IEnumerable<PageStep> steps, IEnumerable<PageHeading>? headings = null) => new()
    {
        StepKey = "APP.create",
        Title = "アプリ作成",
        FeatureName = "Power Apps キャンバス アプリ",
        DocKey = "power-apps/maker/canvas-apps/create-blank-app",
        DocUrl = "https://learn.microsoft.com/ja-jp/power-apps/maker/canvas-apps/create-blank-app",
        DocTitle = "空白のキャンバス アプリを作成する",
        DocDate = new DateTime(2026, 9, 15),
        Status = StepReviewStatus.Changed,
        OfficialSteps = steps.ToList(),
        OfficialHeadings = headings?.ToList() ?? [],
    };

    private static StepTemplate Seed() => SmallMaster.Load().Steps.Single(s => s.Key == "APP.create");

    [Fact]
    public void 追記はseedの本文の後ろに公式手順を付ける()
    {
        var body = StepContentService.BuildBody(Seed(), Row([new PageStep("作成", "サインインする"), new PageStep("作成", "作成を選ぶ"), new PageStep("保存", "保存する")]),
            StepUpdateRecord.AppendMode);

        Assert.StartsWith("1. 作る\n2. 保存する", body);
        Assert.Contains("【MS Learn の最新手順（公式の最終更新 2026-09-15）】 空白のキャンバス アプリを作成する", body);
        Assert.Contains("〔作成〕\n1. サインインする\n2. 作成を選ぶ\n〔保存〕\n1. 保存する", body);
    }

    [Fact]
    public void 置き換えは公式手順だけにする()
    {
        var body = StepContentService.BuildBody(Seed(), Row([new PageStep(null, "サインインする")]), StepUpdateRecord.ReplaceMode);
        Assert.StartsWith(StepContentService.OfficialHeader, body);
        Assert.DoesNotContain("作る", body);
        Assert.EndsWith("1. サインインする", body);
    }

    [Fact]
    public void 手順が無ければ見出しを載せ_多すぎれば省略する()
    {
        var headings = StepContentService.BuildBody(Seed(), Row([], [new PageHeading(2, "概要"), new PageHeading(3, "前提条件")]), StepUpdateRecord.ReplaceMode);
        Assert.Contains("公式ページの構成", headings);
        Assert.Contains("・概要\n   ・前提条件", headings);

        var many = StepContentService.BuildBody(Seed(), Row(Enumerable.Range(1, 25).Select(i => new PageStep(null, $"手順{i}"))), StepUpdateRecord.ReplaceMode);
        Assert.Contains("20. 手順20", many);
        Assert.DoesNotContain("手順21", many);
        Assert.Contains("ほか 5 手順は公式ページを参照", many);

        var none = StepContentService.BuildBody(Seed(), Row([]), StepUpdateRecord.ReplaceMode);
        Assert.Contains("取り出せませんでした", none);
    }

    [Fact]
    public void ハッシュは手順と見出しで決まり更新日では変わらない()
    {
        DocInfo Doc(DateTime date, params string[] steps)
        {
            var info = new DocInfo { Key = "k", Url = "u", TocTitle = "t", Breadcrumb = "b", IsCurrent = true, MsDate = date };
            info.Headings.Add(new PageHeading(2, "見出し"));
            info.Steps.AddRange(steps.Select(s => new PageStep("見出し", s)));
            return info;
        }

        Assert.Equal(StepContentService.ContentHash(Doc(new DateTime(2026, 1, 1), "a", "b")),
            StepContentService.ContentHash(Doc(new DateTime(2026, 9, 1), "a", "b")));
        Assert.NotEqual(StepContentService.ContentHash(Doc(new DateTime(2026, 1, 1), "a", "b")),
            StepContentService.ContentHash(Doc(new DateTime(2026, 1, 1), "a", "c")));
    }

    [Fact]
    public void 更新を当てたマスタで手順書に反映される()
    {
        var master = SmallMaster.Load();
        var update = new StepUpdateRecord
        {
            StepKey = "APP.create", Mode = StepUpdateRecord.AppendMode, Title = "アプリを作る（最新）", Body = "1. 新しい操作",
            Check = "新しい確認", DocDate = new DateTime(2026, 9, 15), CreatedAt = new DateTime(2026, 9, 29),
        };
        StepContentService.ApplyTo(master, new Dictionary<string, StepUpdateRecord> { ["APP.create"] = update });

        var selection = new GuideSelection();
        selection.Features.Add("APP");
        var guide = new GuideBuilder(master).Build(selection, new FakeSnapshot(), DateTime.Now);
        var step = guide.AllSteps.Single(s => s.Key == "APP.create");
        Assert.Equal("アプリを作る（最新）", step.Title);
        Assert.Equal("1. 新しい操作", step.Body);
        Assert.Equal("新しい確認", step.Check);
        Assert.Equal("MS Learn の最新手順を反映（2026-09-29・公式手順を追記・公式の最終更新 2026-09-15）", step.ContentNote);
        Assert.Null(guide.AllSteps.Single(s => s.Key == "APP.from_list").ContentNote);

        Assert.Contains("公式の最新手順を反映", HtmlExporter.Export(guide));
        Assert.Contains(step.ContentNote!, MarkdownExporter.Export(guide));
        Assert.Contains("［更新］" + step.ContentNote, TextExporter.Export(guide));
    }
}

[Collection("db")]
public class StepContentServiceTests
{
    private readonly DatabaseFixture _db;
    private readonly SpecRepository _specs;
    private readonly StepUpdateRepository _updates;
    private readonly StepContentService _service;
    private readonly MasterData _master;
    private readonly int _run;

    private const string CreateBlank = "power-apps/maker/canvas-apps/create-blank-app";

    public StepContentServiceTests(DatabaseFixture db)
    {
        _db = db;
        _db.Reset();
        _master = SmallMaster.Load();
        new MasterRepository(db.Database).Replace(_master, "H");
        _specs = new SpecRepository(db.Database);
        _updates = new StepUpdateRepository(db.Database);
        _service = new StepContentService(_updates, _specs);
        _run = _specs.StartRun("t");
        _specs.UpsertTocPages("SRC_APPS", [new TocEntry(CreateBlank, "空白", "パン", 1, "https://learn.microsoft.com/ja-jp/" + CreateBlank),
            new TocEntry("power-apps/maker/canvas-apps/app-from-sharepoint", "SP", "パン", 1, "u")], _run);
        SavePage(CreateBlank, new DateTime(2026, 5, 1), "サインインする", "作成を選ぶ");
    }

    private void SavePage(string key, DateTime date, params string[] steps)
    {
        var detail = new PageDetail { Title = "空白のキャンバス アプリを作成する", MsDate = date };
        detail.Headings.Add(new PageHeading(2, "アプリを作成する"));
        detail.Steps.AddRange(steps.Select(s => new PageStep("アプリを作成する", s)));
        _specs.SaveDetail(key, "https://learn.microsoft.com/ja-jp/" + key, detail, _run);
    }

    private StepReviewRow Row(string key) => _service.Check(_master).Single(r => r.StepKey == key);

    [Fact]
    public void 初回は基準を登録し_公式が変わると更新ありになる()
    {
        var first = Row("APP.create");
        Assert.Equal(StepReviewStatus.UpToDate, first.Status);
        Assert.True(first.IsNewBaseline);
        Assert.Equal("基準を登録（初回）", first.StatusText);
        Assert.Equal(new DateTime(2026, 5, 1), first.BaselineDate);

        var second = Row("APP.create");
        Assert.False(second.IsNewBaseline);
        Assert.Equal("最新と一致", second.StatusText);

        // 更新日だけ変わっても、手順が同じなら変更扱いにしない
        SavePage(CreateBlank, new DateTime(2026, 7, 1), "サインインする", "作成を選ぶ");
        Assert.Equal(StepReviewStatus.UpToDate, Row("APP.create").Status);

        // 手順が変わったら「公式が更新された」
        SavePage(CreateBlank, new DateTime(2026, 9, 15), "サインインする", "［作成］>［空白のアプリ］を選ぶ", "名前を付ける");
        var changed = Row("APP.create");
        Assert.Equal(StepReviewStatus.Changed, changed.Status);
        Assert.True(changed.NeedsAttention);
        Assert.Equal(new DateTime(2026, 9, 15), changed.DocDate);
        Assert.Equal(new DateTime(2026, 5, 1), changed.BaselineDate);
        Assert.Equal(3, changed.OfficialSteps.Count);
        Assert.Equal(StepReviewStatus.Changed, _service.Check(_master)[0].Status);   // 要確認が先頭に並ぶ
    }

    [Fact]
    public void 初回でも前回の取込から公式の更新日が変わったページは要確認にする()
    {
        // 前回取得（5/1）→ 今回取得（9/15）で内容が変わったが、手順の基準はまだ無い
        SavePage(CreateBlank, new DateTime(2026, 9, 15), "サインインする", "新しい操作");
        var row = Row("APP.create");
        Assert.Equal(StepReviewStatus.Changed, row.Status);
        Assert.False(row.IsNewBaseline);
        Assert.Equal(new DateTime(2026, 5, 1), row.BaselineDate);
        Assert.Equal(StepReviewStatus.Changed, Row("APP.create").Status);   // 確認するまで要確認のまま

        _service.AcceptCurrent(row);
        Assert.Equal(StepReviewStatus.UpToDate, Row("APP.create").Status);
    }

    [Fact]
    public void 本文未取得と目次からの削除と外部リンク()
    {
        var rows = _service.Check(_master);
        Assert.Equal(StepReviewStatus.NotFetched, rows.Single(r => r.StepKey == "APP.from_list").Status);
        Assert.DoesNotContain(rows, r => r.StepKey == "APP.flow");          // 外部 URL は対象外
        Assert.DoesNotContain(rows, r => r.StepKey == "COMMON.test");       // 参照なしは対象外

        var run2 = _specs.StartRun("t");
        _specs.UpsertTocPages("SRC_APPS", [new TocEntry("power-apps/maker/canvas-apps/app-from-sharepoint", "SP", "パン", 1, "u")], run2);
        _specs.MarkRemovedPages(run2, ["SRC_APPS"]);
        Assert.Equal(StepReviewStatus.Removed, Row("APP.create").Status);
    }

    [Fact]
    public void 更新すると基準も最新になり_元に戻すと履歴を残してseedに戻る()
    {
        Row("APP.create");
        SavePage(CreateBlank, new DateTime(2026, 9, 15), "新しい手順");
        var changed = Row("APP.create");
        var seed = _master.Steps.Single(s => s.Key == "APP.create");

        var body = StepContentService.BuildBody(seed, changed, StepUpdateRecord.AppendMode);
        _service.Apply(changed, StepUpdateRecord.AppendMode, "アプリ作成（最新）", body, "確認", null);

        var after = Row("APP.create");
        Assert.Equal(StepReviewStatus.UpToDate, after.Status);
        Assert.Equal(new DateTime(2026, 9, 15), after.BaselineDate);
        Assert.NotNull(after.ActiveUpdate);
        Assert.Equal("アプリ作成（最新）", after.ActiveUpdate!.Title);
        Assert.Equal(CreateBlank, after.ActiveUpdate.DocKey);
        Assert.Equal(new DateTime(2026, 9, 15), after.ActiveUpdate.DocDate);
        Assert.StartsWith(DateTime.Today.ToString("yyyy-MM-dd"), after.AppliedText);

        // もう一度更新しても有効なのは 1 件
        _service.Apply(after, StepUpdateRecord.ManualMode, "手で直した", "1. 手で直した本文", null, "メモ");
        Assert.Single(_updates.GetActiveUpdates());
        Assert.Equal(2, _updates.GetHistory("APP.create").Count);
        Assert.Equal("手で直した", _updates.GetActiveUpdates()["APP.create"].Title);

        Assert.Equal(1, _service.Revert("APP.create"));
        Assert.Empty(_updates.GetActiveUpdates());
        Assert.Equal(2, _updates.GetHistory("APP.create").Count);
        Assert.All(_updates.GetHistory("APP.create"), h => Assert.False(h.IsActive));
        Assert.Throws<ArgumentException>(() => _service.Apply(after, StepUpdateRecord.ManualMode, " ", "x", null, null));
    }

    [Fact]
    public void 確認済みにすると本文は変えずに基準だけ最新にする()
    {
        Row("APP.create");
        SavePage(CreateBlank, new DateTime(2026, 9, 15), "新しい手順");
        _service.AcceptCurrent(Row("APP.create"));
        var row = Row("APP.create");
        Assert.Equal(StepReviewStatus.UpToDate, row.Status);
        Assert.Null(row.ActiveUpdate);
        Assert.Equal(new DateTime(2026, 9, 15), row.BaselineDate);
    }

    [Fact]
    public void JSONで書き出して読み込める()
    {
        var row = Row("APP.create");
        _service.Apply(row, StepUpdateRecord.ReplaceMode, "最新の作成手順", "1. 公式の手順", "確認する", null);
        var json = _service.ExportJson();
        Assert.Contains("最新の作成手順", json);      // 日本語をエスケープしない
        Assert.Contains("\"StepKey\": \"APP.create\"", json);

        _service.Revert("APP.create");
        var edited = json.Replace("\"StepKey\": \"APP.create\"", "\"StepKey\": \"APP.create\"")
            .Replace("\"Updates\": [", "\"Updates\": [ { \"StepKey\": \"NOPE.x\", \"Title\": \"t\", \"Body\": \"b\" },");
        var (imported, skipped) = _service.ImportJson(_master, edited);
        Assert.Equal(1, imported);
        Assert.Equal(["NOPE.x"], skipped);
        var active = _updates.GetActiveUpdates()["APP.create"];
        Assert.Equal(StepUpdateRecord.ImportMode, active.Mode);
        Assert.Equal("1. 公式の手順", active.Body);
        Assert.Contains("JSON から読み込み", active.Note);
    }
}

[Collection("db")]
public class StepContentAppTests(DatabaseFixture db)
{
    [Fact]
    public void 本番seedの手順を更新するとアプリのマスタと手順書に反映される()
    {
        db.Reset();
        var services = new AppServices(new AppConfig { ConnectionString = db.ConnectionString }, TestPaths.SeedDirectory);
        services.SyncMaster();
        var run = services.Specs.StartRun("t");
        var detail = new PageDetail { Title = "単一承認", MsDate = new DateTime(2026, 9, 20) };
        detail.Steps.Add(new PageStep("承認フローを作成する", "承認を開始して待機 を追加します。"));
        services.Specs.SaveDetail("power-automate/modern-approvals", "https://learn.microsoft.com/ja-jp/power-automate/modern-approvals", detail, run);
        services.Specs.FinishRun(run, "success", new SpecRunInfo(), "t");

        var row = services.StepContent.Check(services.LoadSeedMaster()).Single(r => r.StepKey == "CLOUD_FLOW.approval");
        var seed = services.LoadSeedMaster().Steps.Single(s => s.Key == "CLOUD_FLOW.approval");
        services.StepContent.Apply(row, StepUpdateRecord.AppendMode, seed.Title,
            StepContentService.BuildBody(seed, row, StepUpdateRecord.AppendMode), seed.Check, null);
        services.InvalidateMaster();

        Assert.Contains("承認を開始して待機 を追加します。", services.Master.Steps.Single(s => s.Key == "CLOUD_FLOW.approval").Body);
        Assert.DoesNotContain("承認を開始して待機 を追加します。", services.LoadSeedMaster().Steps.Single(s => s.Key == "CLOUD_FLOW.approval").Body);

        var selection = new GuideSelection();
        selection.Features.Add("CLOUD_FLOW");
        var guide = services.BuildGuide(selection);
        var step = guide.AllSteps.Single(s => s.Key == "CLOUD_FLOW.approval");
        Assert.NotNull(step.ContentNote);
        Assert.Contains("【MS Learn の最新手順", step.Body);

        // seed を入れ替えても、更新した本文は残る
        services.SyncMaster(force: true);
        services.InvalidateMaster();
        Assert.Contains("承認を開始して待機 を追加します。", services.Master.Steps.Single(s => s.Key == "CLOUD_FLOW.approval").Body);
    }
}
