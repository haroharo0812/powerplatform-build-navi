using System.Text;
using PpNavi.Core.Models;

namespace PpNavi.Core.Export;

/// <summary>手順書を Markdown にする（Wiki・Teams・Git への貼り付け向け）。</summary>
public static class MarkdownExporter
{
    public static string Export(GuideDocument guide)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {guide.Title}");
        sb.AppendLine();
        sb.AppendLine($"- 作成日時: {guide.CreatedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- 選び方: {(guide.Mode == GuideSelection.ScenarioMode ? "シナリオから選択（" + guide.ScenarioName + "）" : "機能群から選択")}");
        sb.AppendLine($"- 最新仕様データ: {(guide.SpecAsOf is { } asOf ? asOf.ToString("yyyy-MM-dd HH:mm") + " 取得分と照合" : "未取得（照合していません）")}");
        sb.AppendLine($"- 手順: {guide.Chapters.Count} 章 {guide.StepCount} 手順 / 作業時間の目安 合計 {TextFormat.Hours(guide.TotalMinutes)}");
        sb.AppendLine();

        if (guide.ScenarioSummary is not null)
        {
            sb.AppendLine("## シナリオの概要");
            sb.AppendLine();
            sb.AppendLine(guide.ScenarioSummary);
            if (guide.ScenarioEffect is not null)
            {
                sb.AppendLine();
                sb.AppendLine($"**期待できる効果:** {guide.ScenarioEffect}");
            }

            if (guide.ScenarioSourceUrl is not null)
            {
                sb.AppendLine();
                sb.AppendLine($"**出典:** [{Link(guide.ScenarioSourceTitle ?? guide.ScenarioSourceUrl)}]({guide.ScenarioSourceUrl})（{HtmlExporter.SourceNote(guide)}）");
            }

            sb.AppendLine();
        }

        if (guide.Notices.Count > 0)
        {
            sb.AppendLine("## 注意事項");
            sb.AppendLine();
            foreach (var notice in guide.Notices)
            {
                sb.AppendLine($"- **［{notice.Level}］** {notice.Message}");
            }

            sb.AppendLine();
        }

        sb.AppendLine("## 構成と前提");
        sb.AppendLine();
        sb.AppendLine("| 機能群 | 含めた理由 | ライセンス |");
        sb.AppendLine("|---|---|---|");
        foreach (var feature in guide.Features)
        {
            sb.AppendLine($"| {Cell(feature.Name)}{(feature.IsPremium ? "［Premium］" : "")} | {Cell(feature.Reason)} | {Cell(feature.LicenseNote ?? "")} |");
        }

        sb.AppendLine();
        sb.AppendLine("| 希望 | 選んだ内容 |");
        sb.AppendLine("|---|---|");
        foreach (var choice in guide.Choices)
        {
            sb.AppendLine($"| {Cell(choice.Question)} | {Cell(choice.Answer)}{(choice.FromScenario ? "（シナリオの初期値）" : "")} |");
        }

        sb.AppendLine();
        sb.AppendLine("## 目次");
        sb.AppendLine();
        foreach (var chapter in guide.Chapters)
        {
            sb.AppendLine($"- 第{chapter.Number}章 {chapter.Title}（{chapter.Steps.Count} 手順・{TextFormat.Hours(chapter.TotalMinutes)}）");
        }

        sb.AppendLine("- 付録 最新仕様トピック・学習リソース・参照した公式ドキュメント");
        sb.AppendLine();

        foreach (var chapter in guide.Chapters)
        {
            sb.AppendLine($"## 第{chapter.Number}章 {chapter.Title}");
            sb.AppendLine();
            if (chapter.Lead is not null)
            {
                sb.AppendLine(chapter.Lead);
                sb.AppendLine();
            }

            if (chapter.LicenseNote is not null)
            {
                sb.AppendLine($"> **ライセンス{(chapter.IsPremium ? "［Premium］" : "")}:** {chapter.LicenseNote}");
                sb.AppendLine();
            }

            foreach (var step in chapter.Steps)
            {
                sb.AppendLine($"### {step.Number} {step.Title}");
                sb.AppendLine();
                var tags = new List<string> { step.FeatureName, StepPhaseText.ToJapanese(step.Phase) };
                if (step.Minutes > 0)
                {
                    tags.Add($"目安 {TextFormat.Minutes(step.Minutes)}");
                }

                if (step.IsScenarioStep)
                {
                    tags.Add("シナリオ固有");
                }

                if (step.ContentNote is not null)
                {
                    tags.Add(step.ContentNote);
                }

                sb.AppendLine($"*{string.Join(" / ", tags)}*");
                sb.AppendLine();

                foreach (var item in BodyLines.Parse(step.Body))
                {
                    sb.AppendLine(item.Numbered ? $"1. {item.Text}" : item.Text);
                    foreach (var sub in item.SubLines)
                    {
                        sb.AppendLine($"   - {sub.TrimStart('・')}");
                    }
                }

                sb.AppendLine();
                if (step.Check is not null)
                {
                    sb.AppendLine($"**確認:** {step.Check}");
                    sb.AppendLine();
                }

                if (step.Doc is { } doc)
                {
                    sb.AppendLine($"**公式ドキュメント:** [{Link(doc.Title ?? doc.Key)}]({doc.Url})" +
                                  (doc.MsDate is { } d ? $"（最終更新 {d:yyyy-MM-dd}）" : "") + $" — {doc.StatusText}");
                    if (doc.Excerpt.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine($"<sub>公式手順の抜粋{(doc.ExcerptHeading is null ? "" : "（" + doc.ExcerptHeading + "）")}:</sub>");
                        sb.AppendLine();
                        foreach (var line in doc.Excerpt)
                        {
                            sb.AppendLine($"> 1. {line}");
                        }
                    }

                    sb.AppendLine();
                }
            }
        }

        sb.AppendLine("## 付録A 最新仕様トピック（リリース計画）");
        sb.AppendLine();
        if (guide.ReleaseTopics.Count == 0)
        {
            sb.AppendLine(guide.SpecAsOf is null ? "最新仕様データが未取得のため載せていません。" : "該当する期間のリリース計画はありません。");
        }
        else
        {
            sb.AppendLine("| 製品 | 機能 | 状態 | 日本での提供 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var topic in guide.ReleaseTopics)
            {
                sb.AppendLine($"| {Cell(topic.Product)} | {Cell(topic.Feature)} | {Cell(topic.Status)} | {Cell(topic.Japan ?? "―")} |");
            }
        }

        sb.AppendLine();
        if (guide.ReleaseNotCovered.Count > 0)
        {
            sb.AppendLine($"リリース計画の対象外: {string.Join("、", guide.ReleaseNotCovered)}（下の「新機能情報」を参照）");
            sb.AppendLine();
        }

        if (guide.WhatsNew.Count > 0)
        {
            sb.AppendLine("### 新機能情報");
            sb.AppendLine();
            foreach (var doc in guide.WhatsNew)
            {
                sb.AppendLine($"- [{Link(doc.Title ?? doc.Key)}]({doc.Url})" + (doc.MsDate is { } d ? $"（最終更新 {d:yyyy-MM-dd}）" : ""));
            }

            sb.AppendLine();
        }

        sb.AppendLine("## 付録B 学習リソース（Microsoft Learn）");
        sb.AppendLine();
        if (guide.Learning.Count == 0)
        {
            sb.AppendLine("最新仕様データが未取得、または該当するモジュールがありません。");
        }
        else
        {
            foreach (var learning in guide.Learning)
            {
                sb.AppendLine($"- [{Link(learning.Title)}]({learning.Url})（{learning.Minutes} 分{(learning.Levels is null ? "" : "・" + learning.Levels)}）");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## 付録C 参照した公式ドキュメント");
        sb.AppendLine();
        sb.AppendLine("| ページ | 目次上の場所 | 最終更新 | 照合結果 |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var doc in guide.References())
        {
            sb.AppendLine($"| [{Link(doc.Title ?? doc.Key)}]({doc.Url}) | {Cell(doc.Breadcrumb ?? "")} | {doc.MsDate:yyyy-MM-dd} | {Cell(doc.StatusText)} |");
        }

        sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendLine("画面の名称や配置は製品の更新で変わることがあります。各手順の公式ドキュメント（最終更新日付き）を併せて確認してください。");
        return sb.ToString();
    }

    private static string Cell(string text) => text.Replace("|", "｜").Replace("\n", " ");

    private static string Link(string text) => text.Replace("[", "［").Replace("]", "］");
}

internal static class TextFormat
{
    public static string Minutes(int minutes) =>
        minutes < 60 ? $"{minutes} 分" : minutes % 60 == 0 ? $"{minutes / 60} 時間" : $"{minutes / 60} 時間 {minutes % 60} 分";

    public static string Hours(int minutes) => $"約 {Math.Round(minutes / 60.0, 1):0.#} 時間";
}
