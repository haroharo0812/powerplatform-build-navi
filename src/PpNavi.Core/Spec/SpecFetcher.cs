using System.Net;
using System.Net.Http.Headers;

namespace PpNavi.Core.Spec;

/// <summary>最新仕様の取得口。テストでは偽物に差し替える。</summary>
public interface ISpecFetcher
{
    Task<string> GetStringAsync(string url, CancellationToken cancellationToken);
}

/// <summary>取得に失敗したことを表す例外（HTTP 状態を持つ）。</summary>
public sealed class SpecFetchException(string url, HttpStatusCode? status, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public string Url { get; } = url;
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// HttpClient による取得。認証不要の公開エンドポイントだけを読む。
/// 一時的な失敗（429 / 5xx / 通信断）は待ち時間を延ばしながら最大 3 回まで再試行する。
/// </summary>
public sealed class HttpSpecFetcher : ISpecFetcher, IDisposable
{
    private readonly HttpClient _client;
    private readonly int _maxAttempts;

    public HttpSpecFetcher(HttpMessageHandler? handler = null, int maxAttempts = 3, TimeSpan? timeout = null)
    {
        _client = handler is null
            ? new HttpClient(new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            })
            : new HttpClient(handler);
        _client.Timeout = timeout ?? TimeSpan.FromSeconds(60);
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PpBuildNavi", "1.0"));
        _client.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue("ja-JP"));
        _maxAttempts = Math.Max(1, maxAttempts);
    }

    public async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await _client.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                }

                var transient = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                if (!transient || attempt >= _maxAttempts)
                {
                    throw new SpecFetchException(url, response.StatusCode,
                        $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {url}");
                }
            }
            catch (HttpRequestException ex) when (attempt < _maxAttempts)
            {
                _ = ex; // 通信断は再試行する
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                if (attempt >= _maxAttempts)
                {
                    throw new SpecFetchException(url, null, $"タイムアウトしました: {url}", ex);
                }
            }
            catch (HttpRequestException ex)
            {
                throw new SpecFetchException(url, ex.StatusCode, $"通信に失敗しました: {ex.Message}（{url}）", ex);
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), cancellationToken).ConfigureAwait(false);
        }
    }

    public void Dispose() => _client.Dispose();
}
