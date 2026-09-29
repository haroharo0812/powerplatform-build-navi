using System.Drawing;
using System.Text;
using System.Windows.Forms;
using PpNavi.Core.Models;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.App.Views;

/// <summary>
/// ⑦ 手順の内容更新。手順が参照する MS Learn のページを最新にして前回確認した内容と比べ、
/// 公式が更新された手順の本文を、公式の最新手順で更新する（追記 / 置き換え / 手で編集）。
/// 更新は SQL Server に履歴として残り、seed の本文にいつでも戻せる。JSON への書き出し・読み込みもできる。
/// </summary>
internal sealed class StepContentView : ViewBase
{
    private readonly Button _download = UiTheme.PrimaryButton("MS Learn から最新を取得して差分を確認", 300);
    private readonly Button _check = UiTheme.SecondaryButton("取得せずに差分だけ確認", 170);
    private readonly Button _cancel = UiTheme.SecondaryButton("中止", 70);
    private readonly ProgressBar _progress = new() { Width = 200, Height = 18, Margin = new Padding(6, 10, 6, 0) };
    private readonly Label _progressText = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(0, 10, 0, 0) };

    private readonly ComboBox _filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, AccessibleName = "表示する手順" };
    private readonly TextBox _search = new() { Width = 200, PlaceholderText = "手順を絞り込む", AccessibleName = "手順を絞り込む" };
    private readonly Label _count = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(10, 8, 0, 0) };
    private readonly Button _export = UiTheme.SecondaryButton("JSON に書き出す", 130);
    private readonly Button _import = UiTheme.SecondaryButton("JSON から読み込む", 140);
    private readonly DataGridView _grid = UiTheme.Grid();

    private readonly LinkLabel _docLink = new() { AutoSize = true, MaximumSize = new Size(640, 0) };
    private readonly Label _docInfo = new() { AutoSize = true, ForeColor = UiTheme.Muted, MaximumSize = new Size(640, 0) };
    private readonly TextBox _official = UiTheme.ReadOnlyBox(multiline: true);
    private readonly TextBox _currentBody = UiTheme.ReadOnlyBox(multiline: true);
    private readonly RadioButton _append = new() { Text = "公式手順を追記（seed の本文＋公式の最新手順）", AutoSize = true, Checked = true };
    private readonly RadioButton _replace = new() { Text = "公式手順で置き換え", AutoSize = true };
    private readonly TextBox _title = new() { Dock = DockStyle.Fill, AccessibleName = "更新後の手順名" };
    private readonly TextBox _body = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AccessibleName = "更新後の本文" };
    private readonly TextBox _checkText = new() { Dock = DockStyle.Fill, AccessibleName = "更新後の確認ポイント" };
    private readonly Button _apply = UiTheme.PrimaryButton("この内容で更新", 150);
    private readonly Button _accept = UiTheme.SecondaryButton("変更なしとして確認済みにする", 210);
    private readonly Button _revert = UiTheme.SecondaryButton("seed の内容に戻す", 140);
    private readonly Button _open = UiTheme.SecondaryButton("公式ページを開く", 130);
    private readonly Label _history = new() { AutoSize = true, ForeColor = UiTheme.Muted, MaximumSize = new Size(640, 0) };

    private List<StepReviewRow> _rows = [];
    private StepReviewRow? _current;
    private CancellationTokenSource? _cancellation;
    private bool _checked;
    private bool _building;
    private bool _checking;
    private MasterData? _seedMaster;

    public StepContentView(AppServices services, AppState state) : base(services, state)
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 4) };
        actions.Controls.AddRange([_download, _check, _cancel, _progress, _progressText]);

        var filters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 4) };
        _filter.Margin = new Padding(0, 4, 8, 0);
        _search.Margin = new Padding(0, 4, 0, 0);
        _export.Margin = new Padding(20, 2, 4, 0);
        _import.Margin = new Padding(0, 2, 0, 0);
        filters.Controls.AddRange([new Label { Text = "表示", AutoSize = true, Margin = new Padding(0, 8, 6, 0) }, _filter, _search, _count, _export, _import]);

        UiTheme.AddColumn(_grid, "状態", nameof(GridRow.Status), 150);
        UiTheme.AddColumn(_grid, "手順", nameof(GridRow.Title), 260, fillWeight: 60);
        UiTheme.AddColumn(_grid, "機能群", nameof(GridRow.Feature), 150, fillWeight: 25);
        UiTheme.AddColumn(_grid, "公式の最終更新", nameof(GridRow.DocDate), 105).DefaultCellStyle.Format = "yyyy-MM-dd";
        UiTheme.AddColumn(_grid, "確認の基準日", nameof(GridRow.BaselineDate), 100).DefaultCellStyle.Format = "yyyy-MM-dd";
        UiTheme.AddColumn(_grid, "本文の更新", nameof(GridRow.Applied), 170);
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && _grid.Rows[e.RowIndex].DataBoundItem is GridRow row && row.Source.NeedsAttention && e.ColumnIndex == 0)
            {
                e.CellStyle!.ForeColor = UiTheme.WarnFore;
                e.CellStyle.Font = UiTheme.BoldFont;
            }
        };

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        UiTheme.ApplySplitRatio(split, 0.48, 360);
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_grid);
        left.Controls.Add(filters);
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(BuildDetail());

        Controls.Add(split);
        Controls.Add(actions);
        Controls.Add(HeaderPanel("⑦ 手順の内容更新",
            "手順テンプレートが参照する MS Learn のページを最新にして、前回確認した内容と比べます。公式の手順・見出しが変わった手順は「公式が更新された」と表示されるので、"
            + "公式の最新手順を追記または置き換えて本文を更新してください（手で編集してから保存できます）。更新は SQL Server に履歴として残り、②③ で作る手順書に反映されます。seed の本文にはいつでも戻せます。"));

        _filter.Items.AddRange(["要確認（更新・削除）", "本文を更新した手順", "公式本文が未取得", "すべて"]);
        _filter.SelectedIndex = 0;
        _filter.SelectedIndexChanged += (_, _) => ShowRows();
        _search.TextChanged += (_, _) => ShowRows();
        _grid.SelectionChanged += (_, _) => ShowCurrent();
        _download.Click += async (_, _) => await DownloadAndCheckAsync();
        _check.Click += async (_, _) => await CheckAsync();
        _cancel.Click += (_, _) => _cancellation?.Cancel();
        _cancel.Enabled = false;
        _append.CheckedChanged += (_, _) => RebuildBody();
        _apply.Click += (_, _) => ApplyCurrent();
        _accept.Click += (_, _) => AcceptCurrent();
        _revert.Click += (_, _) => RevertCurrent();
        _open.Click += (_, _) => UiTheme.OpenUrl(_current?.DocUrl);
        _docLink.LinkClicked += (_, _) => UiTheme.OpenUrl(_current?.DocUrl);
        _export.Click += (_, _) => ExportJson();
        _import.Click += (_, _) => ImportJson();
        _body.TextChanged += (_, _) =>
        {
            if (!_building)
            {
                _apply.Text = "この内容で更新";
            }
        };
    }

    public override void OnActivated()
    {
        if (!_checked)
        {
            _checked = true;
            _ = CheckAsync();
        }
    }

    private Control BuildDetail()
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10, 0, 6, 0) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };

        void Add(Control control, int height = 0)
        {
            layout.RowCount++;
            layout.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
            control.Dock = DockStyle.Fill;
            layout.Controls.Add(control, 0, layout.RowCount - 1);
        }

        Label Heading(string text) => new() { Text = text, AutoSize = true, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 8, 0, 2) };

        Add(Heading("公式ページ"));
        Add(_docLink);
        Add(_docInfo);
        Add(Heading("MS Learn の最新手順（いま取得している内容）"));
        Add(_official, 150);
        Add(Heading("いまの本文（手順書に使われている内容）"));
        Add(_currentBody, 110);
        Add(Heading("更新後の内容（編集できます）"));
        var modes = new FlowLayoutPanel { AutoSize = true };
        modes.Controls.AddRange([_append, _replace]);
        Add(modes);
        var titleRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titleRow.Controls.Add(new Label { Text = "手順名", AutoSize = true, Margin = new Padding(0, 6, 0, 0) }, 0, 0);
        titleRow.Controls.Add(_title, 1, 0);
        titleRow.Controls.Add(new Label { Text = "確認ポイント", AutoSize = true, Margin = new Padding(0, 6, 0, 0) }, 0, 1);
        titleRow.Controls.Add(_checkText, 1, 1);
        Add(titleRow);
        Add(_body, 230);
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange([_apply, _accept, _revert, _open]);
        Add(buttons);
        Add(_history);

        panel.Controls.Add(layout);
        return panel;
    }

    // ------------------------------------------------------------------
    // 取得と照合
    // ------------------------------------------------------------------

    private async Task DownloadAndCheckAsync()
    {
        _cancellation = new CancellationTokenSource();
        SetBusy(true);
        var progress = new Progress<SpecProgress>(p =>
        {
            _progress.Value = Math.Clamp((int)(p.Done * 100.0 / Math.Max(1, p.Total)), 0, 100);
            _progressText.Text = p.Message;
        });

        try
        {
            // 手順が参照するページの本文だけを取り直す（目次・リリース計画は ① で取る）
            var options = new SpecUpdateOptions
            {
                IncludeToc = false,
                IncludeDetails = true,
                IncludeReleasePlans = false,
                IncludeLearnModules = false,
            };
            using var fetcher = new HttpSpecFetcher();
            var updater = Services.CreateSpecUpdater(fetcher);
            var master = Services.LoadSeedMaster();
            var token = _cancellation.Token;
            var result = await Task.Run(() => updater.RunAsync(master, options, progress, token));
            State.NotifySpecUpdated();
            SetStatus($"MS Learn から手順ページを取得しました（{result.StatusText}）: {result.Message}");
            await CheckAsync(showSummary: true, fetchMessage: result.Message);
        }
        catch (Exception ex)
        {
            ShowError("MS Learn から取得できません", ex);
        }
        finally
        {
            SetBusy(false);
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }

    private async Task CheckAsync(bool showSummary = false, string? fetchMessage = null)
    {
        if (_checking)
        {
            return; // 照合が重ならないようにする（基準の二重登録を防ぐ）
        }

        _checking = true;
        var wasBusy = !_download.Enabled;
        SetBusy(true, "公式の最新内容と照合しています…");
        try
        {
            var master = Services.LoadSeedMaster();
            _seedMaster = master;
            _rows = await Task.Run(() => Services.StepContent.Check(master));
            ShowRows();
            var changed = _rows.Count(r => r.Status == StepReviewStatus.Changed);
            var removed = _rows.Count(r => r.Status == StepReviewStatus.Removed);
            var notFetched = _rows.Count(r => r.Status == StepReviewStatus.NotFetched);
            var baseline = _rows.Count(r => r.IsNewBaseline);
            var summary = $"照合 {_rows.Count} 手順: 公式が更新された {changed}・公式ページ削除 {removed}・本文未取得 {notFetched}"
                          + (baseline > 0 ? $"・基準を新しく登録 {baseline}" : "");
            _progressText.Text = summary;
            SetStatus(summary);
            if (showSummary)
            {
                MessageBox.Show(this,
                    (fetchMessage is null ? "" : fetchMessage + Environment.NewLine + Environment.NewLine) + summary
                    + Environment.NewLine + Environment.NewLine
                    + (changed + removed > 0
                        ? "「要確認」の手順を選び、公式の最新手順で本文を更新するか、確認済みにしてください。"
                        : "前回確認したときから公式の手順は変わっていません。"),
                    "手順の内容更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            ShowError("照合できません", ex);
        }
        finally
        {
            _checking = false;
            if (!wasBusy)
            {
                SetBusy(false);
            }
        }
    }

    private void ShowRows()
    {
        var text = _search.Text.Trim();
        var list = _rows.Where(r => _filter.SelectedIndex switch
            {
                0 => r.NeedsAttention,
                1 => r.ActiveUpdate is not null,
                2 => r.Status == StepReviewStatus.NotFetched,
                _ => true,
            })
            .Where(r => text.Length == 0
                        || r.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || r.StepKey.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || r.FeatureName.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Select(r => new GridRow(r))
            .ToList();

        var selected = _current?.StepKey;
        _grid.DataSource = list;
        _count.Text = $"表示 {list.Count} 件（全 {_rows.Count} 手順・要確認 {_rows.Count(r => r.NeedsAttention)}・更新済み {_rows.Count(r => r.ActiveUpdate is not null)}）";
        if (list.Count == 0)
        {
            _current = null;
            ShowCurrent();
            return;
        }

        var index = Math.Max(0, list.FindIndex(r => r.Source.StepKey == selected));
        _grid.ClearSelection();
        _grid.CurrentCell = _grid.Rows[index].Cells[0];
        _grid.Rows[index].Selected = true;
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        _current = (_grid.CurrentRow?.DataBoundItem as GridRow)?.Source;
        var has = _current is not null;
        foreach (var control in new Control[] { _append, _replace, _title, _body, _checkText, _apply, _accept, _open })
        {
            control.Enabled = has;
        }

        if (_current is null)
        {
            _docLink.Text = _rows.Count == 0 ? "［MS Learn から最新を取得して差分を確認］を押してください。" : "該当する手順はありません。";
            _docLink.LinkArea = new LinkArea(0, 0);
            _docInfo.Text = "";
            _official.Text = "";
            _currentBody.Text = "";
            _body.Text = "";
            _title.Text = "";
            _checkText.Text = "";
            _history.Text = "";
            _revert.Enabled = false;
            return;
        }

        var row = _current;
        _docLink.Text = (row.DocTitle ?? row.DocKey) + "  " + row.DocUrl;
        _docLink.LinkArea = new LinkArea(0, _docLink.Text.Length);
        _docInfo.Text = $"状態: {row.StatusText} ／ 公式の最終更新: {row.DocDate:yyyy-MM-dd} ／ 確認の基準日: {row.BaselineDate:yyyy-MM-dd}"
                        + $"（{row.ReviewedAt:yyyy-MM-dd HH:mm} に確認）{Environment.NewLine}手順キー: {row.StepKey} ／ {row.FeatureName}";
        _docInfo.ForeColor = row.NeedsAttention ? UiTheme.WarnFore : UiTheme.Muted;
        _official.Text = OfficialText(row);

        var seed = SeedStep(row.StepKey);
        _currentBody.Text = (row.ActiveUpdate?.Body ?? seed?.Body ?? "").Replace("\n", Environment.NewLine);
        _title.Text = row.ActiveUpdate?.Title ?? seed?.Title ?? row.Title;
        _checkText.Text = row.ActiveUpdate?.Check ?? seed?.Check ?? "";
        RebuildBody();
        _revert.Enabled = row.ActiveUpdate is not null;

        var history = Services.StepUpdates.GetHistory(row.StepKey);
        _history.Text = history.Count == 0
            ? "更新履歴: なし（seed の本文のまま）"
            : "更新履歴: " + string.Join(" ／ ", history.Take(5).Select(h => $"{h.CreatedAt:yyyy-MM-dd HH:mm} {h.ModeText}{(h.IsActive ? "（使用中）" : "")}"));
    }

    private StepTemplate? SeedStep(string key)
    {
        var master = _seedMaster ??= Services.LoadSeedMaster();
        return master.Steps.Concat(master.ScenarioSteps).FirstOrDefault(s => s.Key == key);
    }

    private static string OfficialText(StepReviewRow row)
    {
        if (row.Status == StepReviewStatus.NotFetched)
        {
            return "公式ページの本文がまだ取得されていません。［MS Learn から最新を取得して差分を確認］を押してください。";
        }

        var sb = new StringBuilder();
        string? heading = null;
        var number = 0;
        foreach (var step in row.OfficialSteps)
        {
            if (step.Heading != heading)
            {
                sb.AppendLine($"〔{step.Heading}〕");
                heading = step.Heading;
                number = 0;
            }

            sb.AppendLine($"  {++number}. {step.Text}");
        }

        if (row.OfficialSteps.Count == 0)
        {
            sb.AppendLine("（番号付きの手順はありません。見出し）");
            foreach (var h in row.OfficialHeadings)
            {
                sb.AppendLine((h.Level == 3 ? "    ・" : "  ・") + h.Text);
            }
        }

        return sb.ToString();
    }

    /// <summary>更新方法に合わせて、更新後の本文の下書きを作る（seed の本文が土台）。</summary>
    private void RebuildBody()
    {
        if (_current is null)
        {
            return;
        }

        var seed = SeedStep(_current.StepKey);
        if (seed is null)
        {
            return;
        }

        _building = true;
        _body.Text = StepContentService.BuildBody(seed, _current, _replace.Checked ? StepUpdateRecord.ReplaceMode : StepUpdateRecord.AppendMode)
            .Replace("\n", Environment.NewLine);
        _building = false;
    }

    // ------------------------------------------------------------------
    // 更新・確認済み・元に戻す
    // ------------------------------------------------------------------

    private void ApplyCurrent()
    {
        if (_current is null)
        {
            return;
        }

        try
        {
            var seed = SeedStep(_current.StepKey);
            var generated = seed is null ? null : StepContentService.BuildBody(seed, _current, _replace.Checked ? StepUpdateRecord.ReplaceMode : StepUpdateRecord.AppendMode);
            var body = _body.Text.Replace("\r\n", "\n").Trim();
            var mode = generated is not null && generated.Trim() == body
                ? (_replace.Checked ? StepUpdateRecord.ReplaceMode : StepUpdateRecord.AppendMode)
                : StepUpdateRecord.ManualMode;
            Services.StepContent.Apply(_current, mode, _title.Text, body, _checkText.Text, null);
            Services.InvalidateMaster();
            var key = _current.StepKey;
            SetStatus($"手順「{_title.Text}」（{key}）の本文を更新しました。②③ で作る手順書に反映されます。");
            _ = CheckAsync();
        }
        catch (Exception ex)
        {
            ShowError("本文を更新できません", ex);
        }
    }

    private void AcceptCurrent()
    {
        if (_current is null)
        {
            return;
        }

        try
        {
            Services.StepContent.AcceptCurrent(_current);
            SetStatus($"手順「{_current.Title}」を確認済みにしました（本文は変えていません）。");
            _ = CheckAsync();
        }
        catch (Exception ex)
        {
            ShowError("確認済みにできません", ex);
        }
    }

    private void RevertCurrent()
    {
        if (_current is null)
        {
            return;
        }

        if (MessageBox.Show(this, $"手順「{_current.Title}」の本文を seed の内容に戻します（更新は履歴に残ります）。よろしいですか？",
                "seed の内容に戻す", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            Services.StepContent.Revert(_current.StepKey);
            Services.InvalidateMaster();
            SetStatus($"手順「{_current.Title}」を seed の内容に戻しました。");
            _ = CheckAsync();
        }
        catch (Exception ex)
        {
            ShowError("元に戻せません", ex);
        }
    }

    // ------------------------------------------------------------------
    // JSON
    // ------------------------------------------------------------------

    private void ExportJson()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "JSON ファイル (*.json)|*.json",
            FileName = $"手順の更新_{DateTime.Now:yyyyMMdd}.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, Services.StepContent.ExportJson(), new UTF8Encoding(false));
            SetStatus($"更新した手順を書き出しました: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            ShowError("書き出せません", ex);
        }
    }

    private void ImportJson()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON ファイル (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var (imported, skipped) = Services.StepContent.ImportJson(Services.LoadSeedMaster(), File.ReadAllText(dialog.FileName));
            Services.InvalidateMaster();
            MessageBox.Show(this, $"{imported} 件の手順の更新を読み込みました。"
                                  + (skipped.Count > 0 ? $"{Environment.NewLine}マスタに無いため飛ばした手順: {string.Join("、", skipped)}" : ""),
                "JSON から読み込む", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _ = CheckAsync();
        }
        catch (Exception ex)
        {
            ShowError("読み込めません", ex);
        }
    }

    private void SetBusy(bool busy, string? message = null)
    {
        _download.Enabled = !busy;
        _check.Enabled = !busy;
        _cancel.Enabled = busy && message is null;
        if (busy)
        {
            _progress.Value = 0;
            _progressText.Text = message ?? "MS Learn から取得しています…";
        }
    }

    private sealed class GridRow(StepReviewRow source)
    {
        public StepReviewRow Source { get; } = source;
        public string Status => Source.StatusText;
        public string Title => Source.Title;
        public string Feature => Source.FeatureName;
        public DateTime? DocDate => Source.DocDate;
        public DateTime? BaselineDate => Source.BaselineDate;
        public string Applied => Source.AppliedText;
    }
}
