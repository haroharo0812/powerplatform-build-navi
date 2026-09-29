using System.Windows.Forms;

namespace PpNavi.App.Controls;

/// <summary>
/// 手順書 HTML の表示欄（WebBrowser）。
/// ページ内リンク（目次 → 章）はそのまま動かし、外部リンクは既定のブラウザーで開く。
/// </summary>
internal sealed class GuideBrowser : UserControl
{
    private readonly WebBrowser _browser = new()
    {
        Dock = DockStyle.Fill,
        ScriptErrorsSuppressed = true,
        AllowWebBrowserDrop = false,
        IsWebBrowserContextMenuEnabled = true,
        WebBrowserShortcutsEnabled = true,
    };

    private readonly Label _empty = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
        ForeColor = UiTheme.Muted,
        Font = UiTheme.SubHeadingFont,
        Text = "左の一覧から手順書を選んでください。",
    };

    public GuideBrowser()
    {
        Controls.Add(_browser);
        Controls.Add(_empty);
        _browser.Visible = false;
        _browser.Navigating += OnNavigating;
        _browser.NewWindow += OnNewWindow;
    }

    public void ShowHtml(string html)
    {
        _empty.Visible = false;
        _browser.Visible = true;
        _browser.DocumentText = html;
    }

    public void ShowMessage(string message)
    {
        _browser.Visible = false;
        _empty.Visible = true;
        _empty.Text = message;
    }

    private static void OnNavigating(object? sender, WebBrowserNavigatingEventArgs e)
    {
        var url = e.Url?.ToString() ?? "";
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            e.Cancel = true;
            UiTheme.OpenUrl(url);
        }
    }

    /// <summary>target="_blank" のリンクは IE の新しいウィンドウではなく既定のブラウザーで開く。</summary>
    private void OnNewWindow(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        var href = _browser.Document?.ActiveElement?.GetAttribute("href");
        UiTheme.OpenUrl(href);
    }
}
