using System.Windows.Forms;
using PpNavi.Core.Services;

namespace PpNavi.App.Views;

/// <summary>画面間で共有する状態と通知。</summary>
internal sealed class AppState
{
    /// <summary>最新仕様の取込が終わった。</summary>
    public event EventHandler? SpecUpdated;

    /// <summary>手順書が作られた（引数は ID）。一覧の更新と ④ タブへの切り替えに使う。</summary>
    public event EventHandler<int>? GuideCreated;

    /// <summary>候補からシナリオが追加・削除された（③ の一覧を読み直す）。</summary>
    public event EventHandler? ScenariosChanged;

    /// <summary>別のタブを開いてほしい（引数はタブの番号、0 始まり）。</summary>
    public event EventHandler<int>? TabRequested;

    /// <summary>取込を実行中か（画面を閉じるときの確認に使う）。</summary>
    public bool SpecUpdateRunning { get; set; }

    public void NotifyScenariosChanged() => ScenariosChanged?.Invoke(this, EventArgs.Empty);

    public void RequestTab(int index) => TabRequested?.Invoke(this, index);

    public void NotifySpecUpdated() => SpecUpdated?.Invoke(this, EventArgs.Empty);

    public void NotifyGuideCreated(int guideId) => GuideCreated?.Invoke(this, guideId);
}

/// <summary>各タブの共通処理。</summary>
internal abstract class ViewBase : UserControl
{
    protected ViewBase(AppServices services, AppState state)
    {
        Services = services;
        State = state;
        Dock = DockStyle.Fill;
        Padding = new Padding(12);
        BackColor = UiTheme.Surface;
        Font = UiTheme.BaseFont;
    }

    protected AppServices Services { get; }
    protected AppState State { get; }

    /// <summary>ステータスバーへ出す文字列。</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>タブが表示されたときに呼ばれる。</summary>
    public virtual void OnActivated()
    {
    }

    protected void SetStatus(string message) => StatusChanged?.Invoke(this, message);

    protected void ShowError(string title, Exception ex)
    {
        SetStatus($"エラー: {ex.Message}");
        MessageBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    /// <summary>画面上部の見出しと説明。</summary>
    protected static FlowLayoutPanel HeaderPanel(string title, string caption)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            Padding = new Padding(0, 0, 0, 6),
        };
        panel.Controls.Add(UiTheme.Heading(title));
        panel.Controls.Add(UiTheme.Caption(caption, 1300));
        return panel;
    }
}
