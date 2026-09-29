using System.Net;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Seed;
using PpNavi.Core.Spec;

namespace PpNavi.Tests;

internal static class TestPaths
{
    public static string SeedDirectory => Path.Combine(AppContext.BaseDirectory, "seed");
    public static string DataDirectory => Path.Combine(AppContext.BaseDirectory, "TestData");
    public static string SchemaScript => Path.Combine(AppContext.BaseDirectory, "db", "01_schema.sql");

    public static string ReadData(string name) => File.ReadAllText(Path.Combine(DataDirectory, name));

    /// <summary>本番の seed（毎回読み直す。テスト間で共有して書き換えないため）。</summary>
    public static MasterData RealMaster()
    {
        var result = SeedLoader.LoadDirectory(SeedDirectory);
        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        return result.Master;
    }
}

/// <summary>小さな検証用マスタ。条件分岐・前提・自動追加の動きを確かめるための最小構成。</summary>
internal static class SmallMaster
{
    public const string Text = """
        @feature COMMON
        brand: 共通
        name: 共通基盤
        sort: 10
        selectable: no
        summary: 共通
        release: Governance

        @feature DATA
        brand: Dataverse
        name: Dataverse
        sort: 20
        premium: yes
        summary: データ
        release: Microsoft Dataverse
        catalog: dataverse

        @feature LIST
        brand: SharePoint
        name: SharePoint リスト
        sort: 25
        summary: リスト

        @feature APP
        brand: Power Apps
        name: キャンバス アプリ
        sort: 30
        summary: アプリ
        release: Power Apps
        catalog: power-apps
        whatsnew: power-apps/whats-new

        @feature MODEL
        brand: Power Apps
        name: モデル駆動型アプリ
        sort: 35
        premium: yes
        requires: DATA
        summary: モデル

        @feature FLOW
        brand: Power Automate
        name: クラウド フロー
        sort: 40
        summary: フロー
        release: Power Automate

        @source SRC_APPS
        name: Power Apps
        feature: APP
        toc: power-apps/maker
        sort: 10

        @question storage
        text: 保存先
        sort: 10

        @choice storage.list
        text: リスト
        default: yes
        adds: LIST
        sort: 10

        @choice storage.data
        text: Dataverse
        adds: DATA
        premium: yes
        sort: 20

        @question license
        text: ライセンス
        sort: 20

        @choice license.m365
        text: M365
        default: yes
        sort: 10

        @choice license.premium
        text: Premium
        sort: 20

        @rule list_note
        level: 注意
        when: storage=list;feature=APP
        message: リストの件数に注意

        @step COMMON.prep
        phase: 1
        sort: 10
        title: 共通準備
        doc: power-platform/admin/create-environment
        minutes: 30
        body:
        1. 準備する
        check: 準備できた

        @step COMMON.test
        phase: 4
        sort: 10
        title: 受け入れテスト
        minutes: 60
        body:
        1. テストする

        @step COMMON.rollout
        phase: 4
        sort: 50
        title: 展開
        body:
        1. 展開する

        @step APP.create
        phase: 2
        sort: 10
        title: アプリ作成
        doc: power-apps/maker/canvas-apps/create-blank-app
        minutes: 20
        body:
        1. 作る
        2. 保存する
           ・補足の行

        @step APP.from_list
        phase: 2
        sort: 20
        title: リストから作る
        when: storage=list
        doc: power-apps/maker/canvas-apps/app-from-sharepoint
        body:
        1. リストを選ぶ

        @step APP.from_data
        phase: 2
        sort: 21
        title: Dataverse から作る
        when: storage=data
        doc: power-apps/maker/old-page
        body:
        1. テーブルを選ぶ

        @step APP.flow
        phase: 3
        sort: 10
        title: フロー呼び出し
        when: feature=FLOW
        doc: https://example.com/external
        body:
        1. 呼ぶ

        @step APP.publish
        phase: 4
        sort: 20
        title: 発行
        doc: power-apps/maker/canvas-apps/save-publish-app
        body:
        1. 発行する

        @step LIST.create
        phase: 2
        sort: 10
        title: リスト作成
        doc: sharepoint/control-lists
        body:
        1. リストを作る

        @step DATA.table
        phase: 2
        sort: 10
        title: テーブル作成
        body:
        1. テーブルを作る

        @step MODEL.create
        phase: 2
        sort: 10
        title: モデル駆動型アプリ作成
        body:
        1. 作る

        @step FLOW.create
        phase: 2
        sort: 10
        title: フロー作成
        when: license!=m365
        body:
        1. 作る

        @step FLOW.monitor
        phase: 5
        sort: 10
        title: 監視
        body:
        1. 監視する

        @scenario EXP
        category: 業務効率化例
        name: 経費精算
        sort: 10
        features: APP,FLOW
        presets: storage=list;license=premium
        summary: 経費精算の概要
        effect: 効果

        @sstep EXP.columns
        feature: LIST
        phase: 2
        sort: 15
        title: 経費リストの列
        body:
        1. 列を作る
        """;

    public static MasterData Load()
    {
        var result = SeedLoader.LoadText(Text, "small.txt");
        Assert.True(result.IsValid, string.Join(Environment.NewLine, result.Errors));
        return result.Master;
    }
}

/// <summary>手順書生成用の偽の最新仕様。</summary>
internal sealed class FakeSnapshot : ISpecSnapshot
{
    public SpecRunInfo? LatestRun { get; set; } = new() { RunId = 7, StartedAt = new DateTime(2026, 9, 20, 9, 0, 0), FinishedAt = new DateTime(2026, 9, 20, 9, 5, 0), Status = "success" };
    public Dictionary<string, DocInfo> Docs { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ReleaseFeature> Releases { get; } = [];
    public List<LearnModule> Modules { get; } = [];

    public IReadOnlyDictionary<string, DocInfo> GetDocs(IEnumerable<string> keys)
    {
        var set = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Docs.Where(d => set.Contains(d.Key)).ToDictionary(d => d.Key, d => d.Value, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ReleaseFeature> GetReleaseFeatures(IEnumerable<string> products)
    {
        var set = products.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Releases.Where(r => set.Contains(r.ProductName)).ToList();
    }

    public IReadOnlyList<LearnModule> GetModules(string product, int count) =>
        Modules.Where(m => m.Product == product).OrderByDescending(m => m.Popularity).Take(count).ToList();

    public FakeSnapshot AddDoc(string key, bool current = true, DateTime? msDate = null, DateTime? prev = null, params string[] steps)
    {
        var info = new DocInfo
        {
            Key = key,
            Url = LearnUrls.PageUrl(key),
            TocTitle = "目次:" + key,
            Breadcrumb = "パン > " + key,
            IsCurrent = current,
            PageTitle = "ページ:" + key,
            MsDate = msDate,
            PrevMsDate = prev,
        };
        foreach (var step in steps)
        {
            info.Steps.Add(new PageStep("見出し", step));
        }

        Docs[key] = info;
        return this;
    }
}

/// <summary>URL ごとに決めた応答を返す偽の取得口。</summary>
internal sealed class FakeFetcher : ISpecFetcher
{
    private readonly Dictionary<string, Func<string>> _responses = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Requested { get; } = [];
    public Func<string, string?>? Fallback { get; set; }

    public FakeFetcher On(string url, string body)
    {
        _responses[url] = () => body;
        return this;
    }

    public FakeFetcher Fail(string url, HttpStatusCode status)
    {
        _responses[url] = () => throw new SpecFetchException(url, status, $"HTTP {(int)status}: {url}");
        return this;
    }

    public Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (Requested)
        {
            Requested.Add(url);
        }

        if (_responses.TryGetValue(url, out var response))
        {
            return Task.FromResult(response());
        }

        var fallback = Fallback?.Invoke(url);
        if (fallback is not null)
        {
            return Task.FromResult(fallback);
        }

        throw new SpecFetchException(url, HttpStatusCode.NotFound, $"HTTP 404: {url}");
    }
}
