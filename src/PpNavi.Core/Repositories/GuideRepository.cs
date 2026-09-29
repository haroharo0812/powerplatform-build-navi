using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using PpNavi.Core.Data;
using PpNavi.Core.Models;

namespace PpNavi.Core.Repositories;

/// <summary>生成した構築手順書の保存・一覧・読み戻し。本文は JSON 1 列に丸ごと入れる。</summary>
public sealed class GuideRepository(SqlDatabase database)
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        // 日本語を \uXXXX にせず、そのまま保存する（DB で読める・容量も小さい）
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    public static string ToJson(GuideDocument guide) => JsonSerializer.Serialize(guide, JsonOptions);

    public static GuideDocument FromJson(string json) =>
        JsonSerializer.Deserialize<GuideDocument>(json, JsonOptions)
        ?? throw new InvalidOperationException("手順書の JSON を読み込めませんでした。");

    public int Save(GuideDocument guide)
    {
        var id = database.ExecuteScalar<int>("""
            SET NOCOUNT ON;
            INSERT INTO dbo.t_guide (title, mode, scenario_code, features, choices, spec_run_id, spec_as_of,
                                     chapter_count, step_count, warning_count, total_minutes, guide_json, created_at)
            VALUES (@title, @mode, @scenario, @features, @choices, @runId, @asOf,
                    @chapters, @steps, @warnings, @minutes, N'{}', @createdAt);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """,
            new
            {
                title = guide.Title.Length > 300 ? guide.Title[..300] : guide.Title,
                mode = guide.Mode,
                scenario = guide.ScenarioCode,
                features = Limit(string.Join(",", guide.Features.Select(f => f.Code)), 600),
                choices = Limit(string.Join(";", guide.Choices.Select(c => $"{c.Question}={c.Answer}")), 600),
                runId = guide.SpecRunId,
                asOf = guide.SpecAsOf,
                chapters = guide.Chapters.Count,
                steps = guide.StepCount,
                warnings = guide.Notices.Count + guide.DocProblemCount,
                minutes = guide.TotalMinutes,
                createdAt = guide.CreatedAt,
            });

        // 採番した ID を本文にも入れてから保存する
        guide.GuideId = id;
        database.Execute("UPDATE dbo.t_guide SET guide_json = @json WHERE guide_id = @id", new { id, json = ToJson(guide) });
        return id;
    }

    public List<GuideSummary> List(int limit = 500) =>
        database.Query("""
            SELECT TOP (@limit) guide_id, title, mode, scenario_code, chapter_count, step_count, warning_count,
                   total_minutes, spec_as_of, created_at
              FROM dbo.t_guide ORDER BY guide_id DESC
            """,
            r => new GuideSummary
            {
                GuideId = SqlDatabase.GetInt32(r, "guide_id"),
                Title = SqlDatabase.GetString(r, "title"),
                Mode = SqlDatabase.GetString(r, "mode"),
                ScenarioCode = SqlDatabase.GetNullableString(r, "scenario_code"),
                ChapterCount = SqlDatabase.GetInt32(r, "chapter_count"),
                StepCount = SqlDatabase.GetInt32(r, "step_count"),
                WarningCount = SqlDatabase.GetInt32(r, "warning_count"),
                TotalMinutes = SqlDatabase.GetInt32(r, "total_minutes"),
                SpecAsOf = r.IsDBNull(r.GetOrdinal("spec_as_of")) ? null : SqlDatabase.GetDateTime(r, "spec_as_of"),
                CreatedAt = SqlDatabase.GetDateTime(r, "created_at"),
            }, new { limit });

    public GuideDocument? Load(int guideId)
    {
        var json = database.ExecuteScalar<string>("SELECT guide_json FROM dbo.t_guide WHERE guide_id = @guideId", new { guideId });
        return json is null ? null : FromJson(json);
    }

    public bool Delete(int guideId) =>
        database.Execute("DELETE FROM dbo.t_guide WHERE guide_id = @guideId", new { guideId }) > 0;

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..max];
}
