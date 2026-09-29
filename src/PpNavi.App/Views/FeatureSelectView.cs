using System.Drawing;
using System.Windows.Forms;
using PpNavi.App.Controls;
using PpNavi.Core.Generation;
using PpNavi.Core.Models;
using PpNavi.Core.Services;

namespace PpNavi.App.Views;

/// <summary>
/// ② 機能群から選ぶ。Power Apps / Power Automate / Dynamics 365 / SharePoint リストなどを製品ごとの木で選び、
/// 希望（保存先・利用者・端末・環境・ライセンス…）を指定して構築手順書を作る。
/// </summary>
internal sealed class FeatureSelectView : ViewBase
{
    private readonly TreeView _tree = new()
    {
        Dock = DockStyle.Fill,
        CheckBoxes = true,
        HideSelection = false,
        ShowLines = true,
        FullRowSelect = true,
        ItemHeight = 24,
        BorderStyle = BorderStyle.FixedSingle,
    };

    private readonly TextBox _description = UiTheme.ReadOnlyBox(multiline: true);
    private readonly WishPanel _wishes = new() { Dock = DockStyle.Fill };
    private readonly TextBox _title = new() { Dock = DockStyle.Fill, PlaceholderText = "空欄なら自動で付けます（例: キャンバス アプリ・クラウド フロー 構築手順書）" };
    private readonly Label _preview = new() { Dock = DockStyle.Fill, ForeColor = UiTheme.AccentDark, Padding = new Padding(8, 6, 8, 6), BackColor = UiTheme.AccentLight };
    private readonly Button _create = UiTheme.PrimaryButton("構築手順を作成", 200);
    private readonly Button _clear = UiTheme.SecondaryButton("選択をすべて外す", 140);
    private bool _loaded;
    private bool _checking;

    public FeatureSelectView(AppServices services, AppState state) : base(services, state)
    {
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
        UiTheme.ApplySplitRatio(split, 0.42, 320);
        split.Panel1.Controls.Add(BuildFeatureArea());
        split.Panel2.Controls.Add(BuildWishArea());
        split.Panel2.Padding = new Padding(10, 0, 0, 0);

        Controls.Add(split);
        Controls.Add(HeaderPanel("② 機能群から選ぶ",
            "作りたいものに使う機能群（Power Apps・Power Automate・Dynamics 365・SharePoint リストなど）にチェックを入れ、右側で希望を選んでください。"
            + "希望によって必要な機能群は自動で加わり（例: 保存先に Dataverse → Dataverse の章）、条件に合う手順だけが手順書に入ります。"));

        _tree.AfterCheck += OnAfterCheck;
        _tree.AfterSelect += (_, e) => ShowDescription(e.Node);
        _wishes.ChoicesChanged += (_, _) => UpdatePreview();
        _create.Click += (_, _) => CreateGuide();
        _clear.Click += (_, _) =>
        {
            foreach (TreeNode brand in _tree.Nodes)
            {
                brand.Checked = false;
            }
        };
    }

    public override void OnActivated()
    {
        if (_loaded)
        {
            return;
        }

        LoadMaster();
        _loaded = true;
    }

    private Control BuildFeatureArea()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 68));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 32));

        layout.Controls.Add(new Label { Text = "機能群（複数選べます）", AutoSize = true, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 0, 0, 4) }, 0, 0);
        _tree.Font = UiTheme.BaseFont;
        layout.Controls.Add(_tree, 0, 1);
        layout.Controls.Add(new Label { Text = "説明とライセンス", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 8, 0, 4) }, 0, 2);
        _description.Dock = DockStyle.Fill;
        layout.Controls.Add(_description, 0, 3);
        return layout;
    }

    private Control BuildWishArea()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(new Label { Text = "希望（構築の前提）", AutoSize = true, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 0, 0, 4) }, 0, 0);
        layout.Controls.Add(_wishes, 0, 1);
        layout.Controls.Add(new Label { Text = "手順書の表題（任意）", AutoSize = true, Font = UiTheme.BoldFont, Margin = new Padding(0, 8, 0, 2) }, 0, 2);
        layout.Controls.Add(_title, 0, 3);
        _preview.Margin = new Padding(0, 6, 0, 0);
        layout.Controls.Add(_preview, 0, 4);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.Add(_create);
        buttons.Controls.Add(_clear);
        layout.Controls.Add(buttons, 0, 5);
        return layout;
    }

    private void LoadMaster()
    {
        try
        {
            var master = Services.Master;
            _tree.BeginUpdate();
            _tree.Nodes.Clear();
            foreach (var group in master.Features.Where(f => f.Selectable).GroupBy(f => f.Brand))
            {
                var brandNode = new TreeNode(group.Key) { NodeFont = UiTheme.BoldFont, Tag = group.Key };
                foreach (var feature in group)
                {
                    var text = feature.Name + (feature.IsPremium ? "　［Premium］" : "");
                    brandNode.Nodes.Add(new TreeNode(text) { Tag = feature, ForeColor = feature.IsPremium ? UiTheme.Premium : Color.FromArgb(31, 35, 40) });
                }

                _tree.Nodes.Add(brandNode);
            }

            _tree.ExpandAll();
            _tree.EndUpdate();
            if (_tree.Nodes.Count > 0)
            {
                _tree.SelectedNode = _tree.Nodes[0];
                _tree.Nodes[0].EnsureVisible();
            }

            _wishes.Initialize(master);
            UpdatePreview();
        }
        catch (Exception ex)
        {
            ShowError("マスタを読み込めません", ex);
        }
    }

    /// <summary>親（製品）を付け外しすると子もそろえ、子の状態から親の状態を決める。</summary>
    private void OnAfterCheck(object? sender, TreeViewEventArgs e)
    {
        if (_checking || e.Node is null)
        {
            return;
        }

        _checking = true;
        try
        {
            if (e.Node.Tag is string)
            {
                foreach (TreeNode child in e.Node.Nodes)
                {
                    child.Checked = e.Node.Checked;
                }
            }
            else if (e.Node.Parent is { } parent)
            {
                parent.Checked = parent.Nodes.Cast<TreeNode>().All(n => n.Checked);
            }
        }
        finally
        {
            _checking = false;
        }

        UpdatePreview();
    }

    private void ShowDescription(TreeNode? node)
    {
        if (node?.Tag is FeatureDef feature)
        {
            var requires = feature.Requires.Select(r => Services.Master.FindFeature(r)).Where(f => f is not null).Select(f => GuideBuilder.DisplayName(f!)).ToList();
            _description.Text = $"■ {GuideBuilder.DisplayName(feature)}{(feature.IsPremium ? "［Premium］" : "")}{Environment.NewLine}{feature.Summary}"
                                + $"{Environment.NewLine}{Environment.NewLine}■ ライセンス{Environment.NewLine}{feature.LicenseNote}"
                                + (requires.Count > 0 ? $"{Environment.NewLine}{Environment.NewLine}■ 前提（自動で加わります）{Environment.NewLine}{string.Join("、", requires)}" : "");
        }
        else if (node?.Tag is string brand)
        {
            var features = Services.Master.Features.Where(f => f.Selectable && f.Brand == brand).ToList();
            _description.Text = $"■ {brand}{Environment.NewLine}" + string.Join(Environment.NewLine, features.Select(f => "・" + f.Name + " … " + f.Summary));
        }
    }

    private List<FeatureDef> CheckedFeatures() =>
        _tree.Nodes.Cast<TreeNode>().SelectMany(b => b.Nodes.Cast<TreeNode>())
            .Where(n => n.Checked && n.Tag is FeatureDef)
            .Select(n => (FeatureDef)n.Tag!)
            .ToList();

    private GuideSelection CurrentSelection()
    {
        var selection = new GuideSelection { Mode = GuideSelection.FeatureMode, Title = _title.Text };
        selection.Features.AddRange(CheckedFeatures().Select(f => f.Code));
        foreach (var (question, choice) in _wishes.GetChoices())
        {
            selection.Choices[question] = choice;
        }

        return selection;
    }

    /// <summary>作る前に、どんな手順書になるかを概算で見せる（DB を使わない軽い計算）。</summary>
    private void UpdatePreview()
    {
        var selection = CurrentSelection();
        if (selection.Features.Count == 0)
        {
            _preview.Text = "機能群を 1 つ以上選ぶと、ここに手順書の概要が出ます。";
            _create.Enabled = false;
            return;
        }

        try
        {
            var guide = new GuideBuilder(Services.Master).Build(selection, EmptySpecSnapshot.Instance, DateTime.Now);
            var added = guide.Features.Where(f => f.Reason != "選択" && f.Code != FeatureDef.CommonCode).Select(f => f.Name).ToList();
            var warnings = guide.Notices.Count(n => !n.Message.StartsWith("最新仕様データがまだ", StringComparison.Ordinal));
            _preview.Text = $"できあがる手順書: {guide.Chapters.Count} 章 {guide.StepCount} 手順・作業時間の目安 約 {guide.TotalMinutes / 60.0:0.#} 時間・注意 {warnings} 件"
                            + (added.Count > 0 ? $"{Environment.NewLine}自動で加わる機能群: {string.Join("、", added)}" : "");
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
        try
        {
            Cursor = Cursors.WaitCursor;
            var guide = Services.CreateGuide(CurrentSelection());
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
