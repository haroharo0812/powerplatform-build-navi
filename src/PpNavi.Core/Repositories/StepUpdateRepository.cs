using Microsoft.Data.SqlClient;
using PpNavi.Core.Data;
using PpNavi.Core.Models;

namespace PpNavi.Core.Repositories;

/// <summary>手順本文の更新（t_step_update）と、公式ページの確認基準（t_step_review）の読み書き。</summary>
public sealed class StepUpdateRepository(SqlDatabase database)
{
    public sealed record Review(string StepKey, string DocKey, string Hash, DateTime? BaselineDate, DateTime ReviewedAt);

    public Dictionary<string, Review> GetReviews() =>
        database.Query("SELECT * FROM dbo.t_step_review", r => new Review(
                SqlDatabase.GetString(r, "step_key"),
                SqlDatabase.GetString(r, "doc_key"),
                SqlDatabase.GetString(r, "baseline_hash"),
                r.IsDBNull(r.GetOrdinal("baseline_date")) ? null : r.GetDateTime(r.GetOrdinal("baseline_date")),
                SqlDatabase.GetDateTime(r, "reviewed_at")))
            .ToDictionary(x => x.StepKey, StringComparer.OrdinalIgnoreCase);

    /// <summary>確認の基準を「いまの公式の内容」にする。</summary>
    public void SaveReview(string stepKey, string docKey, string hash, DateTime? baselineDate) =>
        database.Execute("""
            MERGE dbo.t_step_review AS t
            USING (SELECT @stepKey AS step_key) AS s ON t.step_key = s.step_key
            WHEN MATCHED THEN UPDATE SET doc_key = @docKey, baseline_hash = @hash, baseline_date = @date, reviewed_at = SYSDATETIME()
            WHEN NOT MATCHED THEN INSERT (step_key, doc_key, baseline_hash, baseline_date) VALUES (@stepKey, @docKey, @hash, @date);
            """, new { stepKey, docKey, hash, date = baselineDate?.Date });

    /// <summary>有効な更新（手順ごとに最大 1 件）。</summary>
    public Dictionary<string, StepUpdateRecord> GetActiveUpdates() =>
        database.Query("SELECT * FROM dbo.t_step_update WHERE is_active = 1", Read)
            .GroupBy(u => u.StepKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.UpdateId).First(), StringComparer.OrdinalIgnoreCase);

    public List<StepUpdateRecord> GetHistory(string stepKey) =>
        database.Query("SELECT * FROM dbo.t_step_update WHERE step_key = @stepKey ORDER BY update_id DESC", Read, new { stepKey });

    /// <summary>新しい更新を有効にする（それまでの更新は無効にして履歴に残す）。</summary>
    public int Apply(StepUpdateRecord update)
    {
        return database.RunInTransaction((connection, transaction) =>
        {
            SqlDatabase.Execute(connection, transaction,
                "UPDATE dbo.t_step_update SET is_active = 0 WHERE step_key = @stepKey AND is_active = 1", new { stepKey = update.StepKey });
            return SqlDatabase.ExecuteScalar<int>(connection, transaction, """
                SET NOCOUNT ON;
                INSERT INTO dbo.t_step_update (step_key, mode, title, body, check_text, doc_key, doc_url, doc_date, note, is_active, created_at)
                VALUES (@stepKey, @mode, @title, @body, @check, @docKey, @docUrl, @docDate, @note, 1, @createdAt);
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """,
                new
                {
                    stepKey = update.StepKey, mode = update.Mode, title = Limit(update.Title, 200), body = update.Body,
                    check = Limit(update.Check, 2000), docKey = Limit(update.DocKey, 400), docUrl = Limit(update.DocUrl, 800),
                    docDate = update.DocDate?.Date, note = Limit(update.Note, 400),
                    createdAt = update.CreatedAt == default ? DateTime.Now : update.CreatedAt,
                });
        });
    }

    /// <summary>seed の本文に戻す（更新はすべて無効にして履歴に残す）。戻り値は無効にした件数。</summary>
    public int Revert(string stepKey) =>
        database.Execute("UPDATE dbo.t_step_update SET is_active = 0 WHERE step_key = @stepKey AND is_active = 1", new { stepKey });

    private static StepUpdateRecord Read(SqlDataReader r) => new()
    {
        UpdateId = SqlDatabase.GetInt32(r, "update_id"),
        StepKey = SqlDatabase.GetString(r, "step_key"),
        Mode = SqlDatabase.GetString(r, "mode"),
        Title = SqlDatabase.GetString(r, "title"),
        Body = SqlDatabase.GetString(r, "body"),
        Check = SqlDatabase.GetNullableString(r, "check_text"),
        DocKey = SqlDatabase.GetNullableString(r, "doc_key"),
        DocUrl = SqlDatabase.GetNullableString(r, "doc_url"),
        DocDate = r.IsDBNull(r.GetOrdinal("doc_date")) ? null : r.GetDateTime(r.GetOrdinal("doc_date")),
        Note = SqlDatabase.GetNullableString(r, "note"),
        IsActive = SqlDatabase.GetBoolean(r, "is_active"),
        CreatedAt = SqlDatabase.GetDateTime(r, "created_at"),
    };

    private static string? Limit(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];
}
