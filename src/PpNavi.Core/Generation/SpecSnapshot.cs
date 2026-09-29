using PpNavi.Core.Models;
using PpNavi.Core.Repositories;

namespace PpNavi.Core.Generation;

/// <summary>手順書を組み立てるときに参照する「内部に構築済みの最新仕様」。</summary>
public interface ISpecSnapshot
{
    /// <summary>最後に完了した取込。未取得なら null。</summary>
    SpecRunInfo? LatestRun { get; }

    IReadOnlyDictionary<string, DocInfo> GetDocs(IEnumerable<string> keys);

    IReadOnlyList<ReleaseFeature> GetReleaseFeatures(IEnumerable<string> products);

    IReadOnlyList<LearnModule> GetModules(string product, int count);
}

/// <summary>DB から引く実装。</summary>
public sealed class DbSpecSnapshot(SpecRepository repository) : ISpecSnapshot
{
    private readonly Lazy<SpecRunInfo?> _latest = new(repository.GetLatestCompletedRun);

    public SpecRunInfo? LatestRun => _latest.Value;

    public IReadOnlyDictionary<string, DocInfo> GetDocs(IEnumerable<string> keys) => repository.GetDocInfos(keys);

    public IReadOnlyList<ReleaseFeature> GetReleaseFeatures(IEnumerable<string> products) =>
        repository.GetReleaseFeatures(products);

    public IReadOnlyList<LearnModule> GetModules(string product, int count) => repository.GetTopModules(product, count);
}

/// <summary>最新仕様をまだ取り込んでいない状態（テストや初回起動時）。</summary>
public sealed class EmptySpecSnapshot : ISpecSnapshot
{
    public static EmptySpecSnapshot Instance { get; } = new();

    public SpecRunInfo? LatestRun => null;

    public IReadOnlyDictionary<string, DocInfo> GetDocs(IEnumerable<string> keys) => new Dictionary<string, DocInfo>();

    public IReadOnlyList<ReleaseFeature> GetReleaseFeatures(IEnumerable<string> products) => [];

    public IReadOnlyList<LearnModule> GetModules(string product, int count) => [];
}
