using PpNavi.Core.Spec;

namespace PpNavi.Tests;

public class LearnUrlsTests
{
    [Theory]
    [InlineData("flow-types", "power-automate", "power-automate/flow-types")]
    [InlineData("./", "power-automate", "power-automate")]
    [InlineData("../whats-new", "power-apps/maker", "power-apps/whats-new")]
    [InlineData("canvas-apps/Share-App", "power-apps/maker", "power-apps/maker/canvas-apps/share-app")]
    [InlineData("sharepointonline/", "connectors", "connectors/sharepointonline")]
    [InlineData("/power-automate/business-process-flows-overview?context=/dynamics365/context/sales-context", "dynamics365/sales", "power-automate/business-process-flows-overview")]
    [InlineData("/dynamics365/contact-center/administer/copilot-enable-summary##enable?toc=/x/toc.json", "dynamics365/customer-service/administer", "dynamics365/contact-center/administer/copilot-enable-summary")]
    [InlineData("/ja-jp/power-pages/introduction", "power-pages", "power-pages/introduction")]
    [InlineData("https://learn.microsoft.com/en-us/power-bi/fundamentals/whats-new", "power-bi/fundamentals", "power-bi/fundamentals/whats-new")]
    [InlineData("configure#anchor", "ai-builder", "ai-builder/configure")]
    [InlineData("index.yml", "power-platform/alm", "power-platform/alm")]
    [InlineData("overview.md", "power-platform/alm", "power-platform/alm/overview")]
    public void 目次のhrefをページキーにする(string href, string tocPath, string expected)
    {
        Assert.Equal(expected, LearnUrls.NormalizeKey(href, tocPath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://github.com/microsoft/powerapps-samples")]
    [InlineData("https://www.microsoft.com/ja-jp/power-platform")]
    [InlineData("#only-anchor")]
    public void Learn以外や空はnull(string? href)
    {
        Assert.Null(LearnUrls.NormalizeKey(href, "power-automate"));
    }

    [Fact]
    public void URLを組み立てる()
    {
        Assert.Equal("https://learn.microsoft.com/ja-jp/power-automate/toc.json", LearnUrls.TocUrl("/power-automate/"));
        Assert.Equal("https://learn.microsoft.com/ja-jp/power-automate/add-condition", LearnUrls.PageUrl("power-automate/add-condition"));
        Assert.Equal("https://releaseplans.microsoft.com/ja-JP/allreleaseplans/?page=3", LearnUrls.ReleasePlanUrl(3));
        Assert.Contains("product=power-apps", LearnUrls.CatalogUrl("power-apps"));
        Assert.Contains("locale=ja-jp", LearnUrls.CatalogUrl("power-apps"));
        Assert.Equal("https://example.com/a", LearnUrls.ResolveDocUrl("https://example.com/a"));
        Assert.True(LearnUrls.IsExternal("https://example.com"));
        Assert.False(LearnUrls.IsExternal("power-apps/maker"));
    }
}

public class TocParserTests
{
    [Fact]
    public void 実物の目次を平らにする()
    {
        var entries = TocParser.Parse(TestPaths.ReadData("toc-power-bi-fundamentals.json"), "power-bi/fundamentals");

        Assert.True(entries.Count >= 20, entries.Count.ToString());
        var overview = Assert.Single(entries, e => e.Key == "power-bi/fundamentals/power-bi-overview");
        Assert.Contains("Power BI", overview.Title);
        Assert.Contains(" > ", overview.Breadcrumb);
        Assert.Equal("https://learn.microsoft.com/ja-jp/power-bi/fundamentals/power-bi-overview", overview.Url);
        Assert.Equal(entries.Count, entries.Select(e => e.Key).Distinct().Count());
        Assert.All(entries, e => Assert.DoesNotContain("?", e.Key));
    }

    [Fact]
    public void 見出しだけの項目はパンくずに入り重複は1件にする()
    {
        const string json = """
            {"items":[
              {"toc_title":"概要","children":[
                 {"toc_title":"とは","href":"what-is"},
                 {"toc_title":"再掲","href":"what-is"}]},
              {"toc_title":"外部","href":"https://github.com/x"},
              {"toc_title":"","href":"no-title"},
              {"toc_title":"深い","children":[{"toc_title":"さらに","children":[{"toc_title":"末端","href":"leaf"}]}]}
            ]}
            """;
        var entries = TocParser.Parse(json, "p");
        Assert.Equal(2, entries.Count);
        Assert.Equal("概要 > とは", entries[0].Breadcrumb);
        Assert.Equal(1, entries[0].Depth);
        Assert.Equal("深い > さらに > 末端", entries[1].Breadcrumb);
        Assert.Equal(2, entries[1].Depth);
    }

    [Fact]
    public void itemsが無ければ例外()
    {
        Assert.Throws<FormatException>(() => TocParser.Parse("{\"x\":1}", "p"));
    }
}

public class PageParserTests
{
    [Fact]
    public void 実物のページから更新日と手順を取り出す()
    {
        var detail = PageParser.Parse(TestPaths.ReadData("page-get-started-with-cloud-flows.html"));

        Assert.NotNull(detail.MsDate);
        Assert.NotNull(detail.UpdatedAt);
        Assert.Contains("クラウド フロー", detail.Title);
        Assert.False(string.IsNullOrEmpty(detail.Description));
        Assert.Contains("github.com", detail.GitUrl);
        Assert.Contains(detail.Headings, h => h.Text.Contains("クラウド フローを作成する"));
        Assert.DoesNotContain(detail.Headings, h => h.Text.Contains("フィードバック"));
        Assert.True(detail.Steps.Count >= 5, detail.Steps.Count.ToString());
        Assert.Contains(detail.Steps, s => s.Text.Contains("Power Automate") && s.Text.Contains("サインイン"));
        Assert.All(detail.Steps, s => Assert.True(s.Text.Length <= PageParser.MaxStepLength));
        Assert.All(detail.Steps, s => Assert.DoesNotContain("<", s.Text));
    }

    [Fact]
    public void 一番外側の番号付きリストの先頭段落だけを拾う()
    {
        const string html = """
            <html><head>
            <meta name="ms.date" content="2026-07-01T00:00:00Z">
            <meta name="description" content="説明 &amp; 概要">
            </head><body><main id="main">
            <h1>ページ題名</h1>
            <h2 id="ms--in-this-article">この記事の内容</h2>
            <h2 id="step1">作成する</h2>
            <ol>
              <li><p><strong>新規</strong> を選択します。</p><p>補足の段落</p></li>
              <li>段落の無い項目
                <ol><li>入れ子の手順</li></ol>
              </li>
              <li><p></p><p>2 つ目の段落が本文</p></li>
              <li><pre><code>コードだけ</code></pre></li>
            </ol>
            <ul><li>箇条書きは拾わない</li></ul>
            <h3 id="sub">テスト</h3>
            <ol><li>テストを実行します。</li></ol>
            <h2 id="ms--feedback">フィードバック</h2>
            <ol><li>フィードバック欄は拾わない</li></ol>
            </main></body></html>
            """;
        var detail = PageParser.Parse(html);

        Assert.Equal("ページ題名", detail.Title);
        Assert.Equal("説明 & 概要", detail.Description);
        Assert.Equal(new DateTime(2026, 7, 1), detail.MsDate!.Value.Date);
        Assert.Equal(["作成する", "テスト"], detail.Headings.Select(h => h.Text));
        Assert.Equal(["新規 を選択します。", "段落の無い項目", "2 つ目の段落が本文", "テストを実行します。"], detail.Steps.Select(s => s.Text));
        Assert.Equal("作成する", detail.Steps[0].Heading);
        Assert.Equal("テスト", detail.Steps[3].Heading);
    }

    [Fact]
    public void mainが無くても読める()
    {
        var detail = PageParser.Parse("<html><head><title>題名 | Microsoft Learn</title></head><body><ol><li>手順</li></ol></body></html>");
        Assert.Equal("題名", detail.Title);
        Assert.Single(detail.Steps);
        Assert.Null(detail.MsDate);
    }

    [Fact]
    public void 長い手順は切り詰める()
    {
        var detail = PageParser.Parse("<main><ol><li>" + new string('あ', 500) + "</li></ol></main>");
        Assert.Equal(PageParser.MaxStepLength, detail.Steps[0].Text.Length);
        Assert.EndsWith("…", detail.Steps[0].Text);
    }
}

public class ReleasePlanParserTests
{
    [Fact]
    public void 実物のリリース計画を読む()
    {
        var page = ReleasePlanParser.Parse(TestPaths.ReadData("releaseplans-page1.json"));

        Assert.True(page.MoreRecords);
        Assert.True(page.TotalRecords > 1000);
        Assert.Equal(3, page.Features.Count);
        var first = page.Features[0];
        Assert.False(string.IsNullOrEmpty(first.Id));
        Assert.StartsWith("Dynamics 365", first.ProductName);
        Assert.NotNull(first.GaDate ?? first.PreviewDate);
        Assert.DoesNotContain("<p>", first.BusinessValue);
        Assert.Matches(@"^\d{4}-\d{2}$", first.JapanAvailability!);
        Assert.Matches(@"^\d{4}-\d{2}$", first.JapaneseAvailability!);
    }

    [Fact]
    public void 地域の提供時期を取り出す()
    {
        Assert.Equal("2026-04", ReleasePlanParser.FindArea("[\"Asia Pacific (5 2026)\",\"Japan (4 2026)\"]", "Japan"));
        Assert.Equal("2025-10", ReleasePlanParser.FindArea("['Japan (10 2025)']", "japan"));
        Assert.Null(ReleasePlanParser.FindArea("[\"Europe (3 2026)\"]", "Japan"));
        Assert.Null(ReleasePlanParser.FindArea(null, "Japan"));
    }

    [Theory]
    [InlineData("04/01/2025", 2025, 4, 1)]
    [InlineData("4/1/2025", 2025, 4, 1)]
    [InlineData("2025-04-01", 2025, 4, 1)]
    public void 日付を読む(string text, int y, int m, int d)
    {
        Assert.Equal(new DateTime(y, m, d), ReleasePlanParser.ParseDate(text));
    }

    [Fact]
    public void 読めない日付と欠けた行は無視する()
    {
        Assert.Null(ReleasePlanParser.ParseDate("そのうち"));
        var page = ReleasePlanParser.Parse("""
            {"morerecords":false,"totalrecords":"2","results":[
              {"Release Plan ID":"a","Product name":"Power Apps","Feature name":"機能A","GA date":"","Public preview date":"01/15/2026"},
              {"Product name":"Power Apps","Feature name":"ID なし"}]}
            """);
        Assert.False(page.MoreRecords);
        var feature = Assert.Single(page.Features);
        Assert.Null(feature.GaDate);
        Assert.Equal(new DateTime(2026, 1, 15), feature.PreviewDate);
        Assert.Equal("プレビュー中（2026-01～）", feature.StatusText(new DateTime(2026, 9, 1)));
    }

    [Fact]
    public void 状態の文言()
    {
        var ga = new Core.Models.ReleaseFeature { Id = "1", ProductName = "p", FeatureName = "f", GaDate = new DateTime(2026, 10, 1) };
        Assert.Equal("一般提供予定（2026-10）", ga.StatusText(new DateTime(2026, 9, 23)));
        Assert.Equal("一般提供済み（2026-10）", ga.StatusText(new DateTime(2026, 10, 1)));
        var none = new Core.Models.ReleaseFeature { Id = "2", ProductName = "p", FeatureName = "f" };
        Assert.Equal("予定", none.StatusText(DateTime.Today));
    }
}

public class CatalogParserTests
{
    [Fact]
    public void 実物のカタログを読む()
    {
        var modules = CatalogParser.Parse(TestPaths.ReadData("catalog-power-automate.json"), "power-automate");
        Assert.Equal(3, modules.Count);
        Assert.All(modules, m =>
        {
            Assert.Equal("power-automate", m.Product);
            Assert.StartsWith("https://learn.microsoft.com/ja-jp/training/modules/", m.Url);
            Assert.DoesNotContain("WT.mc_id", m.Url);
            Assert.True(m.DurationMinutes > 0);
            Assert.True(m.Popularity > 0);
        });
    }

    [Fact]
    public void 計測用クエリを外す()
    {
        Assert.Equal("https://x/y/", CatalogParser.StripTracking("https://x/y/?WT.mc_id=api_CatalogApi"));
        Assert.Equal("https://x/y/?a=1", CatalogParser.StripTracking("https://x/y/?a=1"));
    }
}

public class HtmlTextTests
{
    [Fact]
    public void タグを外して空白を詰める()
    {
        Assert.Equal("A & B", HtmlText.ToPlain("<p>A <b>&amp;</b>\n B</p>"));
        Assert.Equal("", HtmlText.ToPlain(null));
        Assert.Equal("", HtmlText.ToPlain("<script>alert(1)</script>"));
    }

    [Fact]
    public void 日本語の間の余分な空白を詰める()
    {
        Assert.Equal("左側のナビゲーションで、ホームを選ぶ", HtmlText.ToPlain("左側のナビゲーションで、<strong>ホーム</strong>を選ぶ"));
    }

    [Fact]
    public void 段落と箇条を改行で残す()
    {
        var text = HtmlText.ToParagraphs("<p>一つ目</p> <ul> <li>項目A</li> <li>項目B</li> </ul><p>二つ目</p>");
        Assert.Equal("一つ目\n・項目A\n・項目B\n二つ目", text);
    }

    [Fact]
    public void 切り詰め()
    {
        Assert.Equal("abc", HtmlText.Truncate("abc", 3));
        Assert.Equal("ab…", HtmlText.Truncate("abcd", 3));
        Assert.Equal("abcd", HtmlText.Truncate("abcd", 0));
    }
}
