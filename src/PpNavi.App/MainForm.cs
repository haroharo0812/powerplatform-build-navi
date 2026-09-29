using System.Drawing;
using System.Windows.Forms;
using PpNavi.App.Views;
using PpNavi.Core.Services;

namespace PpNavi.App;

/// <summary>
/// メイン画面。① 最新仕様の取込 → ②（機能群）/ ③（シナリオ）で選んで作成 → ④ 手順書を見る・保存 → ⑤ 最新仕様を調べる。
/// </summary>
internal sealed class MainForm : Form
{
    public const string AppTitle = "Power Platform 構築手順ナビ";

    private readonly AppServices _services;
    private readonly AppState _state = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Font = UiTheme.BaseFont, Padding = new Point(16, 6) };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _specLabel = new();
    private readonly ToolStripStatusLabel _connectionLabel = new();
    private readonly Label _headerSpec = new() { AutoSize = true, ForeColor = Color.FromArgb(201, 201, 232), Font = UiTheme.BaseFont, Margin = new Padding(0, 4, 0, 0) };

    public MainForm(AppServices services, int initialTab = 0)
    {
        _services = services;

        Text = AppTitle;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1150, 720);
        Size = new Size(1500, 960);
        Font = UiTheme.BaseFont;
        BackColor = UiTheme.Surface;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (Exception)
        {
            // アイコンが取れなくても動作に影響しない
        }

        AddTab("① 最新仕様の取込", new SpecUpdateView(services, _state));
        AddTab("② 機能群から選ぶ", new FeatureSelectView(services, _state));
        AddTab("③ シナリオから選ぶ", new ScenarioSelectView(services, _state));
        AddTab("④ 構築手順書", new GuideView(services, _state));
        AddTab("⑤ 最新仕様を調べる", new SpecBrowserView(services, _state));
        AddTab("⑥ シナリオ候補（公開情報）", new ScenarioCandidateView(services, _state));
        AddTab("⑦ 手順の内容更新", new StepContentView(services, _state));

        _status.Items.Add(_statusLabel);
        _status.Items.Add(_specLabel);
        _status.Items.Add(_connectionLabel);
        _connectionLabel.Text = "接続先: " + services.Database.DescribeTarget();
        _specLabel.BorderSides = ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Right;

        Controls.Add(_tabs);
        Controls.Add(BuildHeader());
        Controls.Add(_status);
        BuildMenu();

        _tabs.SelectedIndexChanged += (_, _) => ActivateCurrent();
        _state.GuideCreated += (_, _) => _tabs.SelectedIndex = 3;
        _state.TabRequested += (_, index) => _tabs.SelectedIndex = Math.Clamp(index, 0, _tabs.TabCount - 1);
        _state.ScenariosChanged += (_, _) => RefreshSpecLabel();
        _state.SpecUpdated += (_, _) => RefreshSpecLabel();
        FormClosing += OnFormClosing;
        Shown += (_, _) =>
        {
            _tabs.SelectedIndex = Math.Clamp(initialTab, 0, _tabs.TabCount - 1);
            ActivateCurrent();
        };
        RefreshSpecLabel();
        SetStatus("最初に ① で最新仕様を取り込み、② または ③ で作りたいものを選んでください。");
    }

    private Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = UiTheme.AccentDark, Padding = new Padding(16, 8, 16, 8) };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.AccentDark };
        flow.Controls.Add(new Label { Text = AppTitle + "　—　希望に応じた構築手順を示す", AutoSize = true, Font = UiTheme.TitleFont, ForeColor = Color.White });
        flow.Controls.Add(_headerSpec);
        header.Controls.Add(flow);
        return header;
    }

    private void BuildMenu()
    {
        var menu = new MenuStrip { Font = UiTheme.BaseFont };
        var file = new ToolStripMenuItem("ファイル(&F)");
        file.DropDownItems.Add("終了(&X)", null, (_, _) => Close());

        var tools = new ToolStripMenuItem("ツール(&T)");
        tools.DropDownItems.Add("手順テンプレートを seed から読み直す(&R)", null, (_, _) => ReloadSeed());
        tools.DropDownItems.Add("接続情報(&D)", null, (_, _) =>
            MessageBox.Show(this,
                "接続文字列:" + Environment.NewLine + _services.Config.ConnectionString + Environment.NewLine + Environment.NewLine
                + "設定の読み込み元:" + Environment.NewLine + _services.Config.SourceDescription + Environment.NewLine + Environment.NewLine
                + "手順テンプレート（seed）:" + Environment.NewLine + _services.SeedDirectory,
                "接続情報", MessageBoxButtons.OK, MessageBoxIcon.Information));

        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add("使い方(&U)", null, (_, _) => MessageBox.Show(this, Usage, "使い方", MessageBoxButtons.OK, MessageBoxIcon.Information));
        help.DropDownItems.Add("バージョン情報(&A)", null, (_, _) =>
            MessageBox.Show(this,
                AppTitle + Environment.NewLine
                + "Power Platform（Power Apps / Power Automate / Dynamics 365 / SharePoint リスト ほか）の" + Environment.NewLine
                + "最新の公式仕様を取り込み、希望に応じた構築手順書を作ります。" + Environment.NewLine + Environment.NewLine
                + "C# / .NET 10 / Windows フォーム / SQL Server 2022 Express" + Environment.NewLine
                + "マスタ: " + _services.Master.Describe(),
                "バージョン情報", MessageBoxButtons.OK, MessageBoxIcon.Information));

        menu.Items.Add(file);
        menu.Items.Add(tools);
        menu.Items.Add(help);
        MainMenuStrip = menu;
        Controls.Add(menu);
    }

    private const string Usage = """
        ① 最新仕様の取込
           ［最新仕様をダウンロードして構築］を押すと、Microsoft Learn の目次・手順ページとリリース計画を取得して内部に構築します。
           時間がかかるため自動では実行しません（通常 1〜2 分）。定期的に取り直してください。

        ② 機能群から選ぶ
           Power Apps・Power Automate・Dynamics 365・SharePoint リストなどにチェックを入れ、希望を選んで［構築手順を作成］。

        ③ シナリオから選ぶ
           「経費精算の申請・承認」などの業務シナリオを選ぶと、機能群と希望の初期値が入ります。希望は変更できます。

        ④ 構築手順書
           作った手順書を表示・保存（HTML / Markdown / テキスト）します。
           各手順には公式ドキュメントのリンク・最終更新日・公式手順の抜粋が付き、最新の目次から消えたページには警告が出ます。

        ⑤ 最新仕様を調べる
           内部に構築した公式ドキュメントの目次とリリース計画を検索します。

        ⑥ シナリオ候補（公開情報）
           Microsoft 公式の公開シナリオ集（アーキテクチャ センター・ケース スタディ）やキーワード検索、URL 指定で
           シナリオの候補を集めます。必要な候補だけを選んで［シナリオとして追加］すると ③ で使えます。
           候補と追加したシナリオには出典 URL が記録され、手順書にも出典として載ります。

        ⑦ 手順の内容更新
           ［MS Learn から最新を取得して差分を確認］で、手順が参照する公式ページを取り直し、前回確認した内容と比べます。
           公式が更新された手順は、公式の最新手順を追記・置き換え（手で編集も可）して本文を更新できます。
           更新は SQL Server に履歴として残り、seed の本文に戻せます。JSON への書き出し・読み込みもできます。
        """;

    private void AddTab(string title, ViewBase view)
    {
        var page = new TabPage(title) { BackColor = UiTheme.Surface };
        view.StatusChanged += (_, message) => SetStatus(message);
        page.Controls.Add(view);
        _tabs.TabPages.Add(page);
    }

    private void ActivateCurrent()
    {
        if (_tabs.SelectedTab?.Controls.Count > 0 && _tabs.SelectedTab.Controls[0] is ViewBase view)
        {
            try
            {
                view.OnActivated();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void RefreshSpecLabel()
    {
        try
        {
            var latest = _services.Specs.GetLatestCompletedRun();
            var (pages, _, releases, _) = _services.Specs.GetTotals();
            var text = latest is null
                ? "内部の最新仕様: 未取得（① で取り込んでください）"
                : $"内部の最新仕様: {latest.FinishedAt ?? latest.StartedAt:yyyy-MM-dd HH:mm} 取得（公式ページ {pages:N0}・リリース計画 {releases:N0}）";
            _specLabel.Text = text;
            _headerSpec.Text = text + "　／　" + _services.Master.Describe();
        }
        catch (Exception ex)
        {
            _specLabel.Text = "最新仕様の状態を読めません: " + ex.Message;
        }
    }

    private void ReloadSeed()
    {
        try
        {
            var result = _services.SyncMaster(force: true);
            MessageBox.Show(this, "手順テンプレートを読み直しました。" + Environment.NewLine + result.Summary
                                  + Environment.NewLine + Environment.NewLine + "②③ の画面はアプリを再起動すると最新の内容になります。",
                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "手順テンプレートの読み直しに失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_state.SpecUpdateRunning
            && MessageBox.Show(this, "最新仕様の取込を実行中です。終了すると取込は中断されます。終了しますか？", AppTitle,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            e.Cancel = true;
        }
    }

    private void SetStatus(string message) => _statusLabel.Text = message;
}
