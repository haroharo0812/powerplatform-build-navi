using System.Text;
using PpNavi.Core.Data;
using PpNavi.Core.Export;
using PpNavi.Core.Models;
using PpNavi.Core.Services;

namespace PpNavi.Tests;

/// <summary>
/// 本番 DB（PpBuildNaviDb）に取り込んだ最新仕様で、配布用のサンプル手順書を samples フォルダーへ書き出す。
/// 環境変数 PPNAVI_SAMPLES=1 のときだけ動く（通常のテストでは本番 DB に触らない）。
/// </summary>
public class SampleOutputTests
{
    [Fact]
    public void サンプル手順書を書き出す()
    {
        if (Environment.GetEnvironmentVariable("PPNAVI_SAMPLES") != "1")
        {
            return;
        }

        var services = new AppServices(AppConfig.Load(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "PpNavi.App")),
            TestPaths.SeedDirectory);
        services.SyncMaster();
        Assert.NotNull(services.Specs.GetLatestCompletedRun());

        var output = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples"));
        Directory.CreateDirectory(output);

        var features = new GuideSelection { Title = "Power Apps・Power Automate・SharePoint リスト 構築手順書（機能群から選択の例）" };
        features.Features.AddRange(["CANVAS_APP", "CLOUD_FLOW"]);
        features.Choices["notify"] = "teams";
        Write(services.BuildGuide(features), output, "01_機能群から_キャンバスアプリとクラウドフロー");

        var expense = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "EXPENSE" };
        Write(services.BuildGuide(expense), output, "02_シナリオ_経費精算の申請承認");

        var invoice = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "INVOICE_OCR" };
        Write(services.BuildGuide(invoice), output, "03_シナリオ_請求書の読み取り");

        var inquiry = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "INQUIRY" };
        Write(services.BuildGuide(inquiry), output, "04_シナリオ_Dynamics365問い合わせ管理");

        // ⑥ で公開情報の候補から追加したシナリオがあれば、その例も書き出す（出典つき）
        var custom = services.Master.Scenarios.FirstOrDefault(s => s.IsCustom);
        if (custom is not null)
        {
            Write(services.BuildGuide(new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = custom.Code }),
                output, "05_公開事例から追加したシナリオ_" + custom.Code);
        }
    }

    private static void Write(GuideDocument guide, string directory, string name)
    {
        var bom = new UTF8Encoding(true);
        File.WriteAllText(Path.Combine(directory, name + ".html"), HtmlExporter.Export(guide), bom);
        File.WriteAllText(Path.Combine(directory, name + ".md"), MarkdownExporter.Export(guide), bom);
        File.WriteAllText(Path.Combine(directory, name + ".txt"), TextExporter.Export(guide), bom);
    }
}
