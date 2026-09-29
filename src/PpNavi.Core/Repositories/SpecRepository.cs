using System.Data;
using Microsoft.Data.SqlClient;
using PpNavi.Core.Data;
using PpNavi.Core.Models;

namespace PpNavi.Core.Repositories;

/// <summary>
/// ダウンロードした最新仕様（目次・ページ要点・リリース計画・Learn モジュール）の保存と検索。
/// 大量行は一時表へ SqlBulkCopy してから MERGE する（1 往復で数千行）。
/// </summary>
public sealed class SpecRepository(SqlDatabase database)
{
    public const string DirectSourceCode = "DIRECT";

    // ------------------------------------------------------------------
    // 取込の記録
    // ------------------------------------------------------------------

    public int StartRun(string options) =>
        database.ExecuteScalar<int>("""
            SET NOCOUNT ON;
            INSERT INTO dbo.t_spec_run (status, options) VALUES ('running', @options);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """, new { options });

    public void Log(int runId, string level, string message) =>
        database.Execute("INSERT INTO dbo.t_spec_run_log (run_id, level, message) VALUES (@runId, @level, @message)",
            new { runId, level, message = message.Length > 2000 ? message[..2000] : message });

    public void FinishRun(int runId, string status, SpecRunInfo counts, string? message) =>
        database.Execute("""
            UPDATE dbo.t_spec_run
               SET finished_at = SYSDATETIME(), status = @status,
                   toc_pages = @tocPages, new_pages = @newPages, removed_pages = @removedPages,
                   detail_pages = @detailPages, changed_pages = @changedPages,
                   release_features = @releaseFeatures, new_features = @newFeatures,
                   modules = @modules, error_count = @errorCount, message = @message
             WHERE run_id = @runId
            """,
            new
            {
                runId, status, counts.TocPages, counts.NewPages, counts.RemovedPages, counts.DetailPages,
                counts.ChangedPages, counts.ReleaseFeatures, counts.NewFeatures, counts.Modules, counts.ErrorCount, message,
            });

    /// <summary>成功（または一部失敗）で終わった最新の取込。まだ無ければ null。</summary>
    public SpecRunInfo? GetLatestCompletedRun() =>
        database.QuerySingle("""
            SELECT TOP (1) * FROM dbo.t_spec_run WHERE status IN ('success', 'partial') ORDER BY run_id DESC
            """, ReadRun);

    public List<SpecRunInfo> GetRuns(int limit = 30) =>
        database.Query("SELECT TOP (@limit) * FROM dbo.t_spec_run ORDER BY run_id DESC", ReadRun, new { limit });

    public List<SpecRunLog> GetRunLogs(int runId) =>
        database.Query("SELECT logged_at, level, message FROM dbo.t_spec_run_log WHERE run_id = @runId ORDER BY log_id",
            r => new SpecRunLog
            {
                LoggedAt = SqlDatabase.GetDateTime(r, "logged_at"),
                Level = SqlDatabase.GetString(r, "level"),
                Message = SqlDatabase.GetString(r, "message"),
            }, new { runId });

    /// <summary>前回、異常終了して running のまま残った記録を「中止」に直す。</summary>
    public int CloseStaleRuns() =>
        database.Execute("""
            UPDATE dbo.t_spec_run SET status = 'cancelled', finished_at = SYSDATETIME(),
                   message = CONCAT(ISNULL(message, N''), N'（前回の実行が完了しなかったため中止扱い）')
             WHERE status = 'running'
            """);

    private static SpecRunInfo ReadRun(SqlDataReader r) => new()
    {
        RunId = SqlDatabase.GetInt32(r, "run_id"),
        StartedAt = SqlDatabase.GetDateTime(r, "started_at"),
        FinishedAt = r.IsDBNull(r.GetOrdinal("finished_at")) ? null : SqlDatabase.GetDateTime(r, "finished_at"),
        Status = SqlDatabase.GetString(r, "status"),
        Options = SqlDatabase.GetNullableString(r, "options"),
        TocPages = SqlDatabase.GetInt32(r, "toc_pages"),
        NewPages = SqlDatabase.GetInt32(r, "new_pages"),
        RemovedPages = SqlDatabase.GetInt32(r, "removed_pages"),
        DetailPages = SqlDatabase.GetInt32(r, "detail_pages"),
        ChangedPages = SqlDatabase.GetInt32(r, "changed_pages"),
        ReleaseFeatures = SqlDatabase.GetInt32(r, "release_features"),
        NewFeatures = SqlDatabase.GetInt32(r, "new_features"),
        Modules = SqlDatabase.GetInt32(r, "modules"),
        ErrorCount = SqlDatabase.GetInt32(r, "error_count"),
        Message = SqlDatabase.GetNullableString(r, "message"),
    };

    // ------------------------------------------------------------------
    // 目次
    // ------------------------------------------------------------------

    /// <summary>目次 1 つ分のページを取り込む。戻り値は（取り込んだ数, 新しく現れた数）。</summary>
    public (int Total, int New) UpsertTocPages(string sourceCode, IReadOnlyList<TocEntry> entries, int runId)
    {
        var table = new DataTable();
        table.Columns.Add("page_key", typeof(string));
        table.Columns.Add("toc_title", typeof(string));
        table.Columns.Add("breadcrumb", typeof(string));
        table.Columns.Add("url", typeof(string));
        foreach (var e in entries.Where(e => e.Key.Length <= 400))
        {
            table.Rows.Add(e.Key, Limit(e.Title, 400), Limit(e.Breadcrumb, 1200), Limit(e.Url, 800));
        }

        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        SqlDatabase.Execute(connection, transaction, """
            CREATE TABLE #toc (page_key nvarchar(400) NOT NULL PRIMARY KEY, toc_title nvarchar(400) NOT NULL,
                               breadcrumb nvarchar(1200) NOT NULL, url nvarchar(800) NOT NULL);
            """);
        BulkCopy(connection, transaction, "#toc", table);

        var inserted = SqlDatabase.ExecuteScalar<int>(connection, transaction, """
            SET NOCOUNT ON;
            DECLARE @actions TABLE (action nvarchar(10));
            MERGE dbo.t_doc_page AS t
            USING #toc AS s ON t.page_key = s.page_key
            WHEN MATCHED THEN
                UPDATE SET toc_title = s.toc_title, breadcrumb = s.breadcrumb, url = s.url,
                           is_current = 1, last_seen_run = @runId,
                           source_code = CASE WHEN t.source_code = @direct THEN @source ELSE t.source_code END
            WHEN NOT MATCHED THEN
                INSERT (page_key, source_code, toc_title, breadcrumb, url, is_current, first_seen_run, last_seen_run)
                VALUES (s.page_key, @source, s.toc_title, s.breadcrumb, s.url, 1, @runId, @runId)
            OUTPUT $action INTO @actions;
            SELECT COUNT(*) FROM @actions WHERE action = 'INSERT';
            """, new { runId, source = sourceCode, direct = DirectSourceCode });
        transaction.Commit();
        return (table.Rows.Count, inserted);
    }

    /// <summary>今回取得できた目次から消えたページに印を付ける。戻り値は新たに消えたページ数。</summary>
    public int MarkRemovedPages(int runId, IReadOnlyCollection<string> fetchedSources)
    {
        if (fetchedSources.Count == 0)
        {
            return 0;
        }

        return database.Execute("""
            UPDATE dbo.t_doc_page SET is_current = 0
             WHERE is_current = 1 AND last_seen_run < @runId
               AND source_code IN (SELECT value FROM STRING_SPLIT(@sources, '|'))
            """, new { runId, sources = string.Join("|", fetchedSources) });
    }

    // ------------------------------------------------------------------
    // ページ本文の要点
    // ------------------------------------------------------------------

    /// <summary>ページの要点を保存する。公式の更新日（ms.date）が前回と変わっていれば true。</summary>
    public bool SaveDetail(string key, string url, PageDetail detail, int runId)
    {
        return database.RunInTransaction((connection, transaction) =>
        {
            var previous = SqlDatabase.Query(connection, transaction,
                "SELECT ms_date FROM dbo.t_doc_page WITH (UPDLOCK) WHERE page_key = @key",
                r => r.IsDBNull(0) ? (DateTime?)null : r.GetDateTime(0), new { key });

            if (previous.Count == 0)
            {
                // 目次には無いが公開されているページ（別の目次配下など）
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.t_doc_page (page_key, source_code, toc_title, breadcrumb, url, is_current, first_seen_run, last_seen_run)
                    VALUES (@key, @direct, @title, N'（取得した目次の外にあるページ）', @url, 1, @runId, @runId)
                    """, new { key, direct = DirectSourceCode, title = Limit(detail.Title ?? key, 400), url, runId });
            }

            var old = previous.Count == 0 ? null : previous[0];
            var msDate = detail.MsDate?.Date;
            SqlDatabase.Execute(connection, transaction, """
                UPDATE dbo.t_doc_page
                   SET prev_ms_date = ms_date, ms_date = @msDate, page_title = @title, description = @description,
                       updated_at = @updatedAt, git_url = @gitUrl, detail_fetched_at = SYSDATETIME(), detail_status = N'OK'
                 WHERE page_key = @key;
                DELETE FROM dbo.t_doc_heading WHERE page_key = @key;
                DELETE FROM dbo.t_doc_step WHERE page_key = @key;
                """,
                new
                {
                    key, msDate, title = Limit(detail.Title, 400), description = Limit(detail.Description, 1200),
                    updatedAt = detail.UpdatedAt, gitUrl = Limit(detail.GitUrl, 800),
                });

            var seq = 0;
            foreach (var heading in detail.Headings.Take(200))
            {
                SqlDatabase.Execute(connection, transaction,
                    "INSERT INTO dbo.t_doc_heading (page_key, seq, level, text) VALUES (@key, @seq, @level, @text)",
                    new { key, seq = ++seq, level = (byte)heading.Level, text = Limit(heading.Text, 400) });
            }

            seq = 0;
            foreach (var step in detail.Steps.Take(300))
            {
                SqlDatabase.Execute(connection, transaction,
                    "INSERT INTO dbo.t_doc_step (page_key, seq, heading, text) VALUES (@key, @seq, @heading, @text)",
                    new { key, seq = ++seq, heading = Limit(step.Heading, 400), text = Limit(step.Text, 1000) });
            }

            return old is not null && msDate is not null && old.Value.Date != msDate.Value;
        });
    }

    public void SaveDetailFailure(string key, string status) =>
        database.Execute("""
            UPDATE dbo.t_doc_page SET detail_status = @status, detail_fetched_at = SYSDATETIME() WHERE page_key = @key
            """, new { key, status = Limit(status, 200) });

    /// <summary>手順書に載せるページ情報をまとめて引く（見つからないキーは結果に含まれない）。</summary>
    /// <summary>複数ページの詳細（見出し・手順すべて）を 1 回でまとめて引く（⑦ の照合用）。</summary>
    public Dictionary<string, DocInfo> GetDocDetails(IEnumerable<string> keys)
    {
        var result = GetDocInfos(keys, int.MaxValue);
        if (result.Count == 0)
        {
            return result;
        }

        foreach (var (key, level, text) in database.Query("""
                     SELECT page_key, level, text FROM dbo.t_doc_heading
                      WHERE page_key IN (SELECT value FROM STRING_SPLIT(@keys, '|'))
                      ORDER BY page_key, seq
                     """, r => (r.GetString(0), (int)r.GetByte(1), r.GetString(2)), new { keys = string.Join("|", result.Keys) }))
        {
            if (result.TryGetValue(key, out var info))
            {
                info.Headings.Add(new PageHeading(level, text));
            }
        }

        return result;
    }

    public Dictionary<string, DocInfo> GetDocInfos(IEnumerable<string> keys, int maxSteps = 12)
    {
        var list = keys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var result = new Dictionary<string, DocInfo>(StringComparer.OrdinalIgnoreCase);
        if (list.Count == 0)
        {
            return result;
        }

        using var connection = database.OpenConnection();
        var joined = string.Join("|", list);
        foreach (var info in SqlDatabase.Query(connection, null, """
                     SELECT p.* FROM dbo.t_doc_page p
                      WHERE p.page_key IN (SELECT value FROM STRING_SPLIT(@keys, '|'))
                     """, ReadDoc, new { keys = joined }))
        {
            result[info.Key] = info;
        }

        foreach (var (key, heading, text) in SqlDatabase.Query(connection, null, """
                     SELECT page_key, heading, text FROM dbo.t_doc_step
                      WHERE page_key IN (SELECT value FROM STRING_SPLIT(@keys, '|')) AND seq <= @maxSteps
                      ORDER BY page_key, seq
                     """, r => (SqlDatabase.GetString(r, "page_key"), SqlDatabase.GetNullableString(r, "heading"),
                         SqlDatabase.GetString(r, "text")), new { keys = joined, maxSteps }))
        {
            if (result.TryGetValue(key, out var info))
            {
                info.Steps.Add(new PageStep(heading, text));
            }
        }

        return result;
    }

    /// <summary>1 ページの詳細（見出し・手順すべて）。</summary>
    public DocInfo? GetDocDetail(string key)
    {
        using var connection = database.OpenConnection();
        var info = SqlDatabase.Query(connection, null, "SELECT * FROM dbo.t_doc_page WHERE page_key = @key", ReadDoc, new { key })
            .FirstOrDefault();
        if (info is null)
        {
            return null;
        }

        info.Headings.AddRange(SqlDatabase.Query(connection, null,
            "SELECT level, text FROM dbo.t_doc_heading WHERE page_key = @key ORDER BY seq",
            r => new PageHeading(r.GetByte(0), r.GetString(1)), new { key }));
        info.Steps.AddRange(SqlDatabase.Query(connection, null,
            "SELECT heading, text FROM dbo.t_doc_step WHERE page_key = @key ORDER BY seq",
            r => new PageStep(r.IsDBNull(0) ? null : r.GetString(0), r.GetString(1)), new { key }));
        return info;
    }

    /// <summary>目次のページ検索（画面の「最新仕様を調べる」用）。</summary>
    public List<DocInfo> SearchPages(string? text, string? sourceCode, bool onlyRemoved, bool onlyDetailed, int limit = 500)
    {
        var pattern = string.IsNullOrWhiteSpace(text) ? null : "%" + EscapeLike(text.Trim()) + "%";
        return database.Query("""
            SELECT TOP (@limit) p.* FROM dbo.t_doc_page p
             WHERE (@pattern IS NULL OR p.toc_title LIKE @pattern ESCAPE '\' OR p.breadcrumb LIKE @pattern ESCAPE '\'
                    OR p.page_key LIKE @pattern ESCAPE '\' OR p.page_title LIKE @pattern ESCAPE '\')
               AND (@source IS NULL OR p.source_code = @source)
               AND (@onlyRemoved = 0 OR p.is_current = 0)
               AND (@onlyDetailed = 0 OR p.detail_fetched_at IS NOT NULL)
             ORDER BY p.source_code, p.breadcrumb
            """, ReadDoc, new { limit, pattern, source = sourceCode, onlyRemoved, onlyDetailed });
    }

    public List<SourceStat> GetSourceStats() =>
        database.Query("""
            SELECT s.source_code, s.name, s.toc_path,
                   SUM(CASE WHEN p.is_current = 1 THEN 1 ELSE 0 END) AS current_pages,
                   SUM(CASE WHEN p.is_current = 0 THEN 1 ELSE 0 END) AS removed_pages,
                   SUM(CASE WHEN p.detail_fetched_at IS NOT NULL THEN 1 ELSE 0 END) AS detail_pages,
                   MAX(r.started_at) AS last_seen_at
              FROM dbo.m_spec_source s
              LEFT JOIN dbo.t_doc_page p ON p.source_code = s.source_code
              LEFT JOIN dbo.t_spec_run r ON r.run_id = p.last_seen_run
             GROUP BY s.source_code, s.name, s.toc_path, s.sort_no
             ORDER BY s.sort_no
            """,
            r => new SourceStat
            {
                SourceCode = SqlDatabase.GetString(r, "source_code"),
                Name = SqlDatabase.GetString(r, "name"),
                TocPath = SqlDatabase.GetString(r, "toc_path"),
                CurrentPages = SqlDatabase.GetInt32(r, "current_pages"),
                RemovedPages = SqlDatabase.GetInt32(r, "removed_pages"),
                DetailPages = SqlDatabase.GetInt32(r, "detail_pages"),
                LastSeenAt = r.IsDBNull(r.GetOrdinal("last_seen_at")) ? null : SqlDatabase.GetDateTime(r, "last_seen_at"),
            });

    private static DocInfo ReadDoc(SqlDataReader r) => new()
    {
        Key = SqlDatabase.GetString(r, "page_key"),
        Url = SqlDatabase.GetString(r, "url"),
        TocTitle = SqlDatabase.GetString(r, "toc_title"),
        Breadcrumb = SqlDatabase.GetString(r, "breadcrumb"),
        IsCurrent = SqlDatabase.GetBoolean(r, "is_current"),
        PageTitle = SqlDatabase.GetNullableString(r, "page_title"),
        Description = SqlDatabase.GetNullableString(r, "description"),
        MsDate = NullableDate(r, "ms_date"),
        PrevMsDate = NullableDate(r, "prev_ms_date"),
        DetailFetchedAt = NullableDate(r, "detail_fetched_at"),
        DetailStatus = SqlDatabase.GetNullableString(r, "detail_status"),
        SourceCode = SqlDatabase.GetString(r, "source_code"),
        FirstSeenRun = SqlDatabase.GetInt32(r, "first_seen_run"),
    };

    // ------------------------------------------------------------------
    // リリース計画
    // ------------------------------------------------------------------

    public (int Total, int New) UpsertReleaseFeatures(IReadOnlyList<ReleaseFeature> features, int runId)
    {
        var table = new DataTable();
        foreach (var (name, type) in new (string, Type)[]
                 {
                     ("release_plan_id", typeof(string)), ("product_name", typeof(string)), ("feature_name", typeof(string)),
                     ("investment_area", typeof(string)), ("enabled_for", typeof(string)), ("preview_date", typeof(DateTime)),
                     ("ga_date", typeof(DateTime)), ("preview_wave", typeof(string)), ("ga_wave", typeof(string)),
                     ("business_value", typeof(string)), ("feature_details", typeof(string)), ("japan_availability", typeof(string)),
                     ("japanese_available", typeof(string)), ("last_git_commit", typeof(DateTime)),
                 })
        {
            table.Columns.Add(name, type);
        }

        foreach (var f in features.DistinctBy(f => f.Id))
        {
            table.Rows.Add(Limit(f.Id, 40), Limit(f.ProductName, 200), Limit(f.FeatureName, 600), Limit(f.InvestmentArea, 300),
                Limit(f.EnabledFor, 300), (object?)f.PreviewDate ?? DBNull.Value, (object?)f.GaDate ?? DBNull.Value,
                Limit(f.PreviewWave, 60), Limit(f.GaWave, 60), f.BusinessValue, f.FeatureDetails,
                Limit(f.JapanAvailability, 100), Limit(f.JapaneseAvailability, 100), (object?)f.LastGitCommit ?? DBNull.Value);
        }

        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        SqlDatabase.Execute(connection, transaction, """
            SELECT TOP (0) release_plan_id, product_name, feature_name, investment_area, enabled_for, preview_date, ga_date,
                   preview_wave, ga_wave, business_value, feature_details, japan_availability, japanese_available, last_git_commit
              INTO #rel FROM dbo.t_release_feature;
            """);
        BulkCopy(connection, transaction, "#rel", table);
        var inserted = SqlDatabase.ExecuteScalar<int>(connection, transaction, """
            SET NOCOUNT ON;
            DECLARE @actions TABLE (action nvarchar(10));
            MERGE dbo.t_release_feature AS t
            USING #rel AS s ON t.release_plan_id = s.release_plan_id
            WHEN MATCHED THEN UPDATE SET
                product_name = s.product_name, feature_name = s.feature_name, investment_area = s.investment_area,
                enabled_for = s.enabled_for, preview_date = s.preview_date, ga_date = s.ga_date, preview_wave = s.preview_wave,
                ga_wave = s.ga_wave, business_value = s.business_value, feature_details = s.feature_details,
                japan_availability = s.japan_availability, japanese_available = s.japanese_available,
                last_git_commit = s.last_git_commit, is_current = 1, last_seen_run = @runId
            WHEN NOT MATCHED THEN INSERT
                (release_plan_id, product_name, feature_name, investment_area, enabled_for, preview_date, ga_date, preview_wave,
                 ga_wave, business_value, feature_details, japan_availability, japanese_available, last_git_commit,
                 is_current, first_seen_run, last_seen_run)
                VALUES (s.release_plan_id, s.product_name, s.feature_name, s.investment_area, s.enabled_for, s.preview_date,
                        s.ga_date, s.preview_wave, s.ga_wave, s.business_value, s.feature_details, s.japan_availability,
                        s.japanese_available, s.last_git_commit, 1, @runId, @runId)
            OUTPUT $action INTO @actions;
            SELECT COUNT(*) FROM @actions WHERE action = 'INSERT';
            """, new { runId });
        SqlDatabase.Execute(connection, transaction,
            "UPDATE dbo.t_release_feature SET is_current = 0 WHERE is_current = 1 AND last_seen_run < @runId", new { runId });
        transaction.Commit();
        return (table.Rows.Count, inserted);
    }

    public List<ReleaseFeature> GetReleaseFeatures(IEnumerable<string> products) =>
        database.Query("""
            SELECT * FROM dbo.t_release_feature
             WHERE is_current = 1 AND product_name IN (SELECT value FROM STRING_SPLIT(@products, '|'))
            """, ReadRelease, new { products = string.Join("|", products) });

    public List<ReleaseFeature> SearchReleases(string? text, string? product, bool onlyJapan, int limit = 500)
    {
        var pattern = string.IsNullOrWhiteSpace(text) ? null : "%" + EscapeLike(text.Trim()) + "%";
        return database.Query("""
            SELECT TOP (@limit) * FROM dbo.t_release_feature
             WHERE is_current = 1
               AND (@pattern IS NULL OR feature_name LIKE @pattern ESCAPE '\' OR investment_area LIKE @pattern ESCAPE '\'
                    OR business_value LIKE @pattern ESCAPE '\')
               AND (@product IS NULL OR product_name = @product)
               AND (@onlyJapan = 0 OR japan_availability IS NOT NULL)
             ORDER BY COALESCE(ga_date, preview_date) DESC, product_name
            """, ReadRelease, new { limit, pattern, product, onlyJapan });
    }

    public List<string> GetReleaseProducts() =>
        database.Query("SELECT DISTINCT product_name FROM dbo.t_release_feature WHERE is_current = 1 ORDER BY product_name",
            r => r.GetString(0));

    private static ReleaseFeature ReadRelease(SqlDataReader r) => new()
    {
        Id = SqlDatabase.GetString(r, "release_plan_id"),
        ProductName = SqlDatabase.GetString(r, "product_name"),
        FeatureName = SqlDatabase.GetString(r, "feature_name"),
        InvestmentArea = SqlDatabase.GetNullableString(r, "investment_area"),
        EnabledFor = SqlDatabase.GetNullableString(r, "enabled_for"),
        PreviewDate = NullableDate(r, "preview_date"),
        GaDate = NullableDate(r, "ga_date"),
        PreviewWave = SqlDatabase.GetNullableString(r, "preview_wave"),
        GaWave = SqlDatabase.GetNullableString(r, "ga_wave"),
        BusinessValue = SqlDatabase.GetNullableString(r, "business_value"),
        FeatureDetails = SqlDatabase.GetNullableString(r, "feature_details"),
        JapanAvailability = SqlDatabase.GetNullableString(r, "japan_availability"),
        JapaneseAvailability = SqlDatabase.GetNullableString(r, "japanese_available"),
        LastGitCommit = NullableDate(r, "last_git_commit"),
    };

    // ------------------------------------------------------------------
    // Learn モジュール
    // ------------------------------------------------------------------

    public int ReplaceModules(string product, IReadOnlyList<LearnModule> modules, int runId)
    {
        return database.RunInTransaction((connection, transaction) =>
        {
            SqlDatabase.Execute(connection, transaction, "DELETE FROM dbo.t_learn_module WHERE product = @product", new { product });
            var table = new DataTable();
            foreach (var (name, type) in new (string, Type)[]
                     {
                         ("uid", typeof(string)), ("product", typeof(string)), ("title", typeof(string)), ("summary", typeof(string)),
                         ("url", typeof(string)), ("duration_minutes", typeof(int)), ("levels", typeof(string)),
                         ("roles", typeof(string)), ("popularity", typeof(double)), ("last_modified", typeof(DateTime)),
                         ("last_seen_run", typeof(int)),
                     })
            {
                table.Columns.Add(name, type);
            }

            foreach (var m in modules.Where(m => m.Uid.Length <= 300).DistinctBy(m => m.Uid))
            {
                table.Rows.Add(m.Uid, product, Limit(m.Title, 400), Limit(m.Summary, 2000), Limit(m.Url, 800), m.DurationMinutes,
                    Limit(m.Levels, 200), Limit(m.Roles, 400), m.Popularity, (object?)m.LastModified ?? DBNull.Value, runId);
            }

            BulkCopy(connection, transaction, "dbo.t_learn_module", table);
            return table.Rows.Count;
        });
    }

    public List<LearnModule> GetTopModules(string product, int count) =>
        database.Query("""
            SELECT TOP (@count) * FROM dbo.t_learn_module WHERE product = @product ORDER BY popularity DESC, title
            """,
            r => new LearnModule
            {
                Uid = SqlDatabase.GetString(r, "uid"),
                Product = SqlDatabase.GetString(r, "product"),
                Title = SqlDatabase.GetString(r, "title"),
                Summary = SqlDatabase.GetNullableString(r, "summary"),
                Url = SqlDatabase.GetString(r, "url"),
                DurationMinutes = SqlDatabase.GetInt32(r, "duration_minutes"),
                Levels = SqlDatabase.GetNullableString(r, "levels"),
                Roles = SqlDatabase.GetNullableString(r, "roles"),
                Popularity = r.GetDouble(r.GetOrdinal("popularity")),
            }, new { count, product });

    /// <summary>全体の件数（画面上部の表示用）。</summary>
    public (int Pages, int Detailed, int Releases, int Modules) GetTotals()
    {
        var row = database.Query("""
            SELECT (SELECT COUNT(*) FROM dbo.t_doc_page WHERE is_current = 1),
                   (SELECT COUNT(*) FROM dbo.t_doc_page WHERE detail_fetched_at IS NOT NULL AND detail_status = N'OK'),
                   (SELECT COUNT(*) FROM dbo.t_release_feature WHERE is_current = 1),
                   (SELECT COUNT(*) FROM dbo.t_learn_module)
            """, r => (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)));
        return row[0];
    }

    // ------------------------------------------------------------------

    private static void BulkCopy(SqlConnection connection, SqlTransaction transaction, string destination, DataTable table)
    {
        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction)
        {
            DestinationTableName = destination,
            BatchSize = 2000,
            BulkCopyTimeout = 120,
        };
        foreach (DataColumn column in table.Columns)
        {
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        bulk.WriteToServer(table);
    }

    private static DateTime? NullableDate(SqlDataReader r, string column)
    {
        var index = r.GetOrdinal(column);
        return r.IsDBNull(index) ? null : r.GetDateTime(index);
    }

    private static string? Limit(string? text, int max) =>
        text is null ? null : text.Length <= max ? text : text[..max];

    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[");
}
