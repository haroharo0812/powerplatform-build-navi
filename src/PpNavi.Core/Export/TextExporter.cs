using System.Text;
using PpNavi.Core.Models;

namespace PpNavi.Core.Export;

/// <summary>手順書をプレーン テキストにする（メール本文・チケットへの貼り付け向け）。</summary>
public static class TextExporter
{
    public static string Export(GuideDocument guide)
    {
        var sb = new StringBuilder();
        var rule = new string('=', 60);
        sb.AppendLine(rule);
        sb.AppendLine(guide.Title);
        sb.AppendLine(rule);
        sb.AppendLine($"作成日時      : {guide.CreatedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"最新仕様データ: {(guide.SpecAsOf is { } asOf ? asOf.ToString("yyyy-MM-dd HH:mm") + " 取得分と照合" : "未取得")}");
        sb.AppendLine($"手順          : {guide.Chapters.Count} 章 {guide.StepCount} 手順（{TextFormat.Hours(guide.TotalMinutes)}）");
        if (guide.ScenarioName is not null)
        {
            sb.AppendLine($"シナリオ      : {guide.ScenarioName}");
        }

        if (guide.ScenarioSourceUrl is not null)
        {
            sb.AppendLine($"出典          : {guide.ScenarioSourceTitle}（{HtmlExporter.SourceNote(guide)}）");
            sb.AppendLine($"                {guide.ScenarioSourceUrl}");
        }

        sb.AppendLine();
        if (guide.Notices.Count > 0)
        {
            sb.AppendLine("■ 注意事項");
            foreach (var notice in guide.Notices)
            {
                sb.AppendLine($"  ［{notice.Level}］{notice.Message}");
            }

            sb.AppendLine();
        }

        sb.AppendLine("■ 構成");
        foreach (var feature in guide.Features)
        {
            sb.AppendLine($"  ・{feature.Name}{(feature.IsPremium ? "［Premium］" : "")} … {feature.Reason}");
        }

        sb.AppendLine();
        sb.AppendLine("■ 希望");
        foreach (var choice in guide.Choices)
        {
            sb.AppendLine($"  ・{choice.Question}: {choice.Answer}");
        }

        foreach (var chapter in guide.Chapters)
        {
            sb.AppendLine();
            sb.AppendLine(new string('-', 60));
            sb.AppendLine($"第{chapter.Number}章 {chapter.Title}");
            sb.AppendLine(new string('-', 60));
            if (chapter.LicenseNote is not null)
            {
                sb.AppendLine($"  ライセンス: {chapter.LicenseNote}");
            }

            foreach (var step in chapter.Steps)
            {
                sb.AppendLine();
                sb.AppendLine($"【{step.Number}】{step.Title}（{step.FeatureName}{(step.Minutes > 0 ? " / 目安 " + TextFormat.Minutes(step.Minutes) : "")}）");
                var number = 0;
                foreach (var item in BodyLines.Parse(step.Body))
                {
                    sb.AppendLine(item.Numbered ? $"  {++number}. {item.Text}" : $"  {item.Text}");
                    foreach (var sub in item.SubLines)
                    {
                        sb.AppendLine($"       {sub}");
                    }
                }

                if (step.Check is not null)
                {
                    sb.AppendLine($"  ［確認］{step.Check}");
                }

                if (step.ContentNote is not null)
                {
                    sb.AppendLine($"  ［更新］{step.ContentNote}");
                }

                if (step.Doc is { } doc)
                {
                    sb.AppendLine($"  ［公式］{doc.Title ?? doc.Key}{(doc.MsDate is { } d ? $"（最終更新 {d:yyyy-MM-dd}）" : "")} {doc.StatusText}");
                    sb.AppendLine($"          {doc.Url}");
                }
            }
        }

        sb.AppendLine();
        sb.AppendLine(new string('-', 60));
        sb.AppendLine("付録 最新仕様トピック（リリース計画）");
        sb.AppendLine(new string('-', 60));
        foreach (var topic in guide.ReleaseTopics)
        {
            sb.AppendLine($"  ・[{topic.Product}] {topic.Feature} … {topic.Status}{(topic.Japan is null ? "" : " / " + topic.Japan)}");
        }

        if (guide.ReleaseTopics.Count == 0)
        {
            sb.AppendLine("  （なし）");
        }

        return sb.ToString();
    }
}
