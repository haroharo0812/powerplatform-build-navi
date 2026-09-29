namespace PpNavi.Core.Spec;

/// <summary>Microsoft Learn（日本語）の URL とページキーの相互変換。</summary>
public static class LearnUrls
{
    public const string Host = "https://learn.microsoft.com";
    public const string Locale = "ja-jp";
    public const string Base = Host + "/" + Locale + "/";

    /// <summary>リリース プランナー（日本語）。ページ番号を付けて 100 件ずつ取得する。</summary>
    public const string ReleasePlanBase = "https://releaseplans.microsoft.com/ja-JP/allreleaseplans/";

    /// <summary>Learn カタログ API（トレーニング モジュール）。</summary>
    public const string CatalogBase = Host + "/api/catalog/";

    public static string TocUrl(string tocPath) => Base + tocPath.Trim('/') + "/toc.json";

    public static string PageUrl(string key) => Base + key;

    public static string ReleasePlanUrl(int page) => ReleasePlanBase + "?page=" + page;

    public static string CatalogUrl(string product) =>
        CatalogBase + "?locale=" + Locale + "&type=modules&product=" + Uri.EscapeDataString(product);

    /// <summary>Microsoft Learn 検索 API（日本語）。</summary>
    public static string SearchUrl(string query, int skip, int top) =>
        Host + "/api/search?search=" + Uri.EscapeDataString(query) + "&locale=" + Locale + "&$top=" + top + "&$skip=" + skip;

    /// <summary>learn.microsoft.com/ja-jp の URL ならページキーを返す（それ以外は null）。</summary>
    public static string? KeyFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith(Host + "/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = url[Host.Length..];
        return path.StartsWith("/" + Locale + "/", StringComparison.OrdinalIgnoreCase) ? NormalizeKey(url, "") : null;
    }

    /// <summary>出典 URL を記録用にそろえる（クエリ・アンカーを外し、Learn なら ja-jp の正規形にする）。</summary>
    public static string CanonicalUrl(string url)
    {
        var trimmed = url.Trim();
        var key = KeyFromUrl(trimmed);
        if (key is not null)
        {
            return PageUrl(key);
        }

        var cut = trimmed.IndexOfAny(['?', '#']);
        return cut > 0 ? trimmed[..cut] : trimmed;
    }

    public static bool IsExternal(string? docRef) =>
        docRef is not null && docRef.StartsWith("http", StringComparison.OrdinalIgnoreCase);

    /// <summary>手順テンプレートの doc: を表示用 URL にする。</summary>
    public static string ResolveDocUrl(string docRef) => IsExternal(docRef) ? docRef : PageUrl(docRef);

    /// <summary>
    /// 目次の href をページキー（ja-jp/ 以降・小文字・末尾スラッシュ無し）にする。
    /// Learn 以外のサイトへのリンクは null。
    /// </summary>
    /// <param name="href">toc.json の href（相対・ルート相対・絶対のいずれか）</param>
    /// <param name="tocPath">目次の場所（例: power-apps/maker）</param>
    public static string? NormalizeKey(string? href, string tocPath)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return null;
        }

        var value = href.Trim();

        // クエリ（?toc=...）とページ内アンカー（#...）は捨てる
        var cut = value.IndexOfAny(['?', '#']);
        if (cut >= 0)
        {
            value = value[..cut];
        }

        if (value.Length == 0)
        {
            return null; // 同じページ内のアンカーだけ
        }

        string path;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
                || !string.Equals(uri.Host, "learn.microsoft.com", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            path = uri.AbsolutePath;
        }
        else if (value.StartsWith('/'))
        {
            path = value;
        }
        else
        {
            path = "/" + tocPath.Trim('/') + "/" + value;
        }

        var segments = new List<string>();
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }

                continue;
            }

            segments.Add(segment.ToLowerInvariant());
        }

        // ロケール（/ja-jp/ や /en-us/）が付いていれば外す
        if (segments.Count > 0 && IsLocale(segments[0]))
        {
            segments.RemoveAt(0);
        }

        if (segments.Count > 0)
        {
            var last = segments[^1];
            if (last.EndsWith(".md", StringComparison.Ordinal) || last.EndsWith(".yml", StringComparison.Ordinal))
            {
                last = last[..last.LastIndexOf('.')];
                if (last == "index")
                {
                    segments.RemoveAt(segments.Count - 1);
                }
                else
                {
                    segments[^1] = last;
                }
            }
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    private static bool IsLocale(string segment) =>
        segment.Length == 5 && segment[2] == '-' && char.IsLetter(segment[0]) && char.IsLetter(segment[4]);
}
