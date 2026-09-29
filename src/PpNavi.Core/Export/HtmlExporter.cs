using System.Net;
using System.Text;
using PpNavi.Core.Models;

namespace PpNavi.Core.Export;

/// <summary>
/// 手順書を 1 ファイルで完結する HTML にする。
/// アプリ内の表示（WebBrowser コントロール = IE11 相当）でも崩れないよう、CSS 変数・grid・details は使わない。
/// 外部リンクはすべて新しいタブで開く（target="_blank" rel="noopener"）。
/// </summary>
public static class HtmlExporter
{
    private const string Css = """
        body{margin:0;background:#f4f5f7;color:#1f2328;font-family:"Yu Gothic UI","Meiryo UI","Segoe UI",sans-serif;font-size:14px;line-height:1.7}
        .page{max-width:980px;margin:0 auto;padding:0 20px 40px}
        header{background:#23234a;color:#fff;padding:22px 20px 18px}
        header .inner{max-width:980px;margin:0 auto}
        header h1{margin:0 0 6px;font-size:24px;line-height:1.35}
        header .sub{color:#c9c9e8;font-size:13px}
        .meta{width:100%;border-collapse:collapse;margin:16px 0;background:#fff;border:1px solid #d8dbe0}
        .meta th{width:170px;text-align:left;background:#eef0f4;font-weight:normal;color:#57606a;padding:6px 10px;border-bottom:1px solid #e3e5e8}
        .meta td{padding:6px 10px;border-bottom:1px solid #e3e5e8}
        h2{font-size:19px;margin:30px 0 10px;padding:6px 0 6px 12px;border-left:6px solid #5b5fc7;background:#fff}
        h3{font-size:16px;margin:0}
        .box{background:#fff;border:1px solid #d8dbe0;border-radius:6px;padding:12px 16px;margin:10px 0}
        .notice{margin:6px 0;padding:8px 12px;border-radius:4px;background:#fff8e6;border:1px solid #f0d58a}
        .notice.lv-仕様変更{background:#fdecec;border-color:#f1b0b0}
        .notice.lv-更新{background:#eaf4ff;border-color:#a9cdf5}
        .notice b{margin-right:6px}
        table.list{width:100%;border-collapse:collapse;background:#fff;margin:8px 0;font-size:13px}
        table.list th{background:#eef0f4;text-align:left;padding:6px 8px;border:1px solid #d8dbe0;font-weight:bold}
        table.list td{padding:6px 8px;border:1px solid #d8dbe0;vertical-align:top}
        .lead{color:#444;margin:4px 0 10px}
        .license{background:#f3f1ff;border:1px solid #cfcaf5;border-radius:4px;padding:6px 10px;margin:6px 0 12px;font-size:13px}
        .premium{display:inline-block;background:#7a3fb2;color:#fff;border-radius:3px;padding:0 6px;font-size:11px;margin-left:6px;vertical-align:middle}
        .step{background:#fff;border:1px solid #d8dbe0;border-radius:6px;margin:12px 0;padding:0 0 10px}
        .step .head{padding:10px 14px;border-bottom:1px solid #eceef1;background:#fafbfc;border-radius:6px 6px 0 0}
        .num{display:inline-block;min-width:44px;text-align:center;background:#5b5fc7;color:#fff;border-radius:4px;padding:1px 6px;margin-right:8px;font-weight:bold}
        .tags{margin-top:4px;font-size:12px;color:#57606a}
        .tag{display:inline-block;border:1px solid #d0d4da;border-radius:10px;padding:0 8px;margin-right:4px;background:#fff}
        .tag.sc{border-color:#e3a33a;color:#8a5a00;background:#fff6e5}
        .tag.upd{border-color:#2e9e57;color:#1d6b3a;background:#eefaf1}
        .updnote{margin:6px 0 0;font-size:12px;color:#1d6b3a}
        .step .content{padding:4px 16px 0}
        .step ol{margin:8px 0 8px 1.4em;padding:0}
        .step ol li{margin:3px 0}
        .step ul.sub{margin:2px 0 4px 1.2em;padding:0;color:#333}
        .check{margin:8px 16px 0;padding:6px 10px;background:#eefaf1;border-left:4px solid #2e9e57;font-size:13px}
        .doc{margin:8px 16px 0;padding:6px 10px;background:#f6f8fa;border:1px solid #e1e4e8;border-radius:4px;font-size:13px}
        .doc .st{font-size:12px;margin-left:6px;color:#57606a}
        .doc .st.bad{color:#b42318;font-weight:bold}
        .doc .st.ok{color:#2e7d32}
        .excerpt{margin:6px 0 0;color:#444;font-size:12px}
        .excerpt ol{margin:2px 0 0 1.6em}
        .toc a{color:#23234a}
        a{color:#0a58ca}
        footer{margin-top:30px;color:#6e7781;font-size:12px}
        @media print{header{background:#fff;color:#000}.step{page-break-inside:avoid}}
        """;

    public static string Export(GuideDocument guide)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"ja\"><head><meta charset=\"utf-8\">");
        sb.AppendLine("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.AppendLine($"<title>{E(guide.Title)}</title>");
        sb.AppendLine($"<style>{Css}</style></head><body>");

        sb.AppendLine("<header><div class=\"inner\">");
        sb.AppendLine($"<h1>{E(guide.Title)}</h1>");
        sb.AppendLine($"<div class=\"sub\">Power Platform 構築手順ナビ ／ {guide.Chapters.Count} 章 {guide.StepCount} 手順 ／ 作業時間の目安 {E(TextFormat.Hours(guide.TotalMinutes))}</div>");
        sb.AppendLine("</div></header><div class=\"page\">");

        sb.AppendLine("<table class=\"meta\">");
        Row(sb, "作成日時", guide.CreatedAt.ToString("yyyy-MM-dd HH:mm"));
        Row(sb, "選び方", guide.Mode == GuideSelection.ScenarioMode ? $"シナリオから選択（{guide.ScenarioName}）" : "機能群から選択");
        Row(sb, "最新仕様データ", guide.SpecAsOf is { } asOf
            ? $"{asOf:yyyy-MM-dd HH:mm} 取得分（取込 #{guide.SpecRunId}）と照合"
            : "未取得（公式ドキュメントとの照合をしていません）");
        Row(sb, "参照した公式ページ", $"{guide.References().Count} ページ（うち目次で見つからない {guide.DocProblemCount} 件）");
        sb.AppendLine("</table>");

        if (guide.ScenarioSummary is not null)
        {
            sb.AppendLine("<h2>シナリオの概要</h2><div class=\"box\">");
            sb.AppendLine($"<p>{E(guide.ScenarioSummary)}</p>");
            if (guide.ScenarioEffect is not null)
            {
                sb.AppendLine($"<p><b>期待できる効果：</b>{E(guide.ScenarioEffect)}</p>");
            }

            if (guide.ScenarioSourceUrl is not null)
            {
                sb.AppendLine($"<p><b>出典：</b>{A(guide.ScenarioSourceUrl, guide.ScenarioSourceTitle ?? guide.ScenarioSourceUrl)}"
                              + $"（{E(SourceNote(guide))}）<br><span style=\"color:#57606a;font-size:12px\">{E(guide.ScenarioSourceUrl)}</span></p>");
            }

            sb.AppendLine("</div>");
        }

        if (guide.Notices.Count > 0)
        {
            sb.AppendLine("<h2>注意事項</h2>");
            foreach (var notice in guide.Notices)
            {
                sb.AppendLine($"<div class=\"notice lv-{E(notice.Level)}\"><b>［{E(notice.Level)}］</b>{E(notice.Message)}</div>");
            }
        }

        sb.AppendLine("<h2>構成と前提</h2>");
        sb.AppendLine("<table class=\"list\"><tr><th style=\"width:30%\">機能群</th><th style=\"width:25%\">含めた理由</th><th>ライセンス</th></tr>");
        foreach (var feature in guide.Features)
        {
            sb.AppendLine($"<tr><td>{E(feature.Name)}{(feature.IsPremium ? "<span class=\"premium\">Premium</span>" : "")}</td><td>{E(feature.Reason)}</td><td>{E(feature.LicenseNote ?? "")}</td></tr>");
        }

        sb.AppendLine("</table>");
        sb.AppendLine("<table class=\"list\"><tr><th style=\"width:30%\">希望</th><th>選んだ内容</th></tr>");
        foreach (var choice in guide.Choices)
        {
            sb.AppendLine($"<tr><td>{E(choice.Question)}</td><td>{E(choice.Answer)}{(choice.FromScenario ? "<span class=\"tag sc\" style=\"margin-left:6px\">シナリオの初期値</span>" : "")}</td></tr>");
        }

        sb.AppendLine("</table>");

        sb.AppendLine("<h2>目次</h2><div class=\"box toc\"><ol style=\"margin:0 0 0 1.4em;padding:0\">");
        foreach (var chapter in guide.Chapters)
        {
            sb.AppendLine($"<li><a href=\"#ch{chapter.Number}\">第{chapter.Number}章 {E(chapter.Title)}</a>（{chapter.Steps.Count} 手順・{E(TextFormat.Hours(chapter.TotalMinutes))}）</li>");
        }

        sb.AppendLine("<li style=\"list-style:none\"><a href=\"#appendix\">付録 最新仕様トピック・学習リソース・参照した公式ドキュメント</a></li>");
        sb.AppendLine("</ol></div>");

        foreach (var chapter in guide.Chapters)
        {
            sb.AppendLine($"<h2 id=\"ch{chapter.Number}\">第{chapter.Number}章 {E(chapter.Title)}{(chapter.IsPremium ? "<span class=\"premium\">Premium</span>" : "")}</h2>");
            if (chapter.Lead is not null)
            {
                sb.AppendLine($"<p class=\"lead\">{E(chapter.Lead)}</p>");
            }

            if (chapter.LicenseNote is not null)
            {
                sb.AppendLine($"<div class=\"license\"><b>ライセンス：</b>{E(chapter.LicenseNote)}</div>");
            }

            foreach (var step in chapter.Steps)
            {
                WriteStep(sb, step);
            }
        }

        WriteAppendix(sb, guide);

        sb.AppendLine("<footer>画面の名称や配置は製品の更新で変わることがあります。各手順の公式ドキュメント（最終更新日付き）を併せて確認してください。<br>");
        sb.AppendLine("公式手順の抜粋は Microsoft Learn の該当ページから取得した要約です。正確な内容はリンク先を参照してください。</footer>");
        sb.AppendLine("</div></body></html>");
        return sb.ToString();
    }

    private static void WriteStep(StringBuilder sb, GuideStep step)
    {
        sb.AppendLine($"<div class=\"step\" id=\"s{E(step.Number)}\"><div class=\"head\"><h3><span class=\"num\">{E(step.Number)}</span>{E(step.Title)}</h3>");
        sb.Append("<div class=\"tags\">");
        sb.Append($"<span class=\"tag\">{E(step.FeatureName)}</span><span class=\"tag\">{E(StepPhaseText.ToJapanese(step.Phase))}</span>");
        if (step.Minutes > 0)
        {
            sb.Append($"<span class=\"tag\">目安 {E(TextFormat.Minutes(step.Minutes))}</span>");
        }

        if (step.IsScenarioStep)
        {
            sb.Append("<span class=\"tag sc\">シナリオ固有</span>");
        }

        if (step.ContentNote is not null)
        {
            sb.Append($"<span class=\"tag upd\" title=\"{E(step.ContentNote)}\">公式の最新手順を反映</span>");
        }

        sb.AppendLine("</div></div><div class=\"content\">");
        if (step.ContentNote is not null)
        {
            sb.AppendLine($"<p class=\"updnote\">{E(step.ContentNote)}</p>");
        }

        var items = BodyLines.Parse(step.Body);
        var inList = false;
        foreach (var item in items)
        {
            if (item.Numbered && !inList)
            {
                sb.AppendLine("<ol>");
                inList = true;
            }
            else if (!item.Numbered && inList)
            {
                sb.AppendLine("</ol>");
                inList = false;
            }

            sb.Append(item.Numbered ? "<li>" : "<p>");
            sb.Append(E(item.Text));
            if (item.SubLines.Count > 0)
            {
                sb.Append("<ul class=\"sub\">");
                foreach (var sub in item.SubLines)
                {
                    sb.Append($"<li>{E(sub.TrimStart('・'))}</li>");
                }

                sb.Append("</ul>");
            }

            sb.AppendLine(item.Numbered ? "</li>" : "</p>");
        }

        if (inList)
        {
            sb.AppendLine("</ol>");
        }

        sb.AppendLine("</div>");

        if (step.Check is not null)
        {
            sb.AppendLine($"<div class=\"check\"><b>確認：</b>{E(step.Check)}</div>");
        }

        if (step.Doc is { } doc)
        {
            var css = doc.Status switch
            {
                DocStatus.Found => "st ok",
                DocStatus.Removed or DocStatus.Missing => "st bad",
                _ => "st",
            };
            sb.Append($"<div class=\"doc\"><b>公式ドキュメント：</b>{A(doc.Url, doc.Title ?? doc.Key)}");
            if (doc.MsDate is { } date)
            {
                sb.Append($"（最終更新 {date:yyyy-MM-dd}{(doc.IsUpdatedSincePrevious ? $"・前回 {doc.PrevMsDate:yyyy-MM-dd} から更新" : "")}）");
            }

            sb.Append($"<span class=\"{css}\">{E(doc.StatusText)}</span>");
            if (doc.Excerpt.Count > 0)
            {
                sb.Append($"<div class=\"excerpt\">公式手順の抜粋{(doc.ExcerptHeading is null ? "" : "（" + E(doc.ExcerptHeading) + "）")}：<ol>");
                foreach (var line in doc.Excerpt)
                {
                    sb.Append($"<li>{E(line)}</li>");
                }

                sb.Append("</ol></div>");
            }

            sb.AppendLine("</div>");
        }

        sb.AppendLine("</div>");
    }

    private static void WriteAppendix(StringBuilder sb, GuideDocument guide)
    {
        sb.AppendLine("<h2 id=\"appendix\">付録A 最新仕様トピック（リリース計画）</h2>");
        if (guide.ReleaseTopics.Count == 0)
        {
            sb.AppendLine($"<p>{(guide.SpecAsOf is null ? "最新仕様データが未取得のため載せていません。" : "該当する期間のリリース計画はありません。")}</p>");
        }
        else
        {
            sb.AppendLine("<p class=\"lead\">選んだ機能群に関係する製品の、直近 6 か月以内に提供された機能と今後の予定です（リリース プランナーより）。</p>");
            sb.AppendLine("<table class=\"list\"><tr><th style=\"width:18%\">製品</th><th>機能</th><th style=\"width:19%\">状態</th><th style=\"width:12%\">日本での提供</th></tr>");
            foreach (var topic in guide.ReleaseTopics)
            {
                sb.AppendLine($"<tr><td>{E(topic.Product)}</td><td><b>{E(topic.Feature)}</b>{(string.IsNullOrEmpty(topic.Summary) ? "" : "<br><span style=\"color:#57606a;font-size:12px\">" + E(topic.Summary) + "</span>")}</td><td>{E(topic.Status)}</td><td>{E(topic.Japan ?? "―")}</td></tr>");
            }

            sb.AppendLine("</table>");
        }

        if (guide.ReleaseNotCovered.Count > 0)
        {
            sb.AppendLine($"<p>リリース計画の対象外：{E(string.Join("、", guide.ReleaseNotCovered))}（下の新機能情報を参照）</p>");
        }

        if (guide.WhatsNew.Count > 0)
        {
            sb.AppendLine("<div class=\"box\"><b>新機能情報</b><ul>");
            foreach (var doc in guide.WhatsNew)
            {
                sb.AppendLine($"<li>{A(doc.Url, doc.Title ?? doc.Key)}{(doc.MsDate is { } d ? $"（最終更新 {d:yyyy-MM-dd}）" : "")}</li>");
            }

            sb.AppendLine("</ul></div>");
        }

        sb.AppendLine("<h2>付録B 学習リソース（Microsoft Learn）</h2>");
        if (guide.Learning.Count == 0)
        {
            sb.AppendLine("<p>最新仕様データが未取得、または該当するモジュールがありません。</p>");
        }
        else
        {
            sb.AppendLine("<table class=\"list\"><tr><th>モジュール</th><th style=\"width:12%\">所要時間</th><th style=\"width:22%\">レベル</th></tr>");
            foreach (var learning in guide.Learning)
            {
                sb.AppendLine($"<tr><td>{A(learning.Url, learning.Title)}</td><td>{learning.Minutes} 分</td><td>{E(learning.Levels ?? "")}</td></tr>");
            }

            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>付録C 参照した公式ドキュメント</h2>");
        sb.AppendLine("<table class=\"list\"><tr><th style=\"width:32%\">ページ</th><th>目次上の場所</th><th style=\"width:11%\">最終更新</th><th style=\"width:16%\">照合結果</th></tr>");
        foreach (var doc in guide.References())
        {
            sb.AppendLine($"<tr><td>{A(doc.Url, doc.Title ?? doc.Key)}</td><td>{E(doc.Breadcrumb ?? "")}</td><td>{doc.MsDate:yyyy-MM-dd}</td><td>{E(doc.StatusText)}</td></tr>");
        }

        sb.AppendLine("</table>");
    }

    /// <summary>出典の補足（取得元・出典の更新日・公開情報から追加したシナリオであること）。</summary>
    internal static string SourceNote(GuideDocument guide)
    {
        var parts = new List<string>();
        if (guide.ScenarioSourceName is not null)
        {
            parts.Add(guide.ScenarioSourceName);
        }

        if (guide.ScenarioSourceDate is { } date)
        {
            parts.Add($"出典の最終更新 {date:yyyy-MM-dd}");
        }

        parts.Add(guide.ScenarioIsCustom ? "公開情報の候補から追加したシナリオ" : "シナリオ");
        return string.Join("・", parts);
    }

    private static void Row(StringBuilder sb, string label, string value) =>
        sb.AppendLine($"<tr><th>{E(label)}</th><td>{E(value)}</td></tr>");

    private static string A(string url, string text) =>
        $"<a href=\"{E(url)}\" target=\"_blank\" rel=\"noopener\">{E(text)}</a>";

    private static string E(string? text) => WebUtility.HtmlEncode(text ?? "");
}
