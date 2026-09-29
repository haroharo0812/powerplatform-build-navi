using System.Drawing;
using System.Windows.Forms;
using PpNavi.App.Controls;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Services;

namespace PpNavi.App.Views;

/// <summary>
/// ③ シナリオから選ぶ。「経費精算の申請・承認」などの業務シナリオを選ぶと、使う機能群と希望の初期値が入り、
/// シナリオ固有の手順（リストの列設計・承認経路など）を含めた構築手順書を作る。希望は変更できる。
/// </summary>
internal sealed class ScenarioSelectView : ViewBase
{
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        BorderStyle = BorderStyle.FixedSingle,
    };

    private readonly Label _name = new() { AutoSize = true, Font = UiTheme.TitleFont, ForeColor = UiTheme.AccentDark, Margin = new Padding(0, 0, 0, 4) };
    private readonly Label _category = new() { AutoSize = true, ForeColor = Color.White, BackColor = UiTheme.Accent, Padding = new Padding(6, 2, 6, 2), Margin = new Padding(0, 0, 0, 6) };
    private readonly TextBox _summary = UiTheme.ReadOnlyBox(multiline: true);
    private readonly FlowLayoutPanel _features = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 4) };
    private readonly WishPanel _wishes = new() { Dock = DockStyle.Fill };
    private readonly Label _preview = new() { Dock = DockStyle.Fill, ForeColor = UiTheme.AccentDark, Padding = new Padding(8, 6, 8, 6), BackColor = UiTheme.AccentLight };
    private readonly Button _create = UiTheme.PrimaryButton("このシナリオで構築手順を作成", 260);
    private readonly Button _reset = UiTheme.SecondaryButton("希望を初期値に戻す", 150);
    private readonly Button _findCandidates = UiTheme.SecondaryButton("公開情報から候補を探す…", 190);
    private readonly Button _deleteCustom = UiTheme.SecondaryButton("追加したシナリオを削除", 170);
    private readonly LinkLabel _sourceLink = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
    private ScenarioDef? _current;
    private bool _loaded;

    public ScenarioSelectView(AppServices services, AppState state) : base(services, state)
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        UiTheme.ApplySplitRatio(split, 0.36, 300);
        split.Panel1.Controls.Add(_list);
        split.Panel2.Controls.Add(BuildDetail());
        split.Panel2.Padding = new Padding(12, 0, 0, 0);

        Controls.Add(split);
        Controls.Add(HeaderPanel("③ シナリオから選ぶ",
            "業務効率化例などのシナリオを選ぶと、使う機能群と希望の初期値が自動で入ります（橙色＝シナリオの初期値）。"
            + "希望は自社の事情に合わせて変えられます。シナリオ固有の手順（リストの列設計、承認経路、通知の組み方など）も手順書に入ります。"));

        _list.Columns.Add("シナリオ", 250);
        _list.Columns.Add("使う機能群", 330);
        _list.Font = UiTheme.BaseFont;
        _list.SelectedIndexChanged += (_, _) => SelectScenario();
        _list.DoubleClick += (_, _) => CreateGuide();
        _wishes.ChoicesChanged += (_, _) => UpdatePreview();
        _create.Click += (_, _) => CreateGuide();
        _findCandidates.Click += (_, _) => State.RequestTab(5);
        _deleteCustom.Click += (_, _) => DeleteCustom();
        _sourceLink.LinkClicked += (_, _) => UiTheme.OpenUrl(_current?.SourceUrl);
        state.ScenariosChanged += (_, _) => _loaded = false;
        _reset.Click += (_, _) =>
        {
            if (_current is not null)
            {
                _wishes.Apply(_current.Presets, asPresets: true);
            }
        };
    }

    public override void OnActivated()
    {
        if (_loaded)
        {
            return;
        }

        LoadScenarios();
        _loaded = true;
    }

    private Control BuildDetail()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(_category, 0, 0);
        layout.Controls.Add(_name, 0, 1);
        _summary.Dock = DockStyle.Fill;
        var summaryHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        summaryHost.Controls.Add(_summary);
        summaryHost.Controls.Add(_sourceLink);
        layout.Controls.Add(summaryHost, 0, 2);
        layout.Controls.Add(new Label { Text = "使う機能群", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 8, 0, 0) }, 0, 3);
        layout.Controls.Add(_features, 0, 4);
        layout.Controls.Add(new Label { Text = "希望（シナリオの初期値から変更できます）", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 6, 0, 4) }, 0, 5);
        layout.Controls.Add(_wishes, 0, 6);
        _preview.Margin = new Padding(0, 6, 0, 0);
        layout.Controls.Add(_preview, 0, 7);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.Add(_create);
        buttons.Controls.Add(_reset);
        buttons.Controls.Add(_deleteCustom);
        buttons.Controls.Add(_findCandidates);
        layout.Controls.Add(buttons, 0, 8);
        return layout;
    }

    private void LoadScenarios()
    {
        try
        {
            var master = Services.Master;
            _wishes.Initialize(master);
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Groups.Clear();
            foreach (var group in master.Scenarios.GroupBy(s => s.Category))
            {
                var listGroup = new ListViewGroup(group.Key, group.Key);
                _list.Groups.Add(listGroup);
                foreach (var scenario in group)
                {
                    var features = string.Join("・", scenario.Features.Select(f => master.FindFeature(f)).Where(f => f is not null).Select(f => ShortName(f!)));
                    var item = new ListViewItem([scenario.IsCustom ? scenario.Name + "（追加）" : scenario.Name, features], listGroup) { Tag = scenario };
                    _list.Items.Add(item);
                }
            }

            _list.EndUpdate();
            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
                _list.Items[0].Focused = true;
            }
        }
        catch (Exception ex)
        {
            ShowError("シナリオを読み込めません", ex);
        }
    }

    private static string ShortName(FeatureDef feature)
    {
        var name = GuideBuilder.DisplayName(feature);
        var index = name.IndexOf('（');
        return index > 0 ? name[..index] : name;
    }

    private void SelectScenario()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not ScenarioDef scenario)
        {
            return;
        }

        _current = scenario;
        var master = Services.Master;
        _category.Text = scenario.Category;
        _name.Text = scenario.Name;
        _summary.Text = scenario.Summary + (scenario.Effect is null ? "" : $"{Environment.NewLine}{Environment.NewLine}期待できる効果: {scenario.Effect}");
        if (scenario.SourceUrl is not null)
        {
            var label = "出典: " + (scenario.SourceTitle ?? scenario.SourceUrl);
            _sourceLink.Text = label + $"（{scenario.SourceName}{(scenario.SourceDate is { } d ? $"・{d:yyyy-MM-dd} 更新" : "")}）  " + scenario.SourceUrl;
            _sourceLink.LinkArea = new LinkArea(0, label.Length);
            _sourceLink.Visible = true;
        }
        else
        {
            _sourceLink.Visible = false;
        }

        _deleteCustom.Visible = scenario.IsCustom;

        _features.SuspendLayout();
        _features.Controls.Clear();
        foreach (var feature in scenario.Features.Select(f => master.FindFeature(f)).Where(f => f is not null))
        {
            _features.Controls.Add(new Label
            {
                Text = GuideBuilder.DisplayName(feature!) + (feature!.IsPremium ? "［Premium］" : ""),
                AutoSize = true,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(6, 3, 6, 3),
                Margin = new Padding(0, 2, 6, 2),
                BackColor = feature.IsPremium ? Color.FromArgb(245, 238, 252) : UiTheme.Panel,
                ForeColor = feature.IsPremium ? UiTheme.Premium : Color.FromArgb(31, 35, 40),
            });
        }

        _features.ResumeLayout();
        _wishes.Apply(scenario.Presets, asPresets: true);
        UpdatePreview();
    }

    /// <summary>候補から追加したシナリオを消す（seed のシナリオは消せない）。元の候補は「未追加」に戻る。</summary>
    private void DeleteCustom()
    {
        if (_current is not { IsCustom: true } scenario)
        {
            return;
        }

        if (MessageBox.Show(this, $"追加したシナリオ「{scenario.Name}」を削除します。元の候補は ⑥ で「未追加」に戻ります。よろしいですか？",
                "シナリオの削除", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            Services.Candidates.DeleteScenario(scenario.Code);
            Services.InvalidateMaster();
            State.NotifyScenariosChanged();
            _current = null;
            LoadScenarios();
            _loaded = true;
            SetStatus($"シナリオ「{scenario.Name}」を削除しました。");
        }
        catch (Exception ex)
        {
            ShowError("シナリオを削除できません", ex);
        }
    }

    private GuideSelection? CurrentSelection()
    {
        if (_current is null)
        {
            return null;
        }

        var selection = new GuideSelection { Mode = GuideSelection.ScenarioMode, ScenarioCode = _current.Code };
        foreach (var (question, choice) in _wishes.GetChoices())
        {
            selection.Choices[question] = choice;
        }

        return selection;
    }

    private void UpdatePreview()
    {
        var selection = CurrentSelection();
        if (selection is null)
        {
            _preview.Text = "左の一覧からシナリオを選んでください。";
            _create.Enabled = false;
            return;
        }

        try
        {
            var guide = new GuideBuilder(Services.Master).Build(selection, EmptySpecSnapshot.Instance, DateTime.Now);
            var scenarioSteps = guide.AllSteps.Count(s => s.IsScenarioStep);
            var added = guide.Features.Where(f => f.Reason.StartsWith("希望", StringComparison.Ordinal) || f.Reason.EndsWith("前提", StringComparison.Ordinal)).Select(f => f.Name).ToList();
            var warnings = guide.Notices.Count(n => !n.Message.StartsWith("最新仕様データがまだ", StringComparison.Ordinal));
            _preview.Text = $"できあがる手順書: {guide.Chapters.Count} 章 {guide.StepCount} 手順（うちシナリオ固有 {scenarioSteps}）・約 {guide.TotalMinutes / 60.0:0.#} 時間・注意 {warnings} 件"
                            + (added.Count > 0 ? $"{Environment.NewLine}希望により加わる機能群: {string.Join("、", added)}" : "");
            _create.Enabled = true;
        }
        catch (Exception ex)
        {
            _preview.Text = ex.Message;
            _create.Enabled = false;
        }
    }

    private void CreateGuide()
    {
        var selection = CurrentSelection();
        if (selection is null)
        {
            return;
        }

        try
        {
            Cursor = Cursors.WaitCursor;
            var guide = Services.CreateGuide(selection);
            SetStatus($"手順書「{guide.Title}」を作成しました（{guide.StepCount} 手順）。");
            State.NotifyGuideCreated(guide.GuideId);
        }
        catch (Exception ex)
        {
            ShowError("手順書を作成できません", ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }
}
