using GHelper.UI;

namespace GHelper;

partial class Updates
{
    private static readonly Color Green = Color.FromArgb(92, 231, 158);
    private static readonly Color Blue = Color.FromArgb(113, 187, 255);
    private static readonly Color Red = Color.FromArgb(255, 114, 129);
    private static readonly Color Neutral = Color.FromArgb(188, 195, 216);
    private readonly Label summary = Caption();
    private readonly Label detail = Caption();
    private readonly Label pageNumber = Caption();
    private readonly RButton refresh = Command("Check now");
    private readonly RButton serial = Command("Device info");
    private readonly RButton previous = Command("Previous");
    private readonly RButton next = Command("Next");
    private readonly RButton[] tabs = [Command("All"), Command("Drivers"), Command("Firmware")];
    private readonly Label[] counts = [Caption(), Caption(), Caption(), Caption()];
    private readonly TableLayoutPanel rows = Grid(30, 17, 17, 18, 18);

    private static RButton Command(string text) => new()
    {
        Text = text, AccessibleName = text, Dock = DockStyle.Fill, Margin = new Padding(3),
        AutoEllipsis = true, BackColor = buttonMain, ForeColor = foreMain, UseVisualStyleBackColor = false
    };

    private static Label Caption(string text = "") => new()
    {
        Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = foreMain, Padding = new Padding(6, 0, 4, 0), AutoEllipsis = true, UseMnemonic = false
    };

    private static TableLayoutPanel Grid(params int[] widths)
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
            ColumnCount = widths.Length, RowCount = 1, GrowStyle = TableLayoutPanelGrowStyle.AddRows };
        foreach (int width in widths) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        return grid;
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        Text = "Driver & Firmware Center";
        ShowInTaskbar = false;
        ShowIcon = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(880, 570);
        Padding = new Padding(12, 6, 12, 8);
        var layout = Grid(100);
        layout.RowStyles.Clear();
        layout.RowCount = 7;
        foreach (int height in new[] { 46, 38, 44, 28, 0, 55, 44 })
            layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
        var heading = Grid(64, 17, 19);
        heading.Controls.AddRange([summary, serial, refresh]);
        var legend = Grid(25, 25, 27, 23);
        legend.Controls.AddRange(counts);
        var categories = Grid(34, 33, 33);
        categories.Controls.AddRange(tabs);
        var titles = Grid(30, 17, 17, 18, 18);
        foreach (string name in new[] { "Component", "Installed", "ASUS release", "Status", "Action" })
            titles.Controls.Add(Caption(name));
        var pager = Grid(24, 52, 24);
        pageNumber.TextAlign = ContentAlignment.MiddleCenter;
        pager.Controls.AddRange([previous, pageNumber, next]);
        layout.Controls.AddRange([heading, legend, categories, titles, rows, detail, pager]);
        Controls.Add(layout);
        ResumeLayout(true);
    }
}