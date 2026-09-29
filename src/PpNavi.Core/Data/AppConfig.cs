using System.Text.Json;

namespace PpNavi.Core.Data;

/// <summary>
/// 接続文字列の読み込み。
/// 探索順は 環境変数 PPNAVI_CONNECTION → 実行フォルダーの appsettings.json → 既定値。
/// 「設定はコードに埋めない」ための入口をここ 1 か所にまとめている。
/// </summary>
public sealed class AppConfig
{
    public const string EnvironmentVariableName = "PPNAVI_CONNECTION";

    public const string DefaultConnectionString =
        @"Server=.\SQLEXPRESS;Database=PpBuildNaviDb;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False;Application Name=PpBuildNavi;";

    public string ConnectionString { get; init; } = DefaultConnectionString;

    /// <summary>どこから読んだか（診断表示用）。</summary>
    public string SourceDescription { get; init; } = "既定値";

    public static AppConfig Load(string? baseDirectory = null)
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariableName);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return new AppConfig
            {
                ConnectionString = fromEnvironment,
                SourceDescription = $"環境変数 {EnvironmentVariableName}",
            };
        }

        var directory = baseDirectory ?? AppContext.BaseDirectory;
        var path = Path.Combine(directory, "appsettings.json");
        if (!File.Exists(path))
        {
            return new AppConfig();
        }

        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });

            var connection = DefaultConnectionString;
            if (document.RootElement.TryGetProperty("ConnectionStrings", out var section)
                && section.TryGetProperty("PpBuildNavi", out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    connection = text!;
                }
            }

            return new AppConfig
            {
                ConnectionString = connection,
                SourceDescription = path,
            };
        }
        catch (Exception ex)
        {
            return new AppConfig
            {
                SourceDescription = $"既定値（{Path.GetFileName(path)} の読み込みに失敗: {ex.Message}）",
            };
        }
    }
}
