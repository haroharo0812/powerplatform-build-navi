using PpNavi.Core.Generation;
using PpNavi.Core.Models;

namespace PpNavi.Tests;

public class GuideBuilderTests
{
    private static readonly DateTime Now = new(2026, 9, 23, 10, 0, 0);

    private static GuideSelection Features(params string[] codes)
    {
        var selection = new GuideSelection();
        selection.Features.AddRange(codes);
        return selection;
    }

    private static GuideDocument Build(GuideSelection selection, ISpecSnapshot? snapshot = null) =>
        new GuideBuilder(SmallMaster.Load()).Build(selection, snapshot ?? new FakeSnapshot(), Now);

    [Fact]
    public void 機能群を選ぶと既定の希望で手順書ができる()
    {
        var guide = Build(Features("APP"));

        Assert.Equal(GuideSelection.FeatureMode, guide.Mode);
        Assert.Equal(["COMMON", "LIST", "APP"], guide.Features.Select(f => f.Code));
        Assert.Equal("選択", guide.Features.Single(f => f.Code == "APP").Reason);
        Assert.Contains("保存先", guide.Features.Single(f => f.Code == "LIST").Reason);
        Assert.Equal("すべての構成に共通", guide.Features.Single(f => f.Code == "COMMON").Reason);
        Assert.Equal("Power Apps キャンバス アプリ 構築手順書", guide.Title);
    }

    [Fact]
    public void 章は事前準備_機能群ごと_テスト_運用の順()
    {
        var guide = Build(Features("APP", "FLOW"));

        Assert.Equal(["事前準備", "SharePoint リスト の構築", "Power Apps キャンバス アプリ の構築", "テストと展開", "運用と保守"],
            guide.Chapters.Select(c => c.Title));
        Assert.Equal([1, 2, 3, 4, 5], guide.Chapters.Select(c => c.Number));
        Assert.Equal(["1-1"], guide.Chapters[0].Steps.Select(s => s.Number));
        Assert.Equal(["3-1", "3-2", "3-3"], guide.Chapters[2].Steps.Select(s => s.Number));
    }

    [Fact]
    public void 条件に合う手順だけが入る()
    {
        var guide = Build(Features("APP"));
        var keys = guide.AllSteps.Select(s => s.Key).ToList();

        Assert.Contains("APP.from_list", keys);
        Assert.DoesNotContain("APP.from_data", keys);   // storage=data ではない
        Assert.DoesNotContain("APP.flow", keys);        // FLOW を選んでいない
    }

    [Fact]
    public void 機能群を条件にした手順が入る()
    {
        var guide = Build(Features("APP", "FLOW"));
        Assert.Contains(guide.AllSteps, s => s.Key == "APP.flow");
        Assert.DoesNotContain(guide.AllSteps, s => s.Key == "FLOW.create"); // license=m365 では除外
    }

    [Fact]
    public void 希望で機能群が入れ替わる()
    {
        var selection = Features("APP");
        selection.Choices["storage"] = "data";
        var guide = Build(selection);

        Assert.Equal(["COMMON", "DATA", "APP"], guide.Features.Select(f => f.Code));
        Assert.Contains(guide.AllSteps, s => s.Key == "APP.from_data");
        Assert.DoesNotContain(guide.AllSteps, s => s.Key == "LIST.create");
    }

    [Fact]
    public void 前提の機能群を自動で加える()
    {
        var guide = Build(Features("MODEL"));
        var data = guide.Features.Single(f => f.Code == "DATA");
        Assert.Contains("モデル駆動型アプリ", data.Reason);
        Assert.Contains("前提", data.Reason);
    }

    [Fact]
    public void 選べない機能群や未知のコードは無視し_何も無ければ例外()
    {
        Assert.Throws<InvalidOperationException>(() => Build(Features("COMMON", "NOPE")));
        Assert.Throws<InvalidOperationException>(() => Build(new GuideSelection()));
    }

    [Fact]
    public void マスタに無い希望は既定値にする()
    {
        var selection = Features("APP");
        selection.Choices["storage"] = "nas";
        selection.Choices["color"] = "red";
        var guide = Build(selection);
        Assert.Equal("リスト", guide.Choices.Single(c => c.Question == "保存先").Answer);
    }

    [Fact]
    public void シナリオは機能群と初期値を持ち込み_画面の選択で上書きできる()
    {
        var selection = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "EXP" };
        var guide = Build(selection);

        Assert.Equal("経費精算 構築手順書", guide.Title);
        Assert.Equal("経費精算の概要", guide.ScenarioSummary);
        Assert.Contains(guide.AllSteps, s => s.Key == "FLOW.create");            // license=premium（シナリオ初期値）
        var scenarioStep = Assert.Single(guide.AllSteps, s => s.Key == "EXP.columns");
        Assert.True(scenarioStep.IsScenarioStep);
        Assert.Equal("LIST", scenarioStep.FeatureCode);
        Assert.True(guide.Choices.Single(c => c.Question == "ライセンス").FromScenario);

        selection.Choices["license"] = "m365";
        var changed = Build(selection);
        Assert.DoesNotContain(changed.AllSteps, s => s.Key == "FLOW.create");
        Assert.False(changed.Choices.Single(c => c.Question == "ライセンス").FromScenario);
    }

    [Fact]
    public void シナリオ手順は同じ章の中で並び順どおりに入る()
    {
        var guide = Build(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "EXP" });
        var listChapter = guide.Chapters.Single(c => c.FeatureCode == "LIST");
        Assert.Equal(["LIST.create", "EXP.columns"], listChapter.Steps.Select(s => s.Key));
    }

    [Fact]
    public void 未知のシナリオは例外()
    {
        Assert.Throws<InvalidOperationException>(() => Build(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "ZZZ" }));
        Assert.Throws<InvalidOperationException>(() => Build(new GuideSelection { Mode = GuideSelection.ScenarioMode }));
    }

    [Fact]
    public void 公式ドキュメントと照合する()
    {
        var snapshot = new FakeSnapshot()
            .AddDoc("power-apps/maker/canvas-apps/create-blank-app", true, new DateTime(2026, 8, 1), new DateTime(2026, 5, 1), "サインインします", "作成を選びます")
            .AddDoc("power-apps/maker/canvas-apps/app-from-sharepoint", false, new DateTime(2025, 1, 1))
            .AddDoc("power-platform/admin/create-environment", true, new DateTime(2026, 6, 1), new DateTime(2026, 6, 1));
        var guide = Build(Features("APP", "FLOW"), snapshot);

        var create = guide.AllSteps.Single(s => s.Key == "APP.create").Doc!;
        Assert.Equal(DocStatus.Found, create.Status);
        Assert.Equal("ページ:power-apps/maker/canvas-apps/create-blank-app", create.Title);
        Assert.Equal(["サインインします", "作成を選びます"], create.Excerpt);
        Assert.Equal("見出し", create.ExcerptHeading);
        Assert.True(create.IsUpdatedSincePrevious);

        Assert.Equal(DocStatus.Removed, guide.AllSteps.Single(s => s.Key == "APP.from_list").Doc!.Status);
        Assert.Equal(DocStatus.Missing, guide.AllSteps.Single(s => s.Key == "APP.publish").Doc!.Status);
        Assert.Equal(DocStatus.External, guide.AllSteps.Single(s => s.Key == "APP.flow").Doc!.Status);
        Assert.Null(guide.AllSteps.Single(s => s.Key == "COMMON.test").Doc);
        Assert.False(guide.AllSteps.Single(s => s.Key == "COMMON.prep").Doc!.IsUpdatedSincePrevious);

        // LIST.create（sharepoint/control-lists）も目次に無いので 3 件
        Assert.Equal(DocStatus.Missing, guide.AllSteps.Single(s => s.Key == "LIST.create").Doc!.Status);
        Assert.Equal(3, guide.DocProblemCount);
        Assert.Contains(guide.Notices, n => n.Level == "仕様変更" && n.Message.Contains("3 件"));
        Assert.Contains(guide.Notices, n => n.Level == "更新" && n.Message.Contains("1 件"));
    }

    [Fact]
    public void 最新仕様が未取得なら照合せずに知らせる()
    {
        var guide = Build(Features("APP"), EmptySpecSnapshot.Instance);
        Assert.All(guide.AllSteps.Where(s => s.Doc is not null && s.Doc.Status != DocStatus.External),
            s => Assert.Equal(DocStatus.NotChecked, s.Doc!.Status));
        Assert.Contains(guide.Notices, n => n.Message.Contains("最新仕様データがまだ取得されていません"));
        Assert.Null(guide.SpecAsOf);
        Assert.Equal(0, guide.DocProblemCount);
    }

    [Fact]
    public void 古い最新仕様は取り直しを勧める()
    {
        var snapshot = new FakeSnapshot { LatestRun = new SpecRunInfo { RunId = 1, StartedAt = Now.AddDays(-45), FinishedAt = Now.AddDays(-45), Status = "success" } };
        var guide = Build(Features("APP"), snapshot);
        Assert.Contains(guide.Notices, n => n.Message.Contains("45 日"));
    }

    [Fact]
    public void M365前提でPremium要素を選ぶと注意を出す()
    {
        var selection = Features("MODEL");
        var guide = Build(selection);
        var notice = Assert.Single(guide.Notices, n => n.Message.Contains("Premium"));
        Assert.Contains("モデル駆動型アプリ", notice.Message);
        Assert.Contains("Dataverse", notice.Message);

        selection.Choices["license"] = "premium";
        Assert.DoesNotContain(Build(selection).Notices, n => n.Message.Contains("Microsoft 365 付属"));
    }

    [Fact]
    public void Premiumの選択肢も注意の対象()
    {
        var selection = Features("APP");
        selection.Choices["storage"] = "data";
        var notice = Assert.Single(Build(selection).Notices, n => n.Message.Contains("Premium"));
        Assert.Contains("保存先「Dataverse」", notice.Message);
    }

    [Fact]
    public void 注意ルールを評価する()
    {
        Assert.Contains(Build(Features("APP")).Notices, n => n.Message == "リストの件数に注意");
        Assert.DoesNotContain(Build(Features("FLOW")).Notices, n => n.Message == "リストの件数に注意");
    }

    [Fact]
    public void リリース計画は関係する製品の直近と今後だけ()
    {
        var snapshot = new FakeSnapshot();
        snapshot.Releases.Add(new ReleaseFeature { Id = "1", ProductName = "Power Apps", FeatureName = "新しい機能", GaDate = Now.AddMonths(1), JapanAvailability = "2026-11", BusinessValue = "説明\n2行目" });
        snapshot.Releases.Add(new ReleaseFeature { Id = "2", ProductName = "Power Apps", FeatureName = "最近の機能", GaDate = Now.AddMonths(-2) });
        snapshot.Releases.Add(new ReleaseFeature { Id = "3", ProductName = "Power Apps", FeatureName = "古い機能", GaDate = Now.AddYears(-2) });
        snapshot.Releases.Add(new ReleaseFeature { Id = "4", ProductName = "Power Apps", FeatureName = "プレビュー中", PreviewDate = Now.AddYears(-1) });
        snapshot.Releases.Add(new ReleaseFeature { Id = "5", ProductName = "Dynamics 365 Sales", FeatureName = "無関係", GaDate = Now });

        var guide = Build(Features("APP"), snapshot);

        Assert.Equal(["新しい機能", "最近の機能", "プレビュー中"], guide.ReleaseTopics.Select(t => t.Feature));
        Assert.Equal("一般提供予定（2026-10）", guide.ReleaseTopics[0].Status);
        Assert.Equal("日本 2026-11", guide.ReleaseTopics[0].Japan);
        Assert.Equal("説明 2行目", guide.ReleaseTopics[0].Summary);
        Assert.Contains("SharePoint リスト", guide.ReleaseNotCovered);
        var whatsNew = Assert.Single(guide.WhatsNew);
        Assert.Equal("power-apps/whats-new", whatsNew.Key);
    }

    [Fact]
    public void 学習リソースは製品ごとに人気順()
    {
        var snapshot = new FakeSnapshot();
        for (var i = 1; i <= 5; i++)
        {
            snapshot.Modules.Add(new LearnModule { Uid = $"m{i}", Product = "power-apps", Title = $"モジュール{i}", Url = $"https://learn/m{i}", Popularity = i, DurationMinutes = 10 * i });
        }

        var guide = Build(Features("APP"), snapshot);
        Assert.Equal(["モジュール5", "モジュール4", "モジュール3"], guide.Learning.Select(l => l.Title));
    }

    [Fact]
    public void 所要時間と表題()
    {
        var selection = Features("APP");
        selection.Title = "  総務の備品アプリ  ";
        var guide = Build(selection);
        Assert.Equal("総務の備品アプリ", guide.Title);
        Assert.Equal(guide.AllSteps.Sum(s => s.Minutes), guide.TotalMinutes);
        Assert.Equal(guide.Chapters.Sum(c => c.Steps.Count), guide.StepCount);
    }

    [Fact]
    public void 参照ドキュメント一覧は重複を除く()
    {
        var guide = Build(Features("APP"));
        var refs = guide.References();
        Assert.Equal(refs.Count, refs.Select(r => r.Key).Distinct().Count());
        Assert.Contains(refs, r => r.Key == "power-apps/maker/canvas-apps/create-blank-app");
    }

    [Fact]
    public void 表示名に製品名を補う()
    {
        var master = SmallMaster.Load();
        Assert.Equal("Power Apps キャンバス アプリ", GuideBuilder.DisplayName(master.FindFeature("APP")!));
        Assert.Equal("SharePoint リスト", GuideBuilder.DisplayName(master.FindFeature("LIST")!));
        Assert.Equal("Dataverse", GuideBuilder.DisplayName(master.FindFeature("DATA")!));
    }
}

/// <summary>本番の seed で、すべての組み合わせが破綻なく組み立てられることを確かめる。</summary>
public class RealMasterGuideTests
{
    private static readonly DateTime Now = new(2026, 9, 23);

    public static IEnumerable<object[]> ScenarioCodes() => TestPaths.RealMaster().Scenarios.Select(s => new object[] { s.Code });

    public static IEnumerable<object[]> SelectableFeatures() =>
        TestPaths.RealMaster().Features.Where(f => f.Selectable).Select(f => new object[] { f.Code });

    [Theory]
    [MemberData(nameof(ScenarioCodes))]
    public void すべてのシナリオで手順書ができる(string code)
    {
        var master = TestPaths.RealMaster();
        var guide = new GuideBuilder(master).Build(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = code }, new FakeSnapshot(), Now);

        Assert.True(guide.StepCount >= 10, $"{code}: {guide.StepCount}");
        Assert.Equal(guide.StepCount, guide.AllSteps.Select(s => s.Number).Distinct().Count());
        Assert.Equal(guide.StepCount, guide.AllSteps.Select(s => s.Key).Distinct().Count());
        Assert.Equal("事前準備", guide.Chapters[0].Title);
        Assert.Contains(guide.Chapters, c => c.Title == "テストと展開");
        // シナリオ固有の手順が 1 つ以上入る
        Assert.Contains(guide.AllSteps, s => s.IsScenarioStep);
        // シナリオで使う機能群は、すべて章になっている
        var scenario = master.FindScenario(code)!;
        foreach (var feature in scenario.Features)
        {
            Assert.Contains(guide.Chapters, c => c.FeatureCode == feature);
        }
    }

    [Theory]
    [MemberData(nameof(SelectableFeatures))]
    public void どの機能群を単独で選んでも手順書ができる(string code)
    {
        var selection = new GuideSelection();
        selection.Features.Add(code);
        var guide = new GuideBuilder(TestPaths.RealMaster()).Build(selection, new FakeSnapshot(), Now);
        Assert.Contains(guide.Chapters, c => c.FeatureCode == code);
        Assert.True(guide.TotalMinutes > 0);
    }

    [Fact]
    public void 全部選んでも手順は重複しない()
    {
        var master = TestPaths.RealMaster();
        var selection = new GuideSelection();
        selection.Features.AddRange(master.Features.Where(f => f.Selectable).Select(f => f.Code));
        foreach (var question in master.Questions)
        {
            selection.Choices[question.Code] = question.Choices.Last().Code;
        }

        var guide = new GuideBuilder(master).Build(selection, new FakeSnapshot(), Now);
        Assert.Equal(guide.StepCount, guide.AllSteps.Select(s => s.Key).Distinct().Count());
        Assert.True(guide.StepCount > 80, guide.StepCount.ToString());
        Assert.EndsWith("ほか 構築手順書", guide.Title);
    }

    [Fact]
    public void 社外利用を選ぶとPowerPagesが加わる()
    {
        var selection = new GuideSelection();
        selection.Features.Add("CANVAS_APP");
        selection.Choices["users"] = "external";
        var guide = new GuideBuilder(TestPaths.RealMaster()).Build(selection, new FakeSnapshot(), Now);
        Assert.Contains(guide.Features, f => f.Code == "POWER_PAGES");
        Assert.Contains(guide.Features, f => f.Code == "DATAVERSE" && f.Reason.Contains("前提"));
        Assert.Contains(guide.Notices, n => n.Message.Contains("キャンバス アプリは組織のアカウント"));
    }

    [Fact]
    public void 開発テスト本番を選ぶとALMが加わる()
    {
        var selection = new GuideSelection();
        selection.Features.Add("CLOUD_FLOW");
        selection.Choices["env"] = "alm";
        var guide = new GuideBuilder(TestPaths.RealMaster()).Build(selection, new FakeSnapshot(), Now);
        Assert.Contains(guide.Features, f => f.Code == "ALM");
        Assert.Contains(guide.AllSteps, s => s.Key == "COMMON.env_alm");
        Assert.Contains(guide.AllSteps, s => s.Key == "ALM.pipeline");
        Assert.DoesNotContain(guide.AllSteps, s => s.Key == "COMMON.env_default");
    }

    [Fact]
    public void 通知方法で手順が変わる()
    {
        var master = TestPaths.RealMaster();
        GuideDocument Make(string notify)
        {
            var selection = new GuideSelection();
            selection.Features.Add("CLOUD_FLOW");
            selection.Choices["notify"] = notify;
            return new GuideBuilder(master).Build(selection, new FakeSnapshot(), Now);
        }

        Assert.Contains(Make("teams").AllSteps, s => s.Key == "CLOUD_FLOW.notify_teams");
        Assert.DoesNotContain(Make("teams").AllSteps, s => s.Key == "CLOUD_FLOW.notify_mail");
        var both = Make("both").AllSteps.Select(s => s.Key).ToList();
        Assert.Contains("CLOUD_FLOW.notify_teams", both);
        Assert.Contains("CLOUD_FLOW.notify_mail", both);
        Assert.DoesNotContain(Make("none").AllSteps, s => s.Key.StartsWith("CLOUD_FLOW.notify"));
    }
}
