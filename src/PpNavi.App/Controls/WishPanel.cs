using System.Drawing;
using System.Windows.Forms;
using PpNavi.Core.Models;

namespace PpNavi.App.Controls;

/// <summary>
/// 「希望」の入力欄。質問ごとにラベルとドロップダウンを並べ、選んでいる質問の説明を下に出す。
/// シナリオの初期値のまま・変更済みを色で見分けられるようにする。
/// </summary>
internal sealed class WishPanel : UserControl
{
    private readonly TableLayoutPanel _table = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        ColumnCount = 2,
        Padding = new Padding(0),
    };

    private readonly Label _help = new()
    {
        Dock = DockStyle.Fill,
        ForeColor = UiTheme.Muted,
        Font = UiTheme.BaseFont,
        Padding = new Padding(8, 8, 8, 8),
        BackColor = UiTheme.Panel,
    };

    private readonly Dictionary<string, (Label Label, ComboBox Combo, QuestionDef Question)> _rows = new(StringComparer.OrdinalIgnoreCase);
    private readonly ToolTip _toolTip = new() { AutoPopDelay = 20000 };
    private Dictionary<string, string> _presets = new(StringComparer.OrdinalIgnoreCase);
    private bool _suspend;

    public WishPanel()
    {
        Font = UiTheme.BaseFont;
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var helpHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        helpHost.Controls.Add(_help);
        Controls.Add(helpHost);
        Controls.Add(_table);
    }

    /// <summary>選択が変わった。</summary>
    public event EventHandler? ChoicesChanged;

    public void Initialize(MasterData master)
    {
        _suspend = true;
        _table.SuspendLayout();
        _table.Controls.Clear();
        _table.RowStyles.Clear();
        _rows.Clear();

        var row = 0;
        foreach (var question in master.Questions)
        {
            var label = new Label
            {
                Text = question.Text,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = UiTheme.BaseFont,
                Margin = new Padding(0, 3, 6, 3),
            };
            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Font = UiTheme.BaseFont,
                Margin = new Padding(0, 3, 0, 3),
                Tag = question.Code,
                AccessibleName = question.Text,
            };
            foreach (var choice in question.Choices)
            {
                combo.Items.Add(new ChoiceItem(choice));
            }

            combo.SelectedIndex = Math.Max(0, question.Choices.FindIndex(c => c.IsDefault));
            combo.SelectedIndexChanged += (_, _) => OnComboChanged(question);
            combo.Enter += (_, _) => ShowHelp(question);
            if (question.Help is not null)
            {
                _toolTip.SetToolTip(label, question.Help);
                _toolTip.SetToolTip(combo, question.Help);
            }

            _table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            _table.Controls.Add(label, 0, row);
            _table.Controls.Add(combo, 1, row);
            _rows[question.Code] = (label, combo, question);
            row++;
        }

        _table.ResumeLayout();
        _help.Text = "項目を選ぶと、ここに説明が出ます。［Premium］の付いた選択肢は追加ライセンスが必要です。";
        _suspend = false;
        UpdateMarks();
    }

    /// <summary>既定値に戻してから、指定の値（シナリオの初期値など）を入れる。</summary>
    public void Apply(IReadOnlyDictionary<string, string> values, bool asPresets)
    {
        _suspend = true;
        foreach (var (_, (_, combo, question)) in _rows)
        {
            var target = values.TryGetValue(question.Code, out var code) ? code : question.DefaultChoice?.Code;
            var index = question.Choices.FindIndex(c => string.Equals(c.Code, target, StringComparison.OrdinalIgnoreCase));
            combo.SelectedIndex = index >= 0 ? index : 0;
        }

        _presets = asPresets
            ? new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _suspend = false;
        UpdateMarks();
        ChoicesChanged?.Invoke(this, EventArgs.Empty);
    }

    public Dictionary<string, string> GetChoices()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, (_, combo, _)) in _rows)
        {
            if (combo.SelectedItem is ChoiceItem item)
            {
                map[code] = item.Choice.Code;
            }
        }

        return map;
    }

    private void OnComboChanged(QuestionDef question)
    {
        if (_suspend)
        {
            return;
        }

        ShowHelp(question);
        UpdateMarks();
        ChoicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowHelp(QuestionDef question)
    {
        var choice = (_rows[question.Code].Combo.SelectedItem as ChoiceItem)?.Choice;
        var text = $"【{question.Text}】 {question.Help}";
        if (choice?.AddsFeatures.Count > 0)
        {
            text += $"{Environment.NewLine}{Environment.NewLine}この選択肢を選ぶと、関係する機能群が手順書に自動で加わります。";
        }

        if (choice?.IsPremium == true)
        {
            text += $"{Environment.NewLine}［Premium］追加ライセンスが必要な選択肢です。";
        }

        _help.Text = text;
    }

    /// <summary>シナリオの初期値のままの項目は橙、変更した項目は太字で示す。</summary>
    private void UpdateMarks()
    {
        foreach (var (code, (label, combo, question)) in _rows)
        {
            var selected = (combo.SelectedItem as ChoiceItem)?.Choice.Code;
            if (_presets.TryGetValue(code, out var preset))
            {
                var same = string.Equals(preset, selected, StringComparison.OrdinalIgnoreCase);
                label.ForeColor = same ? UiTheme.PresetFore : UiTheme.Accent;
                label.Font = same ? UiTheme.BaseFont : UiTheme.BoldFont;
                label.Text = question.Text + (same ? "（初期値）" : "（変更）");
            }
            else
            {
                var isDefault = string.Equals(question.DefaultChoice?.Code, selected, StringComparison.OrdinalIgnoreCase);
                label.ForeColor = isDefault ? Color.FromArgb(31, 35, 40) : UiTheme.Accent;
                label.Font = isDefault ? UiTheme.BaseFont : UiTheme.BoldFont;
                label.Text = question.Text;
            }
        }
    }

    private sealed class ChoiceItem(ChoiceDef choice)
    {
        public ChoiceDef Choice { get; } = choice;

        public override string ToString() => Choice.Text + (Choice.IsPremium ? "　［Premium］" : "");
    }
}
