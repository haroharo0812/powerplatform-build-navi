using Microsoft.Data.SqlClient;
using PpNavi.Core.Data;
using PpNavi.Core.Models;
using PpNavi.Core.Seed;

namespace PpNavi.Core.Repositories;

/// <summary>
/// マスタ（機能群・質問・手順テンプレート・シナリオ）の読み書き。
/// マスタの正は seed フォルダーのテキストで、DB はその写し。内容が変わったときだけ全件入れ替える。
/// 生成済みの手順書（t_guide）は JSON で自己完結しているため、マスタを入れ替えても壊れない。
/// </summary>
public sealed class MasterRepository(SqlDatabase database)
{
    public const string SeedKey = "master";

    public string? GetSeedHash() =>
        database.ExecuteScalar<string>("SELECT seed_hash FROM dbo.m_seed_info WHERE seed_key = @key", new { key = SeedKey });

    public DateTime? GetSeedLoadedAt() =>
        database.ExecuteScalar<DateTime?>("SELECT loaded_at FROM dbo.m_seed_info WHERE seed_key = @key", new { key = SeedKey });

    /// <summary>マスタを全件入れ替える（1 トランザクション）。</summary>
    public void Replace(MasterData master, string hash)
    {
        database.RunInTransaction((connection, transaction) =>
        {
            foreach (var table in new[] { "m_scenario_step", "m_scenario", "m_step", "m_rule", "m_choice", "m_question", "m_spec_source", "m_case_source", "m_feature" })
            {
                SqlDatabase.Execute(connection, transaction, $"DELETE FROM dbo.{table}");
            }

            foreach (var f in master.Features)
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_feature (feature_code, brand, name, summary, license_note, release_products, catalog_product,
                                               whats_new_doc, requires, selectable, is_premium, sort_no, keywords)
                    VALUES (@code, @brand, @name, @summary, @license, @release, @catalog, @whatsnew, @requires, @selectable, @premium, @sort, @keywords)
                    """,
                    new
                    {
                        code = f.Code, brand = f.Brand, name = f.Name, summary = f.Summary, license = f.LicenseNote,
                        release = f.ReleaseProducts.Count == 0 ? null : string.Join("|", f.ReleaseProducts),
                        catalog = f.CatalogProduct, whatsnew = f.WhatsNewDoc,
                        requires = f.Requires.Count == 0 ? null : string.Join(",", f.Requires),
                        selectable = f.Selectable, premium = f.IsPremium, sort = f.SortNo,
                        keywords = f.Keywords.Count == 0 ? null : string.Join(",", f.Keywords),
                    });
            }

            foreach (var c in master.CaseSources)
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_case_source (source_code, name, toc_path, include, sort_no)
                    VALUES (@code, @name, @toc, @include, @sort)
                    """,
                    new { code = c.Code, name = c.Name, toc = c.TocPath, include = string.Join(",", c.Include), sort = c.SortNo });
            }

            foreach (var s in master.Sources)
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_spec_source (source_code, feature_code, name, toc_path, sort_no)
                    VALUES (@code, @feature, @name, @toc, @sort)
                    """,
                    new { code = s.Code, feature = s.FeatureCode, name = s.Name, toc = s.TocPath, sort = s.SortNo });
            }

            foreach (var q in master.Questions)
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_question (question_code, text, help, sort_no) VALUES (@code, @text, @help, @sort)
                    """,
                    new { code = q.Code, text = q.Text, help = q.Help, sort = q.SortNo });
                foreach (var c in q.Choices)
                {
                    SqlDatabase.Execute(connection, transaction, """
                        INSERT INTO dbo.m_choice (question_code, choice_code, text, is_default, adds_feature, is_premium, sort_no)
                        VALUES (@question, @code, @text, @isDefault, @adds, @premium, @sort)
                        """,
                        new
                        {
                            question = q.Code, code = c.Code, text = c.Text, isDefault = c.IsDefault,
                            adds = c.AddsFeatures.Count == 0 ? null : string.Join(",", c.AddsFeatures),
                            premium = c.IsPremium, sort = c.SortNo,
                        });
                }
            }

            foreach (var r in master.Rules)
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_rule (rule_key, level, when_expr, message, sort_no) VALUES (@key, @level, @when, @message, @sort)
                    """,
                    new { key = r.Key, level = r.Level, when = r.When, message = r.Message, sort = r.SortNo });
            }

            foreach (var s in master.Steps)
            {
                InsertStep(connection, transaction, "m_step", s);
            }

            // 候補から追加したシナリオは u_scenario にあり、seed の入れ替えでは触らない
            foreach (var sc in master.Scenarios.Where(s => !s.IsCustom))
            {
                SqlDatabase.Execute(connection, transaction, """
                    INSERT INTO dbo.m_scenario (scenario_code, category, name, summary, effect, features, presets, sort_no)
                    VALUES (@code, @category, @name, @summary, @effect, @features, @presets, @sort)
                    """,
                    new
                    {
                        code = sc.Code, category = sc.Category, name = sc.Name, summary = sc.Summary, effect = sc.Effect,
                        features = string.Join(",", sc.Features),
                        presets = sc.Presets.Count == 0 ? null : SeedLoader.FormatPresets(sc.Presets),
                        sort = sc.SortNo,
                    });
            }

            foreach (var s in master.ScenarioSteps)
            {
                InsertStep(connection, transaction, "m_scenario_step", s);
            }

            SqlDatabase.Execute(connection, transaction, """
                MERGE dbo.m_seed_info AS t
                USING (SELECT @key AS seed_key) AS s ON t.seed_key = s.seed_key
                WHEN MATCHED THEN UPDATE SET seed_hash = @hash, summary = @summary, loaded_at = SYSDATETIME()
                WHEN NOT MATCHED THEN INSERT (seed_key, seed_hash, summary) VALUES (@key, @hash, @summary);
                """,
                new { key = SeedKey, hash, summary = HtmlLimit(master.Describe(), 400) });
            return 0;
        });
    }

    private static string HtmlLimit(string text, int max) => text.Length <= max ? text : text[..max];

    private static void InsertStep(SqlConnection connection, SqlTransaction transaction, string table, StepTemplate s)
    {
        var scenarioColumn = table == "m_scenario_step" ? "scenario_code, " : "";
        var scenarioValue = table == "m_scenario_step" ? "@scenario, " : "";
        SqlDatabase.Execute(connection, transaction, $"""
            INSERT INTO dbo.{table} (step_key, {scenarioColumn}feature_code, phase, sort_no, title, when_expr, doc_ref, minutes, body, check_text)
            VALUES (@key, {scenarioValue}@feature, @phase, @sort, @title, @when, @doc, @minutes, @body, @check)
            """,
            new
            {
                key = s.Key, scenario = s.ScenarioCode, feature = s.FeatureCode, phase = (byte)s.Phase, sort = s.SortNo,
                title = s.Title, when = s.When, doc = s.DocRef, minutes = s.Minutes, body = s.Body, check = s.Check,
            });
    }

    /// <summary>DB からマスタを読み戻す。</summary>
    public MasterData Load()
    {
        var master = new MasterData();
        using var connection = database.OpenConnection();

        master.Features.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_feature ORDER BY sort_no, feature_code",
            r => new FeatureDef
            {
                Code = SqlDatabase.GetString(r, "feature_code"),
                Brand = SqlDatabase.GetString(r, "brand"),
                Name = SqlDatabase.GetString(r, "name"),
                Summary = SqlDatabase.GetString(r, "summary"),
                LicenseNote = SqlDatabase.GetNullableString(r, "license_note"),
                ReleaseProducts = SeedLoader.SplitList(SqlDatabase.GetNullableString(r, "release_products"), '|'),
                CatalogProduct = SqlDatabase.GetNullableString(r, "catalog_product"),
                WhatsNewDoc = SqlDatabase.GetNullableString(r, "whats_new_doc"),
                Requires = SeedLoader.SplitList(SqlDatabase.GetNullableString(r, "requires"), ','),
                Selectable = SqlDatabase.GetBoolean(r, "selectable"),
                IsPremium = SqlDatabase.GetBoolean(r, "is_premium"),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
                Keywords = SeedLoader.SplitList(SqlDatabase.GetNullableString(r, "keywords"), ','),
            }));

        master.CaseSources.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_case_source ORDER BY sort_no, source_code",
            r => new CaseSource
            {
                Code = SqlDatabase.GetString(r, "source_code"),
                Name = SqlDatabase.GetString(r, "name"),
                TocPath = SqlDatabase.GetString(r, "toc_path"),
                Include = SeedLoader.SplitList(SqlDatabase.GetString(r, "include"), ','),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            }));

        master.Sources.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_spec_source ORDER BY sort_no, source_code",
            r => new SpecSource
            {
                Code = SqlDatabase.GetString(r, "source_code"),
                FeatureCode = SqlDatabase.GetNullableString(r, "feature_code"),
                Name = SqlDatabase.GetString(r, "name"),
                TocPath = SqlDatabase.GetString(r, "toc_path"),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            }));

        master.Questions.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_question ORDER BY sort_no, question_code",
            r => new QuestionDef
            {
                Code = SqlDatabase.GetString(r, "question_code"),
                Text = SqlDatabase.GetString(r, "text"),
                Help = SqlDatabase.GetNullableString(r, "help"),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            }));

        var choices = SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_choice ORDER BY question_code, sort_no",
            r => new ChoiceDef
            {
                QuestionCode = SqlDatabase.GetString(r, "question_code"),
                Code = SqlDatabase.GetString(r, "choice_code"),
                Text = SqlDatabase.GetString(r, "text"),
                IsDefault = SqlDatabase.GetBoolean(r, "is_default"),
                AddsFeatures = SeedLoader.SplitList(SqlDatabase.GetNullableString(r, "adds_feature"), ','),
                IsPremium = SqlDatabase.GetBoolean(r, "is_premium"),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            });
        foreach (var choice in choices)
        {
            master.FindQuestion(choice.QuestionCode)?.Choices.Add(choice);
        }

        master.Rules.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_rule ORDER BY sort_no",
            r => new RuleDef
            {
                Key = SqlDatabase.GetString(r, "rule_key"),
                Level = SqlDatabase.GetString(r, "level"),
                When = SqlDatabase.GetString(r, "when_expr"),
                Message = SqlDatabase.GetString(r, "message"),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            }));

        master.Steps.AddRange(SqlDatabase.Query(connection, null,
            "SELECT *, CAST(NULL AS varchar(40)) AS scenario_code FROM dbo.m_step ORDER BY feature_code, phase, sort_no",
            ReadStep));

        master.Scenarios.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_scenario ORDER BY sort_no, scenario_code",
            r => new ScenarioDef
            {
                Code = SqlDatabase.GetString(r, "scenario_code"),
                Category = SqlDatabase.GetString(r, "category"),
                Name = SqlDatabase.GetString(r, "name"),
                Summary = SqlDatabase.GetString(r, "summary"),
                Effect = SqlDatabase.GetNullableString(r, "effect"),
                Features = SeedLoader.SplitList(SqlDatabase.GetString(r, "features"), ','),
                Presets = SeedLoader.ParsePresets(SqlDatabase.GetNullableString(r, "presets")),
                SortNo = SqlDatabase.GetInt32(r, "sort_no"),
            }));

        master.ScenarioSteps.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.m_scenario_step ORDER BY scenario_code, phase, sort_no",
            ReadStep));

        // 利用者が公開情報の候補から追加したシナリオ（seed の後ろに並べる）
        master.Scenarios.AddRange(SqlDatabase.Query(connection, null,
            "SELECT * FROM dbo.u_scenario ORDER BY scenario_code",
            r => new ScenarioDef
            {
                Code = SqlDatabase.GetString(r, "scenario_code"),
                Category = SqlDatabase.GetString(r, "category"),
                Name = SqlDatabase.GetString(r, "name"),
                Summary = SqlDatabase.GetString(r, "summary"),
                Effect = SqlDatabase.GetNullableString(r, "effect"),
                Features = SeedLoader.SplitList(SqlDatabase.GetString(r, "features"), ','),
                Presets = SeedLoader.ParsePresets(SqlDatabase.GetNullableString(r, "presets")),
                SortNo = 10000,
                IsCustom = true,
                SourceUrl = SqlDatabase.GetString(r, "source_url"),
                SourceTitle = SqlDatabase.GetString(r, "source_title"),
                SourceName = SqlDatabase.GetNullableString(r, "source_name"),
                SourceDate = r.IsDBNull(r.GetOrdinal("source_date")) ? null : r.GetDateTime(r.GetOrdinal("source_date")),
                AddedAt = SqlDatabase.GetDateTime(r, "created_at"),
            }));

        return master;
    }

    private static StepTemplate ReadStep(SqlDataReader r) => new()
    {
        Key = SqlDatabase.GetString(r, "step_key"),
        FeatureCode = SqlDatabase.GetString(r, "feature_code"),
        ScenarioCode = SqlDatabase.GetNullableString(r, "scenario_code"),
        Phase = (StepPhase)r.GetByte(r.GetOrdinal("phase")),
        SortNo = SqlDatabase.GetInt32(r, "sort_no"),
        Title = SqlDatabase.GetString(r, "title"),
        When = SqlDatabase.GetNullableString(r, "when_expr"),
        DocRef = SqlDatabase.GetNullableString(r, "doc_ref"),
        Minutes = SqlDatabase.GetInt32(r, "minutes"),
        Body = SqlDatabase.GetString(r, "body"),
        Check = SqlDatabase.GetNullableString(r, "check_text"),
    };
}
