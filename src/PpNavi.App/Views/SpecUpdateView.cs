using System.Drawing;
using System.Windows.Forms;
using PpNavi.Core.Models;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.App.Views;

/// <summary>
/// ① 最新仕様の取込。ボタンを押したときだけ Microsoft Learn・リリース プランナーから取得して DB に構築する。
/// 時間がかかる（1〜2 分）ため、起動時などに自動では実行しない。
/// </summary>
internal sealed class SpecUpdateView : ViewBase
{
    private readonly CheckBox _toc = new() { Text = "公式ドキュメントの目次（Microsoft Learn）", AutoSize = true, Checked = true };
    private readonly CheckBox _details = new() { AutoSize = true, Checked = true };
    private readonly CheckBox _release = new() { Text = "リリース計画（新機能の提供予定・日本での提供時期）", AutoSize = true, Checked = true };
    private readonly CheckBox _modules = new() { Text = "Microsoft Learn のトレーニング モジュール", AutoSize = true, Checked = true };
    private readonly CheckedListBox _sources = new() { CheckOnClick = true, IntegralHeight = false, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
    private readonly Button _run = UiTheme.PrimaryButton("最新仕様をダウンロードして構築", 250);
    private readonly Button _cancel = UiTheme.SecondaryButton("中止", 90);
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Top, Height = 20, Minimum = 0, Maximum = 100 };
    private readonly Label _stage = new() { Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
    private readonly Label _message = new() { Dock = DockStyle.Top, Height = 40, ForeColor = UiTheme.Muted };
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 64, Font = UiTheme.BaseFont, Padding = new Padding(8), BackColor = UiTheme.AccentLight };
    private readonly DataGridView _sourceGrid = UiTheme.Grid();
    private readonly DataGridView _runGrid = UiTheme.Grid();
    private readonly TextBox _log = UiTheme.ReadOnlyBox(multiline: true);
    private CancellationTokenSource? _cancellation;

    public SpecUpdateView(AppServices services, AppState state) : base(services, state)
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, BorderStyle = BorderStyle.None };
        UiTheme.ApplySplitFixed(split, 470, 300);
        split.Panel1.Controls.Add(BuildOptions());
        split.Panel2.Controls.Add(BuildStatus());
        split.Panel2.Padding = new Padding(12, 0, 0, 0);

        Controls.Add(split);
        Controls.Add(HeaderPanel("① 最新仕様の取込",
            "Microsoft Learn の公式ドキュメント（目次・手順ページ）とリリース計画をダウンロードし、このアプリの内部（SQL Server）に最新仕様として構築します。"
            + "時間がかかるため自動では実行しません。ボタンを押したときだけ取得します（通常 1〜2 分）。構築した仕様は ②③ で作る手順書の照合・更新日・公式手順の抜粋・新機能情報に使われます。"));

        _run.Click += async (_, _) => await RunAsync();
        _cancel.Click += (_, _) => _cancellation?.Cancel();
        _cancel.Enabled = false;
        _toc.CheckedChanged += (_, _) => _sources.Enabled = _toc.Checked;
        _runGrid.SelectionChanged += (_, _) => ShowRunLog();
    }

    public override void OnActivated() => RefreshInfo();

    private Control BuildOptions()
    {
        var group = UiTheme.Group("取得する内容");
        group.Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        foreach (var box in new[] { _toc, _details, _release, _modules })
        {
            box.Font = UiTheme.BaseFont;
            box.ForeColor = Color.FromArgb(31, 35, 40);
            box.Margin = new Padding(0, 3, 0, 3);
        }

        _sources.Font = UiTheme.BaseFont;
        _sources.ForeColor = Color.FromArgb(31, 35, 40);
        _sources.Margin = new Padding(20, 2, 0, 6);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(_run);
        buttons.Controls.Add(_cancel);

        var progressHost = new Panel { Dock = DockStyle.Fill, Height = 90 };
        progressHost.Controls.Add(_message);
        progressHost.Controls.Add(_progress);
        progressHost.Controls.Add(_stage);
        _message.Font = UiTheme.BaseFont;
        _stage.Text = "待機中";

        layout.Controls.Add(_toc, 0, 0);
        layout.Controls.Add(_sources, 0, 1);
        layout.Controls.Add(_details, 0, 2);
        layout.Controls.Add(_release, 0, 3);
        layout.Controls.Add(_modules, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
        layout.Controls.Add(progressHost, 0, 6);
        layout.Controls.Add(UiTheme.Caption("取得先: learn.microsoft.com/ja-jp（目次 JSON・ページ本文・カタログ API）、releaseplans.microsoft.com/ja-JP（リリース計画）。いずれも認証不要の公開情報です。", 420), 0, 7);
        group.Controls.Add(layout);
        return group;
    }

    private Control BuildStatus()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 26));

        _summary.Dock = DockStyle.Fill;
        _summary.Margin = new Padding(0, 0, 0, 8);
        layout.Controls.Add(_summary, 0, 0);

        UiTheme.AddColumn(_sourceGrid, "取得元", nameof(SourceStat.Name), 250);
        UiTheme.AddColumn(_sourceGrid, "目次の場所（learn.microsoft.com/ja-jp/…）", nameof(SourceStat.TocPath), 200, fillWeight: 100);
        UiTheme.AddColumn(_sourceGrid, "ページ数", nameof(SourceStat.CurrentPages), 80, rightAligned: true);
        UiTheme.AddColumn(_sourceGrid, "目次から削除", nameof(SourceStat.RemovedPages), 95, rightAligned: true);
        UiTheme.AddColumn(_sourceGrid, "本文取得", nameof(SourceStat.DetailPages), 80, rightAligned: true);
        UiTheme.AddColumn(_sourceGrid, "最終確認", nameof(SourceStat.LastSeenAt), 130).DefaultCellStyle.Format = "yyyy-MM-dd HH:mm";
        layout.Controls.Add(_sourceGrid, 0, 1);

        layout.Controls.Add(new Label { Text = "取込の履歴（選ぶと下に記録を表示）", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 8, 0, 4) }, 0, 2);

        UiTheme.AddColumn(_runGrid, "#", nameof(SpecRunInfo.RunId), 45, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "開始", nameof(SpecRunInfo.StartedAt), 130).DefaultCellStyle.Format = "yyyy-MM-dd HH:mm";
        UiTheme.AddColumn(_runGrid, "結果", nameof(SpecRunInfo.StatusText), 75);
        UiTheme.AddColumn(_runGrid, "目次", nameof(SpecRunInfo.TocPages), 65, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "新規", nameof(SpecRunInfo.NewPages), 55, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "削除", nameof(SpecRunInfo.RemovedPages), 55, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "本文", nameof(SpecRunInfo.DetailPages), 55, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "更新", nameof(SpecRunInfo.ChangedPages), 55, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "リリース", nameof(SpecRunInfo.ReleaseFeatures), 70, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "エラー", nameof(SpecRunInfo.ErrorCount), 60, rightAligned: true);
        UiTheme.AddColumn(_runGrid, "内容", nameof(SpecRunInfo.Message), 300, fillWeight: 100);
        layout.Controls.Add(_runGrid, 0, 3);

        _log.Dock = DockStyle.Fill;
        _log.Margin = new Padding(0, 6, 0, 0);
        _log.ScrollBars = ScrollBars.Both;
        _log.WordWrap = false;
        layout.Controls.Add(_log, 0, 4);
        return layout;
    }

    private void RefreshInfo()
    {
        try
        {
            var master = Services.Master;
            if (_sources.Items.Count == 0)
            {
                foreach (var source in master.Sources)
                {
                    _sources.Items.Add(new SourceItem(source), true);
                }
            }

            _details.Text = $"手順テンプレートが参照する公式ページの本文（{SpecUpdateService.DetailKeys(master).Count} ページ・更新日と手順を抽出）";

            var latest = Services.Specs.GetLatestCompletedRun();
            var (pages, detailed, releases, modules) = Services.Specs.GetTotals();
            _summary.Text = latest is null
                ? "内部の最新仕様: まだ取得していません。［最新仕様をダウンロードして構築］を押してください。\n（取得しなくても手順書は作れますが、公式ドキュメントとの照合・新機能情報は載りません）"
                : $"内部の最新仕様: {latest.FinishedAt ?? latest.StartedAt:yyyy-MM-dd HH:mm} に取得（取込 #{latest.RunId}・{latest.StatusText}）\n" +
                  $"公式ドキュメント {pages:N0} ページ（うち本文取得 {detailed:N0}）／ リリース計画 {releases:N0} 件 ／ Learn モジュール {modules:N0} 件";
            _summary.ForeColor = latest is null ? UiTheme.WarnFore : UiTheme.AccentDark;

            _sourceGrid.DataSource = Services.Specs.GetSourceStats();
            _runGrid.DataSource = Services.Specs.GetRuns();
            ShowRunLog();
        }
        catch (Exception ex)
        {
            ShowError("最新仕様の状態を読み込めません", ex);
        }
    }

    private void ShowRunLog()
    {
        if (_runGrid.CurrentRow?.DataBoundItem is not SpecRunInfo run)
        {
            _log.Text = "";
            return;
        }

        var logs = Services.Specs.GetRunLogs(run.RunId);
        _log.Text = string.Join(Environment.NewLine, logs.Select(l => $"{l.LoggedAt:HH:mm:ss} [{l.Level}] {l.Message}"));
    }

    private async Task RunAsync()
    {
        var options = new SpecUpdateOptions
        {
            IncludeToc = _toc.Checked,
            IncludeDetails = _details.Checked,
            IncludeReleasePlans = _release.Checked,
            IncludeLearnModules = _modules.Checked,
        };

        if (options.IncludeToc)
        {
            var selected = _sources.CheckedItems.OfType<SourceItem>().Select(s => s.Source.Code).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "目次の取得元を 1 つ以上選んでください。", "最新仕様の取込", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (selected.Count < _sources.Items.Count)
            {
                options.SourceCodes.AddRange(selected);
            }
        }

        if (!options.IncludeToc && !options.IncludeDetails && !options.IncludeReleasePlans && !options.IncludeLearnModules)
        {
            MessageBox.Show(this, "取得する内容を 1 つ以上選んでください。", "最新仕様の取込", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _cancellation = new CancellationTokenSource();
        SetRunning(true);
        var progress = new Progress<SpecProgress>(p =>
        {
            _progress.Value = Math.Clamp((int)(p.Done * 100.0 / Math.Max(1, p.Total)), 0, 100);
            _stage.Text = $"{p.Stage}（{p.Done}/{p.Total}）";
            _message.Text = p.Message;
            SetStatus($"最新仕様の取込: {p.Message}");
        });

        try
        {
            using var fetcher = new HttpSpecFetcher();
            var master = Services.Master;
            var updater = Services.CreateSpecUpdater(fetcher);
            var token = _cancellation.Token;

            // 取込は DB への書き込みも含めて別スレッドで回し、画面を固めない
            var result = await Task.Run(() => updater.RunAsync(master, options, progress, token));

            _progress.Value = result.Status is "success" or "partial" ? 100 : _progress.Value;
            _stage.Text = $"完了: {result.StatusText}";
            _message.Text = result.Message;
            SetStatus($"最新仕様の取込が終わりました（{result.StatusText}）: {result.Message}");
            State.NotifySpecUpdated();

            var icon = result.Status switch
            {
                "success" => MessageBoxIcon.Information,
                "cancelled" => MessageBoxIcon.Information,
                _ => MessageBoxIcon.Warning,
            };
            MessageBox.Show(this, $"{result.StatusText}{Environment.NewLine}{Environment.NewLine}{result.Message}"
                                  + (result.ErrorCount > 0 ? $"{Environment.NewLine}{Environment.NewLine}失敗した内容は右下の記録で確認できます。" : ""),
                "最新仕様の取込", MessageBoxButtons.OK, icon);
        }
        catch (Exception ex)
        {
            ShowError("最新仕様の取込に失敗しました", ex);
        }
        finally
        {
            SetRunning(false);
            _cancellation.Dispose();
            _cancellation = null;
            RefreshInfo();
        }
    }

    private void SetRunning(bool running)
    {
        State.SpecUpdateRunning = running;
        _run.Enabled = !running;
        _cancel.Enabled = running;
        foreach (var box in new Control[] { _toc, _details, _release, _modules, _sources })
        {
            box.Enabled = !running && (box != _sources || _toc.Checked);
        }

        if (running)
        {
            _progress.Value = 0;
            _stage.Text = "開始しています…";
            _message.Text = "";
        }
    }

    private sealed class SourceItem(SpecSource source)
    {
        public SpecSource Source { get; } = source;

        public override string ToString() => $"{Source.Name}（{Source.TocPath}）";
    }
}
