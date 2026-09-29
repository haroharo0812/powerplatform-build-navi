using System.Text;
using System.Windows.Forms;
using PpNavi.App.Controls;
using PpNavi.Core.Export;
using PpNavi.Core.Models;
using PpNavi.Core.Services;

namespace PpNavi.App.Views;

/// <summary>④ 構築手順書。作った手順書の一覧・表示・書き出し（HTML / Markdown / テキスト）。</summary>
internal sealed class GuideView : ViewBase
{
    private readonly DataGridView _grid = UiTheme.Grid();
    private readonly GuideBrowser _browser = new() { Dock = DockStyle.Fill };
    private readonly Button _saveHtml = UiTheme.SecondaryButton("HTML で保存", 110);
    private readonly Button _saveMd = UiTheme.SecondaryButton("Markdown で保存", 130);
    private readonly Button _saveText = UiTheme.SecondaryButton("テキストで保存", 120);
    private readonly Button _open = UiTheme.SecondaryButton("ブラウザーで開く", 130);
    private readonly Button _delete = UiTheme.SecondaryButton("削除", 70);
    private readonly Label _info = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(10, 12, 0, 0) };
    private GuideDocument? _current;
    private int? _pendingSelect;

    public GuideView(AppServices services, AppState state) : base(services, state)
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        UiTheme.ApplySplitRatio(split, 0.30, 280);

        UiTheme.AddColumn(_grid, "#", nameof(GuideSummary.GuideId), 40, rightAligned: true);
        UiTheme.AddColumn(_grid, "作成日時", nameof(GuideSummary.CreatedAt), 115).DefaultCellStyle.Format = "MM-dd HH:mm";
        UiTheme.AddColumn(_grid, "表題", nameof(GuideSummary.Title), 200, fillWeight: 100);
        UiTheme.AddColumn(_grid, "選び方", nameof(GuideSummary.ModeText), 70);
        UiTheme.AddColumn(_grid, "手順", nameof(GuideSummary.StepCount), 50, rightAligned: true);
        UiTheme.AddColumn(_grid, "注意", nameof(GuideSummary.WarningCount), 50, rightAligned: true);
        split.Panel1.Controls.Add(_grid);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 4) };
        toolbar.Controls.AddRange([_saveHtml, _saveMd, _saveText, _open, _delete, _info]);
        split.Panel2.Controls.Add(_browser);
        split.Panel2.Controls.Add(toolbar);
        split.Panel2.Padding = new Padding(8, 0, 0, 0);

        Controls.Add(split);
        Controls.Add(HeaderPanel("④ 構築手順書",
            "②③ で作った手順書の一覧です。選ぶと右に表示します。公式ドキュメントのリンクは既定のブラウザーで開きます。"
            + "HTML（そのまま配布できる 1 ファイル）・Markdown（Wiki / Teams 向け）・テキストで保存できます。"));

        _grid.SelectionChanged += (_, _) => ShowSelected();
        _saveHtml.Click += (_, _) => Save("HTML ファイル (*.html)|*.html", ".html", HtmlExporter.Export);
        _saveMd.Click += (_, _) => Save("Markdown ファイル (*.md)|*.md", ".md", MarkdownExporter.Export);
        _saveText.Click += (_, _) => Save("テキスト ファイル (*.txt)|*.txt", ".txt", TextExporter.Export);
        _open.Click += (_, _) => OpenInBrowser();
        _delete.Click += (_, _) => DeleteSelected();
        state.GuideCreated += (_, id) => _pendingSelect = id;
        SetButtons(false);
    }

    public override void OnActivated() => RefreshList();

    private void RefreshList()
    {
        try
        {
            var list = Services.Guides.List();
            var select = _pendingSelect ?? (_grid.CurrentRow?.DataBoundItem as GuideSummary)?.GuideId;
            _pendingSelect = null;
            _grid.DataSource = list;
            if (list.Count == 0)
            {
                _current = null;
                _browser.ShowMessage("まだ手順書がありません。② 機能群から選ぶ、または ③ シナリオから選ぶ で作成してください。");
                SetButtons(false);
                return;
            }

            var index = select is null ? 0 : Math.Max(0, list.FindIndex(g => g.GuideId == select));
            _grid.ClearSelection();
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
            _grid.Rows[index].Selected = true;
            ShowSelected();
        }
        catch (Exception ex)
        {
            ShowError("手順書の一覧を読み込めません", ex);
        }
    }

    private void ShowSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not GuideSummary summary)
        {
            return;
        }

        if (_current?.GuideId == summary.GuideId)
        {
            return;
        }

        try
        {
            _current = Services.Guides.Load(summary.GuideId);
            if (_current is null)
            {
                _browser.ShowMessage("手順書が見つかりません（削除された可能性があります）。");
                SetButtons(false);
                return;
            }

            _browser.ShowHtml(HtmlExporter.Export(_current));
            _info.Text = $"{_current.Chapters.Count} 章 {_current.StepCount} 手順 ／ 最新仕様 {(_current.SpecAsOf is { } asOf ? asOf.ToString("yyyy-MM-dd HH:mm") + " 取得分と照合" : "未取得")}";
            SetButtons(true);
            SetStatus($"手順書「{_current.Title}」を表示しています。");
        }
        catch (Exception ex)
        {
            ShowError("手順書を表示できません", ex);
        }
    }

    private void SetButtons(bool enabled)
    {
        foreach (var button in new[] { _saveHtml, _saveMd, _saveText, _open, _delete })
        {
            button.Enabled = enabled;
        }

        if (!enabled)
        {
            _info.Text = "";
        }
    }

    private static string SafeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(title.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return name.Length == 0 ? "構築手順書" : name;
    }

    private void Save(string filter, string extension, Func<GuideDocument, string> export)
    {
        if (_current is null)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = SafeFileName(_current.Title) + extension,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            // メモ帳や古いエディターでも文字化けしないよう BOM 付き UTF-8 で書く
            File.WriteAllText(dialog.FileName, export(_current), new UTF8Encoding(true));
            SetStatus($"保存しました: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            ShowError("保存できません", ex);
        }
    }

    private void OpenInBrowser()
    {
        if (_current is null)
        {
            return;
        }

        try
        {
            var directory = Path.Combine(Path.GetTempPath(), "PpBuildNavi");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"guide-{_current.GuideId}.html");
            File.WriteAllText(path, HtmlExporter.Export(_current), new UTF8Encoding(true));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError("ブラウザーで開けません", ex);
        }
    }

    private void DeleteSelected()
    {
        if (_current is null)
        {
            return;
        }

        if (MessageBox.Show(this, $"手順書「{_current.Title}」を削除します。よろしいですか？", "削除の確認",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            Services.Guides.Delete(_current.GuideId);
            _current = null;
            RefreshList();
            SetStatus("手順書を削除しました。");
        }
        catch (Exception ex)
        {
            ShowError("削除できません", ex);
        }
    }
}
