using PpNavi.Core.Data;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Repositories;
using PpNavi.Core.Seed;
using PpNavi.Core.Spec;

namespace PpNavi.Core.Services;

/// <summary>画面から使う部品一式。起動時に 1 つ作って各画面に渡す。</summary>
public sealed class AppServices
{
    private MasterData? _master;

    public AppServices(AppConfig config, string? seedDirectory = null)
    {
        Config = config;
        Database = new SqlDatabase(config.ConnectionString);
        Masters = new MasterRepository(Database);
        Specs = new SpecRepository(Database);
        Guides = new GuideRepository(Database);
        Candidates = new CandidateRepository(Database);
        StepUpdates = new StepUpdateRepository(Database);
        StepContent = new StepContentService(StepUpdates, Specs);
        SeedDirectory = seedDirectory ?? Path.Combine(AppContext.BaseDirectory, "seed");
    }

    public AppConfig Config { get; }
    public SqlDatabase Database { get; }
    public MasterRepository Masters { get; }
    public SpecRepository Specs { get; }
    public GuideRepository Guides { get; }
    public CandidateRepository Candidates { get; }
    public StepUpdateRepository StepUpdates { get; }
    public StepContentService StepContent { get; }
    public string SeedDirectory { get; }

    /// <summary>手順書に使うマスタ（seed に ⑦ で反映した本文の更新を当てたもの）。</summary>
    public MasterData Master => _master ??= StepContentService.ApplyTo(Masters.Load(), StepUpdates.GetActiveUpdates());

    /// <summary>seed のままのマスタ（⑦ で公式と比べる・本文を作る土台）。</summary>
    public MasterData LoadSeedMaster() => Masters.Load();

    /// <summary>
    /// seed フォルダーの内容が DB と違えば、マスタを入れ替える（起動時に呼ぶ。ネットワークは使わない）。
    /// seed に誤りがあれば入れ替えずに例外にする。
    /// </summary>
    public MasterSyncResult SyncMaster(bool force = false)
    {
        var loaded = SeedLoader.LoadDirectory(SeedDirectory);
        if (!loaded.IsValid)
        {
            throw new InvalidDataException("seed フォルダーの内容に誤りがあります。" + Environment.NewLine
                + string.Join(Environment.NewLine, loaded.Errors.Take(30)));
        }

        var current = Masters.GetSeedHash();
        if (!force && string.Equals(current, loaded.Hash, StringComparison.Ordinal))
        {
            _master = null;
            return new MasterSyncResult(false, loaded.Master.Describe());
        }

        Masters.Replace(loaded.Master, loaded.Hash);
        _master = null;
        return new MasterSyncResult(true, loaded.Master.Describe());
    }

    public GuideDocument BuildGuide(GuideSelection selection) =>
        new GuideBuilder(Master).Build(selection, new DbSpecSnapshot(Specs), DateTime.Now);

    /// <summary>手順書を作って保存し、保存後の ID 付きで返す。</summary>
    public GuideDocument CreateGuide(GuideSelection selection)
    {
        var guide = BuildGuide(selection);
        Guides.Save(guide);
        return guide;
    }

    public SpecUpdateService CreateSpecUpdater(ISpecFetcher fetcher) => new(Specs, fetcher);

    public ScenarioCandidateService CreateCandidateService(ISpecFetcher fetcher) => new(Candidates, fetcher);

    /// <summary>シナリオを追加・削除したあと、次に参照したときに DB から読み直す。</summary>
    public void InvalidateMaster() => _master = null;
}

public sealed record MasterSyncResult(bool Changed, string Summary);
