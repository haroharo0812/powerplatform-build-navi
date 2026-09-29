using System.Drawing;
using System.Windows.Forms;

namespace PpNavi.App;

/// <summary>画面全体で使う色とフォント、繰り返し使う部品の作り方。</summary>
internal static class UiTheme
{
    public static readonly Color Accent = Color.FromArgb(76, 66, 168);
    public static readonly Color AccentDark = Color.FromArgb(35, 35, 74);
    public static readonly Color AccentLight = Color.FromArgb(238, 236, 252);
    public static readonly Color Border = Color.FromArgb(214, 218, 228);
    public static readonly Color Surface = Color.White;
    public static readonly Color Panel = Color.FromArgb(247, 248, 251);
    public static readonly Color Muted = Color.FromArgb(100, 106, 118);
    public static readonly Color WarnFore = Color.FromArgb(176, 42, 42);
    public static readonly Color OkFore = Color.FromArgb(20, 120, 70);
    public static readonly Color PresetFore = Color.FromArgb(160, 98, 0);
    public static readonly Color Premium = Color.FromArgb(122, 63, 178);

    public static Font BaseFont { get; } = new("Yu Gothic UI", 9F);
    public static Font BoldFont { get; } = new("Yu Gothic UI", 9F, FontStyle.Bold);
    public static Font HeadingFont { get; } = new("Yu Gothic UI", 12F, FontStyle.Bold);
    public static Font SubHeadingFont { get; } = new("Yu Gothic UI", 10F, FontStyle.Bold);
    public static Font TitleFont { get; } = new("Yu Gothic UI", 14F, FontStyle.Bold);

    public static Label Heading(string text) => new()
    {
        Text = text,
        Font = HeadingFont,
        ForeColor = Accent,
        AutoSize = true,
        Margin = new Padding(0, 0, 0, 4),
    };

    public static Label Caption(string text, int maxWidth = 0) => new()
    {
        Text = text,
        Font = BaseFont,
        ForeColor = Muted,
        AutoSize = true,
        MaximumSize = maxWidth > 0 ? new Size(maxWidth, 0) : Size.Empty,
        Margin = new Padding(0, 2, 0, 6),
    };

    public static Button PrimaryButton(string text, int width = 160)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 34,

            // FlatStyle.Flat にすると BM_CLICK に反応しなくなり、自動操作・支援技術から押せない。Standard なら色も付く
            FlatStyle = FlatStyle.Standard,
            Font = BoldFont,
            UseVisualStyleBackColor = false,
            Margin = new Padding(0, 4, 8, 4),
        };

        // 色を自分で塗るボタンは、無効にしても見た目が変わらないので塗り分ける
        void ApplyColors()
        {
            button.BackColor = button.Enabled ? Accent : Color.FromArgb(206, 210, 220);
            button.ForeColor = button.Enabled ? Color.White : Color.FromArgb(118, 124, 132);
        }

        button.EnabledChanged += (_, _) => ApplyColors();
        ApplyColors();
        return button;
    }

    public static Button SecondaryButton(string text, int width = 120) => new()
    {
        Text = text,
        Width = width,
        Height = 30,
        FlatStyle = FlatStyle.System,
        Font = BaseFont,
        Margin = new Padding(0, 4, 6, 4),
    };

    public static GroupBox Group(string text) => new()
    {
        Text = text,
        Font = BoldFont,
        ForeColor = Accent,
        Padding = new Padding(10, 6, 10, 10),
    };

    public static TextBox ReadOnlyBox(bool multiline = false) => new()
    {
        ReadOnly = true,
        Multiline = multiline,
        BackColor = Panel,
        BorderStyle = BorderStyle.FixedSingle,
        Font = BaseFont,
        ForeColor = Color.FromArgb(31, 35, 40),
        ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
        WordWrap = true,
    };

    public static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoGenerateColumns = false,
            BackgroundColor = Surface,
            BorderStyle = BorderStyle.FixedSingle,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 28,
            EditMode = DataGridViewEditMode.EditProgrammatically,
            Font = BaseFont,
            MultiSelect = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        };

        grid.RowTemplate.Height = 24;
        grid.ColumnHeadersDefaultCellStyle.BackColor = AccentLight;
        grid.ColumnHeadersDefaultCellStyle.Font = BoldFont;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = AccentDark;
        grid.DefaultCellStyle.SelectionBackColor = Accent;
        grid.DefaultCellStyle.SelectionForeColor = Color.White;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 252);
        grid.EnableHeadersVisualStyles = false;
        return grid;
    }

    public static DataGridViewTextBoxColumn AddColumn(DataGridView grid, string header, string property,
        int width = 120, int fillWeight = 0, bool rightAligned = false)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            DataPropertyName = property,
            Name = property,
            Width = width,
            SortMode = DataGridViewColumnSortMode.Automatic,
        };

        if (fillWeight > 0)
        {
            column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            column.FillWeight = fillWeight;
        }

        if (rightAligned)
        {
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }

        grid.Columns.Add(column);
        return column;
    }

    /// <summary>
    /// SplitContainer の位置を割合で決める。生成直後は既定サイズなので、最初のサイズ確定時に一度だけ反映する
    /// （先に SplitterDistance や Panel1MinSize を入れると例外になることがある）。
    /// </summary>
    public static void ApplySplitRatio(SplitContainer container, double ratio, int minimum = 120)
    {
        void Apply(object? sender, EventArgs e)
        {
            var total = container.Orientation == Orientation.Vertical ? container.Width : container.Height;
            if (total <= minimum * 2)
            {
                return;
            }

            container.SizeChanged -= Apply;
            try
            {
                container.Panel1MinSize = minimum;
                container.Panel2MinSize = minimum;
                container.SplitterDistance = Math.Clamp((int)(total * ratio), minimum, total - minimum);
            }
            catch (InvalidOperationException)
            {
                // レイアウト確定前は設定できないことがあるので、そのときは既定位置のままにする
            }
        }

        container.SizeChanged += Apply;
    }

    /// <summary>SplitContainer の左（上）側を固定幅にする。</summary>
    public static void ApplySplitFixed(SplitContainer container, int distance, int minimum = 120)
    {
        void Apply(object? sender, EventArgs e)
        {
            var total = container.Orientation == Orientation.Vertical ? container.Width : container.Height;
            if (total <= distance + minimum)
            {
                return;
            }

            container.SizeChanged -= Apply;
            try
            {
                container.Panel1MinSize = Math.Min(minimum, distance);
                container.Panel2MinSize = minimum;
                container.SplitterDistance = distance;
            }
            catch (InvalidOperationException)
            {
            }
        }

        container.SizeChanged += Apply;
    }

    /// <summary>既定のブラウザーで URL を開く（http/https だけ）。</summary>
    public static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }
}
