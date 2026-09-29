using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Seed;

namespace PpNavi.Tests;

public class SeedParserTests
{
    [Fact]
    public void 複数行の値と継続行を読める()
    {
        var errors = new List<string>();
        var blocks = SeedParser.Parse("""
            # コメント
            @step A.b
            title: 題名
            body:
            1. 一行目
               ・字下げ行
            2. 二行目

            check: 確認
            """, "t.txt", errors);

        Assert.Empty(errors);
        var block = Assert.Single(blocks);
        Assert.Equal("step", block.Kind);
        Assert.Equal("A.b", block.Key);
        Assert.Equal("題名", block.Get("title"));
        Assert.Equal("1. 一行目\n   ・字下げ行\n2. 二行目", block.Get("body"));
        Assert.Equal("確認", block.Get("check"));
    }

    [Fact]
    public void 値の無い項目はnullとして扱う()
    {
        var errors = new List<string>();
        var block = Assert.Single(SeedParser.Parse("@feature X\ncatalog:\nname: 名前", "t.txt", errors));
        Assert.Empty(errors);
        Assert.Null(block.Get("catalog"));
        Assert.Equal("名前", block.Get("name"));
    }

    [Fact]
    public void ブロック外の文字と重複項目はエラーにする()
    {
        var errors = new List<string>();
        SeedParser.Parse("迷子の行\n@feature X\nname: a\nname: b", "t.txt", errors);
        Assert.Contains(errors, e => e.Contains("ブロックの外"));
        Assert.Contains(errors, e => e.Contains("重複"));
    }

    [Fact]
    public void 開始行の書式違いはエラーにする()
    {
        var errors = new List<string>();
        SeedParser.Parse("@Feature\nname: a", "t.txt", errors);
        Assert.Contains(errors, e => e.Contains("ブロックの開始行"));
    }

    [Fact]
    public void CRLFでも同じに読める()
    {
        var errors = new List<string>();
        var block = Assert.Single(SeedParser.Parse("@step A.b\r\ntitle: t\r\nbody:\r\n1. x\r\n2. y\r\n", "t.txt", errors));
        Assert.Equal("1. x\n2. y", block.Get("body"));
    }
}

public class SeedLoaderTests
{
    [Fact]
    public void 本番のseedに誤りが無い()
    {
        var result = SeedLoader.LoadDirectory(TestPaths.SeedDirectory);
        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        Assert.NotEmpty(result.Hash);
    }

    [Fact]
    public void 本番のseedの規模()
    {
        var master = TestPaths.RealMaster();
        Assert.True(master.Features.Count >= 16, master.Describe());
        Assert.True(master.Sources.Count >= 15, master.Describe());
        Assert.True(master.Questions.Count >= 9, master.Describe());
        Assert.True(master.Steps.Count >= 100, master.Describe());
        Assert.True(master.Scenarios.Count >= 15, master.Describe());
        Assert.True(master.ScenarioSteps.Count >= 25, master.Describe());
    }

    [Fact]
    public void 利用者が挙げた機能群がすべて選べる()
    {
        var master = TestPaths.RealMaster();
        var brands = master.Features.Where(f => f.Selectable).Select(f => f.Brand).ToHashSet();
        foreach (var brand in new[] { "Power Apps", "Dynamics 365", "Power Automate", "SharePoint" })
        {
            Assert.Contains(brand, brands);
        }
    }

    [Fact]
    public void 業務効率化例のシナリオがある()
    {
        var master = TestPaths.RealMaster();
        Assert.True(master.Scenarios.Count(s => s.Category == "業務効率化例") >= 5);
    }

    [Fact]
    public void 選べる機能群にはすべて構築の手順がある()
    {
        var master = TestPaths.RealMaster();
        foreach (var feature in master.Features.Where(f => f.Selectable))
        {
            Assert.True(master.Steps.Any(s => s.FeatureCode == feature.Code && s.Phase is StepPhase.Build or StepPhase.Configure),
                $"{feature.Code} に構築の手順がありません");
        }
    }

    [Fact]
    public void 手順の大半に公式ドキュメントの参照がある()
    {
        var master = TestPaths.RealMaster();
        var all = master.Steps.Concat(master.ScenarioSteps).ToList();
        var withDoc = all.Count(s => s.DocRef is not null);
        Assert.True(withDoc >= all.Count * 0.7, $"{withDoc}/{all.Count}");
    }

    [Fact]
    public void 同じseedならハッシュは同じ()
    {
        var a = SeedLoader.LoadDirectory(TestPaths.SeedDirectory);
        var b = SeedLoader.LoadDirectory(TestPaths.SeedDirectory);
        Assert.Equal(a.Hash, b.Hash);
    }

    [Theory]
    [InlineData("@step COMMON.x\nphase: 9\nsort: 1\ntitle: t\nbody:\n1. a", "phase は 1〜5")]
    [InlineData("@step NOPE.x\nphase: 1\nsort: 1\ntitle: t\nbody:\n1. a", "機能群「NOPE」がありません")]
    [InlineData("@step COMMON.x\nphase: 1\nsort: 1\ntitle: t\nwhen: color=red\nbody:\n1. a", "質問「color」がありません")]
    [InlineData("@step COMMON.x\nphase: 1\nsort: 1\ntitle: t\nwhen: storage=nas\nbody:\n1. a", "選択肢「storage=nas」がありません")]
    [InlineData("@step COMMON.x\nphase: 1\nsort: 1\ntitle: t\ndoc: /ja-jp/Power-Apps/\nbody:\n1. a", "ページキー")]
    [InlineData("@step COMMON.x\nphase: 1\nsort: 1\ntitle: t\ncolor: red\nbody:\n1. a", "項目「color」は使えません")]
    [InlineData("@step COMMON.x\nphase: 1\nsort: 1\nbody:\n1. a", "必須の項目「title」")]
    [InlineData("@step COMMONx\nphase: 1\nsort: 1\ntitle: t\nbody:\n1. a", "「親.子」")]
    [InlineData("@widget X\nname: a", "未知の種類")]
    public void 誤りを検出する(string extra, string expected)
    {
        var result = SeedLoader.LoadText(SmallMaster.Text + "\n" + extra);
        Assert.Contains(result.Errors, e => e.Contains(expected));
    }

    [Fact]
    public void 既定の選択肢が無い質問はエラー()
    {
        var result = SeedLoader.LoadText(SmallMaster.Text + "\n@question q2\ntext: 質問\nsort: 90\n@choice q2.a\ntext: A\nsort: 1");
        Assert.Contains(result.Errors, e => e.Contains("q2") && e.Contains("既定"));
    }

    [Fact]
    public void シナリオの初期値の誤りを検出する()
    {
        var result = SeedLoader.LoadText(SmallMaster.Text.Replace("presets: storage=list;license=premium", "presets: storage=nas"));
        Assert.Contains(result.Errors, e => e.Contains("presets「storage=nas」"));
    }

    [Fact]
    public void シナリオ手順の章がシナリオに含まれないとエラー()
    {
        var result = SeedLoader.LoadText(SmallMaster.Text + "\n@sstep EXP.bad\nfeature: MODEL\nphase: 2\nsort: 1\ntitle: t\nbody:\n1. a");
        Assert.Contains(result.Errors, e => e.Contains("EXP.bad"));
    }

    [Fact]
    public void 初期値で自動追加される機能群ならシナリオ手順を置ける()
    {
        // EXP は storage=list なので LIST が自動で入る → LIST 章の手順は許される
        var result = SeedLoader.LoadText(SmallMaster.Text);
        Assert.True(result.IsValid, string.Join("\n", result.Errors));
    }

    [Fact]
    public void 重複キーを検出する()
    {
        var result = SeedLoader.LoadText(SmallMaster.Text + "\n@step APP.create\nphase: 2\nsort: 1\ntitle: t\nbody:\n1. a");
        Assert.Contains(result.Errors, e => e.Contains("APP.create") && e.Contains("重複"));
    }

    [Fact]
    public void 質問より先に選択肢を書くとエラー()
    {
        var result = SeedLoader.LoadText("@choice zz.a\ntext: A\nsort: 1\n" + SmallMaster.Text);
        Assert.Contains(result.Errors, e => e.Contains("先に定義されていません"));
    }

    [Fact]
    public void 条件式はすべて解釈できる()
    {
        var master = TestPaths.RealMaster();
        foreach (var step in master.Steps.Concat(master.ScenarioSteps))
        {
            var condition = Condition.Parse(step.When);
            Assert.Empty(condition.Validate(master));
        }
    }

    [Fact]
    public void 取得元の目次パスは重複しない()
    {
        var master = TestPaths.RealMaster();
        Assert.Equal(master.Sources.Count, master.Sources.Select(s => s.TocPath).Distinct().Count());
    }

    [Fact]
    public void presetsの書式と往復()
    {
        var map = SeedLoader.ParsePresets("storage=sharepoint; notify=teams");
        Assert.Equal("sharepoint", map["storage"]);
        Assert.Equal("teams", map["NOTIFY"]);
        Assert.Equal("storage=sharepoint;notify=teams", SeedLoader.FormatPresets(map));
        Assert.Throws<FormatException>(() => SeedLoader.ParsePresets("storage"));
    }
}
