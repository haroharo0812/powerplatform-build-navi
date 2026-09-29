using System.Text.RegularExpressions;
using PpNavi.Core.Export;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;

namespace PpNavi.Tests;

public class ExporterTests
{
    private static GuideDocument Sample()
    {
        var snapshot = new FakeSnapshot()
            .AddDoc("power-apps/maker/canvas-apps/create-blank-app", true, new DateTime(2026, 8, 1), new DateTime(2026, 5, 1), "<危険> & 手順");
        snapshot.Releases.Add(new ReleaseFeature { Id = "1", ProductName = "Power Apps", FeatureName = "新機能 | パイプ", GaDate = new DateTime(2026, 10, 1), JapanAvailability = "2026-10" });
        snapshot.Modules.Add(new LearnModule { Uid = "u", Product = "power-apps", Title = "学習 [入門]", Url = "https://learn.microsoft.com/ja-jp/training/modules/x/", Popularity = 1, DurationMinutes = 30, Levels = "beginner" });
        var selection = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = "EXP" };
        return new GuideBuilder(SmallMaster.Load()).Build(selection, snapshot, new DateTime(2026, 9, 23, 10, 0, 0));
    }

    [Fact]
    public void HTMLは自己完結し外部リンクは新しいタブで開く()
    {
        var html = HtmlExporter.Export(Sample());

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
        Assert.Contains("IE=edge", html);
        Assert.DoesNotContain("var(--", html);             // IE 相当の WebBrowser でも崩れない
        Assert.DoesNotContain("<details", html);
        Assert.DoesNotContain("<script", html);
        foreach (Match anchor in Regex.Matches(html, "<a [^>]*href=\"http[^>]*>"))
        {
            Assert.Contains("target=\"_blank\"", anchor.Value);
            Assert.Contains("rel=\"noopener\"", anchor.Value);
        }
    }

    [Fact]
    public void HTMLは本文をエスケープする()
    {
        var html = HtmlExporter.Export(Sample());
        Assert.Contains("&lt;危険&gt; &amp; 手順", html);
        Assert.DoesNotContain("<危険>", html);
    }

    [Fact]
    public void HTMLに章_手順_照合結果_付録が入る()
    {
        var guide = Sample();
        var html = HtmlExporter.Export(guide);

        foreach (var chapter in guide.Chapters)
        {
            Assert.Contains($"id=\"ch{chapter.Number}\"", html);
        }

        foreach (var step in guide.AllSteps)
        {
            Assert.Contains($"<span class=\"num\">{step.Number}</span>", html);
        }

        Assert.Contains("最新の目次で確認済み", html);
        Assert.Contains("前回 2026-05-01 から更新", html);
        Assert.Contains("公式手順の抜粋", html);
        Assert.Contains("付録A 最新仕様トピック", html);
        Assert.Contains("新機能 | パイプ", html);
        Assert.Contains("シナリオ固有", html);
        Assert.Contains("<ul class=\"sub\"><li>補足の行</li></ul>", html);
        Assert.Contains("経費精算の概要", html);
    }

    [Fact]
    public void Markdownは表の区切りを壊さない()
    {
        var md = MarkdownExporter.Export(Sample());
        Assert.StartsWith("# 経費精算 構築手順書", md);
        Assert.Contains("| Power Apps | 新機能 ｜ パイプ |", md);
        Assert.Contains("[学習 ［入門］](https://learn.microsoft.com/ja-jp/training/modules/x/)", md);
        Assert.Contains("### 1-1 ", md);
        Assert.Contains("   - 補足の行", md);
        Assert.Contains("**確認:** 準備できた", md);
    }

    [Fact]
    public void テキストは番号を振り直す()
    {
        var text = TextExporter.Export(Sample());
        Assert.Contains("【1-1】共通準備", text);
        Assert.Contains("  1. 作る", text);
        Assert.Contains("  2. 保存する", text);
        Assert.Contains("       ・補足の行", text);
        Assert.Contains("［確認］準備できた", text);
    }

    [Fact]
    public void 最新仕様が未取得でも出力できる()
    {
        var selection = new GuideSelection();
        selection.Features.Add("APP");
        var guide = new GuideBuilder(SmallMaster.Load()).Build(selection, EmptySpecSnapshot.Instance, DateTime.Now);
        Assert.Contains("未取得", HtmlExporter.Export(guide));
        Assert.Contains("未取得", MarkdownExporter.Export(guide));
        Assert.Contains("（なし）", TextExporter.Export(guide));
    }

    [Fact]
    public void JSONで往復しても同じ内容になる()
    {
        var guide = Sample();
        var restored = GuideRepository.FromJson(GuideRepository.ToJson(guide));
        Assert.Equal(HtmlExporter.Export(guide), HtmlExporter.Export(restored));
        Assert.Contains("経費精算", GuideRepository.ToJson(guide));  // 日本語をエスケープしない
    }

    [Fact]
    public void 本文の行を構造に分ける()
    {
        var items = BodyLines.Parse("前置き\n1. 一つ目\n   ・補足\n2) 二つ目\n\n後書き");
        Assert.Equal(4, items.Count);
        Assert.False(items[0].Numbered);
        Assert.True(items[1].Numbered);
        Assert.Equal("一つ目", items[1].Text);
        Assert.Equal(["・補足"], items[1].SubLines);
        Assert.Equal("二つ目", items[2].Text);
        Assert.Equal("後書き", items[3].Text);
    }
}
