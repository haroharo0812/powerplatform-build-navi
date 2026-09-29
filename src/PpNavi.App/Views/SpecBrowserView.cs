using System.Text;
using System.Windows.Forms;
using PpNavi.Core.Models;
using PpNavi.Core.Services;

namespace PpNavi.App.Views;

/// <summary>⑤ 最新仕様を調べる。内部に構築した公式ドキュメントの目次とリリース計画を検索する。</summary>
internal sealed class SpecBrowserView : ViewBase
{
    private const string AllItems = "（すべて）";

    private readonly TextBox _keyword = new() { Width = 320, PlaceholderText = "キーワード（例: 承認、オフライン、Copilot）", AccessibleName = "キーワード" };
    private readonly Button _search = UiTheme.PrimaryButton("検索", 90);
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new System.Drawing.Point(12, 4) };

    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly CheckBox _onlyRemoved = new() { Text = "目次から削除されたページだけ", AutoSize = true, Margin = new Padding(10, 7, 0, 0) };
    private readonly CheckBox _onlyDetailed = new() { Text = "本文を取得したページだけ", AutoSize = true, Margin = new Padding(10, 7, 0, 0) };
    private readonly DataGridView _pages = UiTheme.Grid();
    private readonly TextBox _pageDetail = UiTheme.ReadOnlyBox(multiline: true);
    private readonly LinkLabel _pageLink = new() { AutoSize = true, Margin = new Padding(0, 4, 0, 4) };

    private readonly ComboBox _product = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly CheckBox _onlyJapan = new() { Text = "日本での提供時期が分かるものだけ", AutoSize = true, Margin = new Padding(10, 7, 0, 0) };
    private readonly DataGridView _releases = UiTheme.Grid();
    private readonly TextBox _releaseDetail = UiTheme.ReadOnlyBox(multiline: true);
    private readonly Label _count = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(12, 10, 0, 0) };

    public SpecBrowserView(AppServices services, AppState state) : base(services, state)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 6) };
        _keyword.Margin = new Padding(0, 7, 8, 0);
        bar.Controls.AddRange([new Label { Text = "キーワード", AutoSize = true, Margin = new Padding(0, 10, 6, 0) }, _keyword, _search, _count]);

        _tabs.TabPages.Add(BuildPagesTab());
        _tabs.TabPages.Add(BuildReleasesTab());

        Controls.Add(_tabs);
        Controls.Add(bar);
        Controls.Add(HeaderPanel("⑤ 最新仕様を調べる",
            "① で内部に構築した最新仕様（公式ドキュメントの目次・手順ページの要点、リリース計画）を検索します。"
            + "手順書に載っていない機能の確認や、目次から消えたページ（移動・廃止の可能性）の確認に使えます。"));

        _search.Click += (_, _) => Search();
        _keyword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Search();
            }
        };
        _tabs.SelectedIndexChanged += (_, _) => Search();
        _pages.SelectionChanged += (_, _) => ShowPage();
        _releases.SelectionChanged += (_, _) => ShowRelease();
        _pageLink.LinkClicked += (_, _) => UiTheme.OpenUrl(_pageLink.Tag as string);
        state.SpecUpdated += (_, _) => _loadedFilters = false;
    }

    private bool _loadedFilters;

    public override void OnActivated()
    {
        if (!_loadedFilters)
        {
            LoadFilters();
            _loadedFilters = true;
            Search();
        }
    }

    private TabPage BuildPagesTab()
    {
        var page = new TabPage("公式ドキュメント（目次）") { Padding = new Padding(8), BackColor = UiTheme.Surface };
        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _source.Margin = new Padding(0, 4, 0, 0);
        filter.Controls.AddRange([new Label { Text = "取得元", AutoSize = true, Margin = new Padding(0, 7, 6, 0) }, _source, _onlyRemoved, _onlyDetailed]);

        UiTheme.AddColumn(_pages, "取得元", nameof(DocInfo.SourceCode), 110);
        UiTheme.AddColumn(_pages, "タイトル", nameof(DocInfo.TocTitle), 260, fillWeight: 40);
        UiTheme.AddColumn(_pages, "目次上の場所", nameof(DocInfo.Breadcrumb), 400, fillWeight: 60);
        UiTheme.AddColumn(_pages, "最終更新", nameof(DocInfo.MsDate), 90).DefaultCellStyle.Format = "yyyy-MM-dd";
        UiTheme.AddColumn(_pages, "状態", nameof(DocInfo.StateText), 100);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        UiTheme.ApplySplitRatio(split, 0.62, 120);
        split.Panel1.Controls.Add(_pages);
        _pageDetail.Dock = DockStyle.Fill;
        split.Panel2.Controls.Add(_pageDetail);
        split.Panel2.Controls.Add(_pageLink);
        _pageLink.Dock = DockStyle.Top;

        page.Controls.Add(split);
        page.Controls.Add(filter);
        _source.SelectedIndexChanged += (_, _) => Search();
        _onlyRemoved.CheckedChanged += (_, _) => Search();
        _onlyDetailed.CheckedChanged += (_, _) => Search();
        return page;
    }

    private TabPage BuildReleasesTab()
    {
        var page = new TabPage("リリース計画（新機能）") { Padding = new Padding(8), BackColor = UiTheme.Surface };
        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        _product.Margin = new Padding(0, 4, 0, 0);
        filter.Controls.AddRange([new Label { Text = "製品", AutoSize = true, Margin = new Padding(0, 7, 6, 0) }, _product, _onlyJapan]);

        UiTheme.AddColumn(_releases, "製品", nameof(ReleaseRow.Product), 190);
        UiTheme.AddColumn(_releases, "機能", nameof(ReleaseRow.Feature), 400, fillWeight: 100);
        UiTheme.AddColumn(_releases, "状態", nameof(ReleaseRow.Status), 170);
        UiTheme.AddColumn(_releases, "日本", nameof(ReleaseRow.Japan), 70);
        UiTheme.AddColumn(_releases, "リリース ウェーブ", nameof(ReleaseRow.Wave), 150);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        UiTheme.ApplySplitRatio(split, 0.58, 120);
        split.Panel1.Controls.Add(_releases);
        _releaseDetail.Dock = DockStyle.Fill;
        split.Panel2.Controls.Add(_releaseDetail);

        page.Controls.Add(split);
        page.Controls.Add(filter);
        _product.SelectedIndexChanged += (_, _) => Search();
        _onlyJapan.CheckedChanged += (_, _) => Search();
        return page;
    }

    private void LoadFilters()
    {
        try
        {
            _source.Items.Clear();
            _source.Items.Add(AllItems);
            foreach (var source in Services.Master.Sources)
            {
                _source.Items.Add(new SourceItem(source.Code, $"{source.Name}（{source.Code}）"));
            }

            _source.Items.Add(new SourceItem("DIRECT", "目次の外にあるページ（DIRECT）"));
            _source.SelectedIndex = 0;

            _product.Items.Clear();
            _product.Items.Add(AllItems);
            foreach (var product in Services.Specs.GetReleaseProducts())
            {
                _product.Items.Add(product);
            }

            _product.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            ShowError("検索条件を読み込めません", ex);
        }
    }

    private void Search()
    {
        if (!_loadedFilters)
        {
            return;
        }

        try
        {
            var keyword = _keyword.Text;
            if (_tabs.SelectedIndex == 0)
            {
                var source = (_source.SelectedItem as SourceItem)?.Code;
                var list = Services.Specs.SearchPages(keyword, source, _onlyRemoved.Checked, _onlyDetailed.Checked);
                _pages.DataSource = list;
                _count.Text = list.Count >= 500 ? "500 件以上（先頭 500 件を表示）" : $"{list.Count} 件";
                if (list.Count == 0)
                {
                    _pageDetail.Text = Services.Specs.GetLatestCompletedRun() is null
                        ? "最新仕様がまだ取得されていません。① 最新仕様の取込 で取得してください。"
                        : "該当するページはありません。";
                    _pageLink.Text = "";
                }
            }
            else
            {
                var product = _product.SelectedItem as string;
                var list = Services.Specs.SearchReleases(keyword, product == AllItems ? null : product, _onlyJapan.Checked)
                    .Select(r => new ReleaseRow(r)).ToList();
                _releases.DataSource = list;
                _count.Text = list.Count >= 500 ? "500 件以上（先頭 500 件を表示）" : $"{list.Count} 件";
                if (list.Count == 0)
                {
                    _releaseDetail.Text = "該当するリリース計画はありません。";
                }
            }
        }
        catch (Exception ex)
        {
            ShowError("検索できません", ex);
        }
    }

    private void ShowPage()
    {
        if (_pages.CurrentRow?.DataBoundItem is not DocInfo row)
        {
            return;
        }

        var info = Services.Specs.GetDocDetail(row.Key) ?? row;
        _pageLink.Text = info.Url;
        _pageLink.Tag = info.Url;

        var sb = new StringBuilder();
        sb.AppendLine($"■ {info.PageTitle ?? info.TocTitle}");
        sb.AppendLine($"目次上の場所: {info.Breadcrumb}");
        sb.AppendLine($"ページキー: {info.Key}");
        sb.AppendLine($"状態: {info.StateText}{(info.MsDate is { } d ? $" ／ 公式の最終更新 {d:yyyy-MM-dd}" : "")}{(info.PrevMsDate is { } p && p != info.MsDate ? $"（前回 {p:yyyy-MM-dd}）" : "")}");
        if (!string.IsNullOrEmpty(info.Description))
        {
            sb.AppendLine().AppendLine(info.Description);
        }

        if (info.Headings.Count > 0)
        {
            sb.AppendLine().AppendLine("■ 見出し");
            foreach (var heading in info.Headings)
            {
                sb.AppendLine((heading.Level == 3 ? "    ・" : "  ・") + heading.Text);
            }
        }

        if (info.Steps.Count > 0)
        {
            sb.AppendLine().AppendLine("■ 公式手順の抜粋");
            string? lastHeading = null;
            var number = 0;
            foreach (var step in info.Steps)
            {
                if (step.Heading != lastHeading)
                {
                    sb.AppendLine($"  〔{step.Heading}〕");
                    lastHeading = step.Heading;
                    number = 0;
                }

                sb.AppendLine($"   {++number}. {step.Text}");
            }
        }
        else if (info.DetailFetchedAt is null)
        {
            sb.AppendLine().AppendLine("（本文は取得していません。手順テンプレートが参照するページだけ本文を取得します）");
        }

        _pageDetail.Text = sb.ToString().Replace("\n", Environment.NewLine).Replace("\r\r", "\r");
    }

    private void ShowRelease()
    {
        if (_releases.CurrentRow?.DataBoundItem is not ReleaseRow row)
        {
            return;
        }

        var r = row.Source;
        var sb = new StringBuilder();
        sb.AppendLine($"■ {r.FeatureName}");
        sb.AppendLine($"製品: {r.ProductName} ／ 分野: {r.InvestmentArea} ／ 対象: {r.EnabledFor}");
        sb.AppendLine($"パブリック プレビュー: {r.PreviewDate:yyyy-MM-dd} {r.PreviewWave} ／ 一般提供: {r.GaDate:yyyy-MM-dd} {r.GaWave}");
        sb.AppendLine($"日本での提供: {r.JapanAvailability ?? "―"} ／ 日本語: {r.JapaneseAvailability ?? "―"}");
        if (!string.IsNullOrEmpty(r.BusinessValue))
        {
            sb.AppendLine().AppendLine("■ ビジネス価値").AppendLine(r.BusinessValue);
        }

        if (!string.IsNullOrEmpty(r.FeatureDetails))
        {
            sb.AppendLine().AppendLine("■ 機能の詳細").AppendLine(r.FeatureDetails);
        }

        _releaseDetail.Text = sb.ToString().Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
    }

    private sealed class SourceItem(string code, string text)
    {
        public string Code { get; } = code;

        public override string ToString() => text;
    }

    /// <summary>グリッド表示用（状態は今日を基準に文言化する）。</summary>
    private sealed class ReleaseRow(ReleaseFeature source)
    {
        public ReleaseFeature Source { get; } = source;
        public string Product => Source.ProductName;
        public string Feature => Source.FeatureName;
        public string Status => Source.StatusText(DateTime.Today);
        public string Japan => Source.JapanAvailability ?? "―";
        public string Wave => Source.GaWave ?? Source.PreviewWave ?? "";
    }
}
