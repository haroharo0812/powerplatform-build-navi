using System.Data;
using Microsoft.Data.SqlClient;

namespace PpNavi.Core.Data;

/// <summary>
/// SQL Server への薄いアクセス層。
/// SQL は呼び出し側に書き、値は必ず名前付きパラメーターで渡す（SQL インジェクション対策）。
/// ADO.NET の定型処理（接続を開く・コマンドを作る・閉じる）をここに閉じ込める。
/// </summary>
public sealed class SqlDatabase
{
    public SqlDatabase(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("接続文字列が指定されていません。", nameof(connectionString));
        }

        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    /// <summary>接続先の表示用文字列。</summary>
    public string DescribeTarget()
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString);
        return $"{builder.DataSource} / {builder.InitialCatalog}";
    }

    public SqlConnection OpenConnection()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }

    /// <summary>接続できるかを確かめる。失敗したら理由を message に入れて false を返す。</summary>
    public bool TryConnect(out string message)
    {
        try
        {
            using var connection = OpenConnection();
            using var command = new SqlCommand("SELECT 1", connection);
            command.ExecuteScalar();
            message = $"接続成功: {DescribeTarget()}";
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    public List<T> Query<T>(string sql, Func<SqlDataReader, T> map, object? parameters = null)
    {
        using var connection = OpenConnection();
        return Query(connection, null, sql, map, parameters);
    }

    public static List<T> Query<T>(SqlConnection connection, SqlTransaction? transaction, string sql,
        Func<SqlDataReader, T> map, object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read())
        {
            list.Add(map(reader));
        }

        return list;
    }

    public T? QuerySingle<T>(string sql, Func<SqlDataReader, T> map, object? parameters = null) where T : class
        => Query(sql, map, parameters).FirstOrDefault();

    public int Execute(string sql, object? parameters = null)
    {
        using var connection = OpenConnection();
        using var command = CreateCommand(connection, null, sql, parameters);
        return command.ExecuteNonQuery();
    }

    public static int Execute(SqlConnection connection, SqlTransaction? transaction, string sql,
        object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        return command.ExecuteNonQuery();
    }

    public T? ExecuteScalar<T>(string sql, object? parameters = null)
    {
        using var connection = OpenConnection();
        return ExecuteScalar<T>(connection, null, sql, parameters);
    }

    public static T? ExecuteScalar<T>(SqlConnection connection, SqlTransaction? transaction, string sql,
        object? parameters = null)
    {
        using var command = CreateCommand(connection, transaction, sql, parameters);
        var value = command.ExecuteScalar();
        if (value is null or DBNull)
        {
            return default;
        }

        // int? のような Nullable<T> を指定されたときは、基になる型へ変換する
        var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(value, targetType);
    }

    /// <summary>複数の更新をまとめて実行する。途中で例外が起きたら全部取り消す。</summary>
    public T RunInTransaction<T>(Func<SqlConnection, SqlTransaction, T> action)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var result = action(connection, transaction);
            transaction.Commit();
            return result;
        }
        catch
        {
            try
            {
                transaction.Rollback();
            }
            catch (Exception)
            {
                // ロールバック自体が失敗しても、元の例外を伝えることを優先する
            }

            throw;
        }
    }

    /// <summary>データベースとテーブルができているかを確認する。</summary>
    public bool TableExists(string tableName) =>
        ExecuteScalar<int>("SELECT CASE WHEN OBJECT_ID(@name) IS NULL THEN 0 ELSE 1 END",
            new { name = "dbo." + tableName }) == 1;

    internal static SqlCommand CreateCommand(SqlConnection connection, SqlTransaction? transaction, string sql,
        object? parameters)
    {
        var command = new SqlCommand(sql, connection);
        if (transaction is not null)
        {
            command.Transaction = transaction;
        }

        if (parameters is null)
        {
            return command;
        }

        // 匿名型（new { id = 1 }）のプロパティを、そのまま @id として渡す
        foreach (var property in parameters.GetType().GetProperties())
        {
            var value = property.GetValue(parameters);
            command.Parameters.AddWithValue("@" + property.Name, value ?? DBNull.Value);
        }

        return command;
    }

    /// <summary>reader から安全に値を取り出すための小さな道具。</summary>
    public static string GetString(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? string.Empty : reader.GetString(index);
    }

    public static string? GetNullableString(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? null : reader.GetString(index);
    }

    public static int GetInt32(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? 0 : reader.GetInt32(index);
    }

    public static int? GetNullableInt32(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? null : reader.GetInt32(index);
    }

    public static long GetInt64(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? 0L : reader.GetInt64(index);
    }

    public static bool GetBoolean(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return !reader.IsDBNull(index) && reader.GetBoolean(index);
    }

    public static DateTime GetDateTime(SqlDataReader reader, string column)
    {
        var index = reader.GetOrdinal(column);
        return reader.IsDBNull(index) ? default : reader.GetDateTime(index);
    }
}
