using Microsoft.Data.SqlClient;
using PpNavi.Core.Data;
using PpNavi.Core.Models;
using PpNavi.Core.Seed;

namespace PpNavi.Core.Repositories;

/// <summary>シナリオ候補（t_scenario_candidate）と、候補から追加したシナリオ（u_scenario）の読み書き。</summary>
public sealed class CandidateRepository(SqlDatabase database)
{
    /// <summary>候補を出典 URL で登録・更新する。追加済み・除外の状態は保つ。戻り値は新しく加わったか。</summary>
    public bool Upsert(ScenarioCandidate candidate)
    {
        var inserted = database.ExecuteScalar<int>("""
            SET NOCOUNT ON;
            DECLARE @actions TABLE (action nvarchar(10));
            MERGE dbo.t_scenario_candidate AS t
            USING (SELECT @url AS source_url) AS s ON t.source_url = s.source_url
            WHEN MATCHED THEN UPDATE SET
                title = @title, category = COALESCE(@category, t.category), description = COALESCE(@description, t.description),
                published_date = COALESCE(@published, t.published_date), suggested_features = @features,
                search_keyword = COALESCE(t.search_keyword, @keyword), checked_at = SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (source_url, source_kind, source_name, title, category, description, published_date, search_keyword, suggested_features)
                VALUES (@url, @kind, @name, @title, @category, @description, @published, @keyword, @features)
            OUTPUT $action INTO @actions;
            SELECT COUNT(*) FROM @actions WHERE action = 'INSERT';
            """,
            new
            {
                url = Limit(candidate.SourceUrl, 800),
                kind = candidate.SourceKind,
                name = Limit(candidate.SourceName, 200),
                title = Limit(candidate.Title, 400),
                category = Limit(candidate.Category, 300),
                description = Limit(candidate.Description, 2000),
                published = candidate.PublishedDate?.Date,
                keyword = Limit(candidate.SearchKeyword, 200),
                features = candidate.SuggestedFeatures.Count == 0 ? null : string.Join(",", candidate.SuggestedFeatures),
            });
        return inserted > 0;
    }

    public List<ScenarioCandidate> List(string? text, string? status, string? kind, int limit = 1000)
    {
        var pattern = string.IsNullOrWhiteSpace(text) ? null : "%" + text.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
        return database.Query("""
            SELECT TOP (@limit) * FROM dbo.t_scenario_candidate
             WHERE (@pattern IS NULL OR title LIKE @pattern OR description LIKE @pattern OR category LIKE @pattern OR search_keyword LIKE @pattern)
               AND (@status IS NULL OR status = @status)
               AND (@kind IS NULL OR source_kind = @kind)
             ORDER BY CASE status WHEN 'new' THEN 0 WHEN 'added' THEN 1 ELSE 2 END, checked_at DESC, candidate_id DESC
            """, Read, new { limit, pattern, status, kind });
    }

    public ScenarioCandidate? Get(int candidateId) =>
        database.QuerySingle("SELECT * FROM dbo.t_scenario_candidate WHERE candidate_id = @candidateId", Read, new { candidateId });

    public ScenarioCandidate? FindByUrl(string url) =>
        database.QuerySingle("SELECT * FROM dbo.t_scenario_candidate WHERE source_url = @url", Read, new { url });

    public void SetStatus(int candidateId, string status) =>
        database.Execute("UPDATE dbo.t_scenario_candidate SET status = @status WHERE candidate_id = @candidateId", new { candidateId, status });

    public (int New, int Added, int Dismissed) Counts()
    {
        var row = database.Query("""
            SELECT SUM(CASE WHEN status = 'new' THEN 1 ELSE 0 END), SUM(CASE WHEN status = 'added' THEN 1 ELSE 0 END),
                   SUM(CASE WHEN status = 'dismissed' THEN 1 ELSE 0 END)
              FROM dbo.t_scenario_candidate
            """, r => (r.IsDBNull(0) ? 0 : r.GetInt32(0), r.IsDBNull(1) ? 0 : r.GetInt32(1), r.IsDBNull(2) ? 0 : r.GetInt32(2)));
        return row[0];
    }

    /// <summary>候補からシナリオを追加する（候補は「追加済み」になる）。戻り値はシナリオ コード（U0001 など）。</summary>
    public string AddScenario(CustomScenarioInput input)
    {
        return database.RunInTransaction((connection, transaction) =>
        {
            var max = SqlDatabase.ExecuteScalar<string>(connection, transaction,
                "SELECT MAX(scenario_code) FROM dbo.u_scenario WITH (UPDLOCK, HOLDLOCK)");
            var next = 1;
            if (max is not null && int.TryParse(max[1..], out var number))
            {
                next = number + 1;
            }

            var code = "U" + next.ToString("0000");
            SqlDatabase.Execute(connection, transaction, """
                INSERT INTO dbo.u_scenario (scenario_code, candidate_id, category, name, summary, effect, features, presets,
                                            source_url, source_title, source_name, source_date)
                VALUES (@code, @candidateId, @category, @name, @summary, @effect, @features, @presets,
                        @url, @title, @sourceName, @sourceDate)
                """,
                new
                {
                    code, candidateId = input.CandidateId, category = Limit(input.Category, 60), name = Limit(input.Name, 120),
                    summary = Limit(input.Summary, 2000), effect = Limit(input.Effect, 1000),
                    features = string.Join(",", input.Features),
                    presets = input.Presets.Count == 0 ? null : SeedLoader.FormatPresets(input.Presets),
                    url = Limit(input.SourceUrl, 800), title = Limit(input.SourceTitle, 400),
                    sourceName = Limit(input.SourceName, 200), sourceDate = input.SourceDate?.Date,
                });

            if (input.CandidateId is { } id)
            {
                SqlDatabase.Execute(connection, transaction,
                    "UPDATE dbo.t_scenario_candidate SET status = 'added' WHERE candidate_id = @id", new { id });
            }

            return code;
        });
    }

    /// <summary>追加したシナリオを消す。元の候補は「未追加」に戻す。</summary>
    public bool DeleteScenario(string scenarioCode)
    {
        return database.RunInTransaction((connection, transaction) =>
        {
            var candidateId = SqlDatabase.ExecuteScalar<int?>(connection, transaction,
                "SELECT candidate_id FROM dbo.u_scenario WHERE scenario_code = @scenarioCode", new { scenarioCode });
            var deleted = SqlDatabase.Execute(connection, transaction,
                "DELETE FROM dbo.u_scenario WHERE scenario_code = @scenarioCode", new { scenarioCode });
            if (candidateId is { } id
                && SqlDatabase.ExecuteScalar<int>(connection, transaction, "SELECT COUNT(*) FROM dbo.u_scenario WHERE candidate_id = @id", new { id }) == 0)
            {
                SqlDatabase.Execute(connection, transaction,
                    "UPDATE dbo.t_scenario_candidate SET status = 'new' WHERE candidate_id = @id", new { id });
            }

            return deleted > 0;
        });
    }

    public List<string> CustomCategories() =>
        database.Query("SELECT DISTINCT category FROM dbo.u_scenario ORDER BY category", r => r.GetString(0));

    private static ScenarioCandidate Read(SqlDataReader r) => new()
    {
        CandidateId = SqlDatabase.GetInt32(r, "candidate_id"),
        SourceUrl = SqlDatabase.GetString(r, "source_url"),
        SourceKind = SqlDatabase.GetString(r, "source_kind"),
        SourceName = SqlDatabase.GetString(r, "source_name"),
        Title = SqlDatabase.GetString(r, "title"),
        Category = SqlDatabase.GetNullableString(r, "category"),
        Description = SqlDatabase.GetNullableString(r, "description"),
        PublishedDate = r.IsDBNull(r.GetOrdinal("published_date")) ? null : r.GetDateTime(r.GetOrdinal("published_date")),
        SearchKeyword = SqlDatabase.GetNullableString(r, "search_keyword"),
        SuggestedFeatures = SeedLoader.SplitList(SqlDatabase.GetNullableString(r, "suggested_features"), ','),
        Status = SqlDatabase.GetString(r, "status"),
        FoundAt = SqlDatabase.GetDateTime(r, "found_at"),
        CheckedAt = SqlDatabase.GetDateTime(r, "checked_at"),
    };

    private static string? Limit(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];
}
