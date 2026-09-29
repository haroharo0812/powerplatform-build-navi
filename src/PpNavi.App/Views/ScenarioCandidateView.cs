using System.Drawing;
using System.Windows.Forms;
using PpNavi.App.Controls;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Services;
using PpNavi.Core.Spec;

namespace PpNavi.App.Views;

/// <summary>
/// ⑥ シナリオ候補（公開情報）。公開情報からシナリオの候補を探し、必要なものだけを任意で ③ のシナリオに追加する。
/// 候補は出典 URL ごとに記録し、追加したシナリオにも出典 URL・出典名・出典の更新日を残す。
/// ネットワークを使う処理はボタンを押したときだけ動く。
/// </summary>
internal sealed class ScenarioCandidateView : ViewBase
{
    private const string DefaultCategory = "公開事例から追加";

    private readonly Button _collect = UiTheme.PrimaryButton("公開シナリオ集から集める", 210);
    private readonly TextBox _keyword = new() { Width = 260, PlaceholderText = "例: 請求書 自動化、在庫 管理、問い合わせ", AccessibleName = "検索キーワード" };
    private readonly Button _search = UiTheme.PrimaryButton("Microsoft Learn を検索", 180);
    private readonly TextBox _url = new() { Width = 300, PlaceholderText = "https://…（見つけた公開ページの URL）", AccessibleName = "候補にする URL" };
    private readonly Button _addUrl = UiTheme.SecondaryButton("URL を候補に加える", 150);
    private readonly Button _cancel = UiTheme.SecondaryButton("中止", 70);
    private readonly ProgressBar _progress = new() { Width = 220, Height = 18, Margin = new Padding(6, 10, 6, 0) };
    private readonly Label _progressText = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(0, 10, 0, 0) };

    private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, AccessibleName = "表示する候補" };
    private readonly TextBox _filter = new() { Width = 220, PlaceholderText = "候補を絞り込む", AccessibleName = "候補を絞り込む" };
    private readonly Label _count = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(10, 8, 0, 0) };
    private readonly DataGridView _grid = UiTheme.Grid();

    private readonly LinkLabel _sourceLink = new() { AutoSize = true, MaximumSize = new Size(620, 0), Margin = new Padding(0, 2, 0, 2) };
    private readonly Label _sourceInfo = new() { AutoSize = true, ForeColor = UiTheme.Muted, MaximumSize = new Size(620, 0) };
    private readonly TextBox _name = new() { Dock = DockStyle.Fill, AccessibleName = "シナリオ名" };
    private readonly ComboBox _category = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown, AccessibleName = "分類" };
    private readonly TextBox _summary = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 84, AccessibleName = "概要" };
    private readonly TextBox _effect = new() { Dock = DockStyle.Fill, AccessibleName = "期待できる効果", PlaceholderText = "任意" };
    private readonly CheckedListBox _features = new() { Dock = DockStyle.Fill, CheckOnClick = true, Height = 150, IntegralHeight = false, MultiColumn = true, ColumnWidth = 300, AccessibleName = "使う機能群" };
    private readonly WishPanel _wishes = new() { Dock = DockStyle.Fill };
    private readonly Button _add = UiTheme.PrimaryButton("シナリオとして追加", 180);
    private readonly Button _dismiss = UiTheme.SecondaryButton("候補から除外", 120);
    private readonly Button _restore = UiTheme.SecondaryButton("除外を取り消す", 120);
    private readonly Button _open = UiTheme.SecondaryButton("出典を開く", 100);
    private readonly Panel _detail = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10, 0, 6, 0) };

    private ScenarioCandidate? _current;
    private CancellationTokenSource? _cancellation;
    private bool _loaded;

    public ScenarioCandidateView(AppServices services, AppState state) : base(services, state)
    {
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 0, 0, 4) };
        _keyword.Margin = new Padding(12, 8, 4, 0);
        _url.Margin = new Padding(12, 8, 4, 0);
        actions.Controls.AddRange([_collect, _keyword, _search, _url, _addUrl, _cancel, _progress, _progressText]);

        var filters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 4) };
        _status.Margin = new Padding(0, 4, 8, 0);
        _filter.Margin = new Padding(0, 4, 0, 0);
        filters.Controls.AddRange([new Label { Text = "表示", AutoSize = true, Margin = new Padding(0, 8, 6, 0) }, _status, _filter, _count]);

        UiTheme.AddColumn(_grid, "状態", nameof(ScenarioCandidate.StatusText), 70);
        UiTheme.AddColumn(_grid, "見つけ方", nameof(ScenarioCandidate.KindText), 100);
        UiTheme.AddColumn(_grid, "題名", nameof(ScenarioCandidate.Title), 300, fillWeight: 60);
        UiTheme.AddColumn(_grid, "分類", nameof(ScenarioCandidate.Category), 160, fillWeight: 25);
        UiTheme.AddColumn(_grid, "推定した機能群", nameof(CandidateRow.Features), 180, fillWeight: 30);
        UiTheme.AddColumn(_grid, "出典の更新日", nameof(ScenarioCandidate.PublishedDate), 95).DefaultCellStyle.Format = "yyyy-MM-dd";

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        UiTheme.ApplySplitRatio(split, 0.52, 360);
        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_grid);
        left.Controls.Add(filters);
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(_detail);
        BuildDetail();

        Controls.Add(split);
        Controls.Add(actions);
        Controls.Add(HeaderPanel("⑥ シナリオ候補（公開情報）",
            "公開情報からシナリオの候補を探します。候補はすべて出典 URL と一緒に記録され、必要なものだけを選んで「シナリオとして追加」すると ③ で使えるようになります（全部を追加する必要はありません）。"
            + "探し方: ［公開シナリオ集から集める］= Microsoft 公式のアーキテクチャ センター・ケース スタディ、［Microsoft Learn を検索］= キーワード検索、［URL を候補に加える］= 自分で見つけたページ。"));

        _status.Items.AddRange(["未追加", "追加済み", "除外", "すべて"]);
        _status.SelectedIndex = 0;
        _status.SelectedIndexChanged += (_, _) => RefreshList();
        _filter.TextChanged += (_, _) => RefreshList();
        _grid.SelectionChanged += (_, _) => ShowCandidate();
        _collect.Click += async (_, _) => await RunAsync("公開シナリオ集", (service, master, progress, token) => service.CollectCatalogAsync(master, progress, token));
        _search.Click += async (_, _) => await SearchAsync();
        _keyword.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SearchAsync();
            }
        };
        _addUrl.Click += async (_, _) => await AddUrlAsync();
        _cancel.Click += (_, _) => _cancellation?.Cancel();
        _cancel.Enabled = false;
        _features.ItemCheck += (_, _) => BeginInvoke(UpdateAddButton);
        _name.TextChanged += (_, _) => UpdateAddButton();
        _add.Click += (_, _) => AddScenario();
        _dismiss.Click += (_, _) => SetStatusOfCurrent(dismiss: true);
        _restore.Click += (_, _) => SetStatusOfCurrent(dismiss: false);
        _open.Click += (_, _) => UiTheme.OpenUrl(_current?.SourceUrl);
        _sourceLink.LinkClicked += (_, _) => UiTheme.OpenUrl(_current?.SourceUrl);
    }

    public override void OnActivated()
    {
        if (!_loaded)
        {
            LoadMaster();
            _loaded = true;
        }

        RefreshList();
    }

    private void BuildDetail()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void Row(string label, Control control, int height = 0)
        {
            var row = layout.RowCount++;
            layout.RowStyles.Add(height > 0 ? new RowStyle(SizeType.Absolute, height) : new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Font = UiTheme.BoldFont, Margin = new Padding(0, 6, 6, 0) }, 0, row);
            control.Margin = new Padding(0, 3, 0, 3);
            layout.Controls.Add(control, 1, row);
        }

        var title = new Label { Text = "出典", AutoSize = true, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 0, 0, 4) };
        layout.RowCount = 1;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(title, 0, 0);
        layout.SetColumnSpan(title, 2);

        var source = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
        source.Controls.Add(_sourceLink);
        source.Controls.Add(_sourceInfo);
        Row("URL", source);

        var heading = new Label { Text = "シナリオとして追加する内容（編集できます）", AutoSize = true, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 10, 0, 4) };
        var headingRow = layout.RowCount++;
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(heading, 0, headingRow);
        layout.SetColumnSpan(heading, 2);

        Row("シナリオ名", _name, 30);
        Row("分類", _category, 30);
        Row("概要", _summary, 90);
        Row("期待できる効果", _effect, 30);
        Row("使う機能群", _features, 156);
        Row("希望の初期値", _wishes, 390);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([_add, _dismiss, _restore, _open]);
        Row("", buttons);

        _detail.Controls.Add(layout);
    }

    private void LoadMaster()
    {
        var master = Services.Master;
        _wishes.Initialize(master);
        _features.Items.Clear();
        foreach (var feature in master.Features.Where(f => f.Selectable))
        {
            _features.Items.Add(new FeatureItem(feature));
        }

        RefreshCategories();
        ShowCandidate();
    }

    private void RefreshCategories()
    {
        var text = _category.Text;
        _category.Items.Clear();
        foreach (var category in new[] { DefaultCategory }
                     .Concat(Services.Master.Scenarios.Select(s => s.Category))
                     .Distinct())
        {
            _category.Items.Add(category);
        }

        _category.Text = string.IsNullOrWhiteSpace(text) ? DefaultCategory : text;
    }

    private void RefreshList()
    {
        try
        {
            var status = _status.SelectedIndex switch
            {
                0 => ScenarioCandidate.NewStatus,
                1 => ScenarioCandidate.AddedStatus,
                2 => ScenarioCandidate.DismissedStatus,
                _ => null,
            };
            var selected = _current?.CandidateId;
            var master = Services.Master;
            var rows = Services.Candidates.List(_filter.Text, status, null).Select(c => new CandidateRow(c, master)).ToList();
            _grid.DataSource = rows;
            var (newCount, added, dismissed) = Services.Candidates.Counts();
            _count.Text = $"表示 {rows.Count} 件（未追加 {newCount}・追加済み {added}・除外 {dismissed}）";

            if (rows.Count == 0)
            {
                _current = null;
                ShowCandidate();
                return;
            }

            var index = Math.Max(0, rows.FindIndex(r => r.CandidateId == selected));
            _grid.ClearSelection();
            _grid.CurrentCell = _grid.Rows[index].Cells[0];
            _grid.Rows[index].Selected = true;
            ShowCandidate();
        }
        catch (Exception ex)
        {
            ShowError("候補を読み込めません", ex);
        }
    }

    private void ShowCandidate()
    {
        var row = _grid.CurrentRow?.DataBoundItem as CandidateRow;
        _current = row?.Candidate;
        var has = _current is not null;
        foreach (var control in new Control[] { _name, _category, _summary, _effect, _features, _wishes, _dismiss, _restore, _open })
        {
            control.Enabled = has;
        }

        if (_current is null)
        {
            _sourceLink.Text = "候補を選んでください。候補が無ければ上のボタンで探してください。";
            _sourceLink.LinkArea = new LinkArea(0, 0);
            _sourceInfo.Text = "";
            _name.Text = "";
            _summary.Text = "";
            _effect.Text = "";
            _add.Enabled = false;
            return;
        }

        var candidate = _current;
        _sourceLink.Text = candidate.SourceUrl;
        _sourceLink.LinkArea = new LinkArea(0, candidate.SourceUrl.Length);
        _sourceInfo.Text = $"{candidate.Title}{Environment.NewLine}取得元: {candidate.SourceName}（{candidate.KindText}"
                           + (candidate.SearchKeyword is null ? "" : $"・キーワード「{candidate.SearchKeyword}」")
                           + $"）{Environment.NewLine}出典の更新日: {candidate.PublishedDate:yyyy-MM-dd} ／ 見つけた日時: {candidate.FoundAt:yyyy-MM-dd HH:mm} ／ 状態: {candidate.StatusText}";

        _name.Text = ShortTitle(candidate.Title);
        _summary.Text = candidate.Description ?? candidate.Title;
        _effect.Text = "";
        if (string.IsNullOrWhiteSpace(_category.Text))
        {
            _category.Text = DefaultCategory;
        }

        for (var i = 0; i < _features.Items.Count; i++)
        {
            var code = ((FeatureItem)_features.Items[i]).Feature.Code;
            _features.SetItemChecked(i, candidate.SuggestedFeatures.Contains(code, StringComparer.OrdinalIgnoreCase));
        }

        _wishes.Apply(FeatureGuesser.GuessPresets(Services.Master, candidate.SuggestedFeatures.ToList()), asPresets: false);
        _dismiss.Visible = candidate.Status != ScenarioCandidate.DismissedStatus;
        _restore.Visible = candidate.Status == ScenarioCandidate.DismissedStatus;
        UpdateAddButton();
    }

    /// <summary>「…- Power Platform」のような末尾のサイト名を落とす。</summary>
    private static string ShortTitle(string title)
    {
        var index = title.LastIndexOf(" - ", StringComparison.Ordinal);
        var text = index > 10 ? title[..index] : title;
        return text.Length > 120 ? text[..120] : text;
    }

    private List<string> CheckedFeatures() =>
        _features.CheckedItems.OfType<FeatureItem>().Select(f => f.Feature.Code).ToList();

    private void UpdateAddButton() =>
        _add.Enabled = _current is not null && _current.Status != ScenarioCandidate.AddedStatus
                       && CheckedFeatures().Count > 0 && _name.Text.Trim().Length > 0;

    private void AddScenario()
    {
        if (_current is null)
        {
            return;
        }

        var master = Services.Master;
        var input = new CustomScenarioInput
        {
            CandidateId = _current.CandidateId,
            Category = _category.Text.Trim(),
            Name = _name.Text.Trim(),
            Summary = _summary.Text.Trim(),
            Effect = string.IsNullOrWhiteSpace(_effect.Text) ? null : _effect.Text.Trim(),
            SourceUrl = _current.SourceUrl,
            SourceTitle = _current.Title,
            SourceName = _current.SourceName,
            SourceDate = _current.PublishedDate,
        };
        input.Features.AddRange(CheckedFeatures());
        foreach (var (question, choice) in _wishes.GetChoices())
        {
            if (!string.Equals(master.FindQuestion(question)?.DefaultChoice?.Code, choice, StringComparison.OrdinalIgnoreCase))
            {
                input.Presets[question] = choice;
            }
        }

        try
        {
            using var fetcher = new HttpSpecFetcher();
            var code = Services.CreateCandidateService(fetcher).AddScenario(master, input);
            Services.InvalidateMaster();
            State.NotifyScenariosChanged();
            SetStatus($"シナリオ「{input.Name}」（{code}）を追加しました。③ シナリオから選ぶ で使えます。出典: {input.SourceUrl}");
            RefreshCategories();
            RefreshList();

            // クリック処理を先に終わらせてから知らせる（ボタンの処理中にモーダルを出すと、支援技術・自動操作から押したときに戻らない）
            BeginInvoke(() => MessageBox.Show(this,
                $"シナリオ「{input.Name}」を追加しました（{code}）。{Environment.NewLine}③ シナリオから選ぶ の「{input.Category}」にあります。{Environment.NewLine}{Environment.NewLine}出典: {input.SourceUrl}",
                "シナリオの追加", MessageBoxButtons.OK, MessageBoxIcon.Information));
        }
        catch (Exception ex)
        {
            ShowError("シナリオを追加できません", ex);
        }
    }

    private void SetStatusOfCurrent(bool dismiss)
    {
        if (_current is null)
        {
            return;
        }

        try
        {
            using var fetcher = new HttpSpecFetcher();
            var service = Services.CreateCandidateService(fetcher);
            if (dismiss)
            {
                service.Dismiss(_current.CandidateId);
                SetStatus($"「{_current.Title}」を候補から除外しました（［表示: 除外］で戻せます）。");
            }
            else
            {
                service.Restore(_current.CandidateId);
                SetStatus($"「{_current.Title}」を候補に戻しました。");
            }

            RefreshList();
        }
        catch (Exception ex)
        {
            ShowError("状態を変えられません", ex);
        }
    }

    private async Task SearchAsync()
    {
        var keyword = _keyword.Text.Trim();
        if (keyword.Length == 0)
        {
            MessageBox.Show(this, "検索するキーワードを入れてください（例: 請求書 自動化）。", "Microsoft Learn を検索", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await RunAsync("Microsoft Learn 検索", (service, master, _, token) => service.SearchAsync(master, keyword, token));
    }

    private async Task AddUrlAsync()
    {
        var url = _url.Text.Trim();
        await RunAsync("URL 指定", async (service, master, _, token) =>
        {
            var candidate = await service.AddUrlAsync(master, url, token);
            return new CandidateCollectResult(1, 1, 0, $"「{candidate.Title}」を候補に加えました。{Environment.NewLine}{candidate.SourceUrl}");
        });
        _url.Text = "";
    }

    private async Task RunAsync(string title,
        Func<ScenarioCandidateService, MasterData, IProgress<SpecProgress>, CancellationToken, Task<CandidateCollectResult>> action)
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
            using var fetcher = new HttpSpecFetcher();
            var service = Services.CreateCandidateService(fetcher);
            var master = Services.Master;
            var token = _cancellation.Token;
            var result = await Task.Run(() => action(service, master, progress, token));
            _progress.Value = 100;
            _progressText.Text = result.Message.Split(Environment.NewLine)[0];
            SetStatus($"{title}: {_progressText.Text}");
            _status.SelectedIndex = 0;
            RefreshList();
            MessageBox.Show(this, result.Message + Environment.NewLine + Environment.NewLine + "左の一覧から必要な候補だけを選び、［シナリオとして追加］してください。",
                title, MessageBoxButtons.OK, result.Errors > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            _progressText.Text = "中止しました。";
            RefreshList();
        }
        catch (Exception ex)
        {
            _progressText.Text = "失敗しました。";
            ShowError(title + " に失敗しました", ex);
        }
        finally
        {
            SetBusy(false);
            _cancellation.Dispose();
            _cancellation = null;
        }
    }

    private void SetBusy(bool busy)
    {
        _collect.Enabled = !busy;
        _search.Enabled = !busy;
        _addUrl.Enabled = !busy;
        _cancel.Enabled = busy;
        if (busy)
        {
            _progress.Value = 0;
            _progressText.Text = "取得しています…";
        }
    }

    private sealed class FeatureItem(FeatureDef feature)
    {
        public FeatureDef Feature { get; } = feature;

        public override string ToString() => GuideBuilder.DisplayName(Feature);
    }

    /// <summary>グリッド表示用。</summary>
    private sealed class CandidateRow(ScenarioCandidate candidate, MasterData master)
    {
        public ScenarioCandidate Candidate { get; } = candidate;
        public int CandidateId => Candidate.CandidateId;
        public string StatusText => Candidate.StatusText;
        public string KindText => Candidate.KindText;
        public string Title => Candidate.Title;
        public string? Category => Candidate.Category;
        public DateTime? PublishedDate => Candidate.PublishedDate;

        public string Features => string.Join("・", Candidate.SuggestedFeatures
            .Select(f => master.FindFeature(f))
            .Where(f => f is not null)
            .Select(f => ShortName(GuideBuilder.DisplayName(f!))));

        private static string ShortName(string name)
        {
            var index = name.IndexOf('（');
            return index > 0 ? name[..index] : name;
        }
    }
}
