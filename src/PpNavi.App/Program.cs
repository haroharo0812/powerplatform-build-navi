using System.Windows.Forms;
using PpNavi.Core.Data;
using PpNavi.Core.Services;

namespace PpNavi.App;

/// <summary>
/// アプリの入口。設定を読み、DB に繋がることを確かめ、手順テンプレート（seed）を DB に同期してからメイン画面を開く。
/// 最新仕様のダウンロードは時間がかかるため、ここでは行わない（① の画面のボタンで行う）。
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // ApplicationConfiguration.Initialize() 相当を直接呼ぶ（ソース ジェネレーターの型に依存しない）
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetDefaultFont(new System.Drawing.Font("Yu Gothic UI", 9F));

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowFatal(e.ExceptionObject as Exception);

        var config = AppConfig.Load();
        var services = new AppServices(config);

        if (!services.Database.TryConnect(out var message))
        {
            MessageBox.Show(
                "データベースに接続できません。" + Environment.NewLine + Environment.NewLine
                + message + Environment.NewLine + Environment.NewLine
                + "接続先: " + config.ConnectionString + Environment.NewLine
                + "設定元: " + config.SourceDescription + Environment.NewLine + Environment.NewLine
                + "build\\setup-database.ps1 を実行して、データベースを作成してください。",
                MainForm.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (!services.Database.TableExists("m_feature"))
        {
            MessageBox.Show("データベースに表がありません。build\\setup-database.ps1 を実行してください。",
                MainForm.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        try
        {
            services.SyncMaster();
            services.Specs.CloseStaleRuns();
        }
        catch (Exception ex)
        {
            MessageBox.Show("手順テンプレート（seed フォルダー）を読み込めません。" + Environment.NewLine + Environment.NewLine + ex.Message,
                MainForm.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // --tab N で、起動直後に開くタブを指定できる（画面の撮影・案内用）
        var initialTab = 0;
        var index = Array.FindIndex(args, a => string.Equals(a, "--tab", StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var tab))
        {
            initialTab = tab - 1;
        }

        Application.Run(new MainForm(services, initialTab));
    }

    private static void ShowFatal(Exception? ex)
    {
        if (ex is null)
        {
            return;
        }

        MessageBox.Show("予期しないエラーが発生しました。" + Environment.NewLine + Environment.NewLine + ex.Message,
            MainForm.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
