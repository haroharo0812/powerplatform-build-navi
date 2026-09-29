using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using PpNavi.Core.Data;

namespace PpNavi.Tests;

/// <summary>
/// テスト専用のデータベース（PpBuildNaviDb_Test）を db/01_schema.sql から作る。
/// 本番の PpBuildNaviDb には触らない。
/// </summary>
public sealed partial class DatabaseFixture
{
    public const string DatabaseName = "PpBuildNaviDb_Test";
    private const string Server = @".\SQLEXPRESS";

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();

    public DatabaseFixture()
    {
        var master = $"Server={Server};Database=master;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False;";
        var script = File.ReadAllText(TestPaths.SchemaScript).Replace("PpBuildNaviDb", DatabaseName);
        using (var connection = new SqlConnection(master))
        {
            connection.Open();
            foreach (var batch in BatchSeparator().Split(script).Where(b => b.Trim().Length > 0))
            {
                using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
                command.ExecuteNonQuery();
            }
        }

        ConnectionString = $"Server={Server};Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False;Application Name=PpNaviTests;";
        Database = new SqlDatabase(ConnectionString);
    }

    public string ConnectionString { get; }
    public SqlDatabase Database { get; }

    /// <summary>全表を空にする（テストごとに独立させる）。</summary>
    public void Reset()
    {
        Database.Execute("""
            DELETE FROM dbo.t_guide;
            DELETE FROM dbo.t_step_update;
            DELETE FROM dbo.t_step_review;
            DELETE FROM dbo.u_scenario;
            DELETE FROM dbo.t_scenario_candidate;
            DELETE FROM dbo.m_case_source;
            DELETE FROM dbo.t_learn_module;
            DELETE FROM dbo.t_release_feature;
            DELETE FROM dbo.t_doc_step;
            DELETE FROM dbo.t_doc_heading;
            DELETE FROM dbo.t_doc_page;
            DELETE FROM dbo.t_spec_run_log;
            DELETE FROM dbo.t_spec_run;
            DELETE FROM dbo.m_scenario_step;
            DELETE FROM dbo.m_scenario;
            DELETE FROM dbo.m_step;
            DELETE FROM dbo.m_rule;
            DELETE FROM dbo.m_choice;
            DELETE FROM dbo.m_question;
            DELETE FROM dbo.m_spec_source;
            DELETE FROM dbo.m_feature;
            DELETE FROM dbo.m_seed_info;
            """);
    }
}

[CollectionDefinition("db")]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>;
