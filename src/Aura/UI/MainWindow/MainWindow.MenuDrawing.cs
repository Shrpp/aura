namespace Aura;

/// <summary>
/// How the menus look. Windows still opens them, moves through them with the keyboard and reads
/// them aloud. Aura only draws them.
/// </summary>
internal sealed partial class MainWindow
{
    private const float MenuPadding = 6;
    private const float MenuRowHeight = 36;
    private const float MenuSeparatorHeight = 11;
    private const float MenuHeaderHeight = 62;
    private const float MenuHeaderCover = 44;
    private const float MenuMinWidth = 224;
    private const float MenuMaxWidth = 320;
    private const float MenuTextSize = 14;

    // Windows rounds the menu by 8, so the highlight inside it is a little less round.
    private const float MenuHighlightRadius = 6;

    /// <summary>One line of a menu. Without an action it separates two groups.</summary>
    private sealed record MenuEntry(
        string Text,
        Action Action = null,
        string Icon = "",
        string Cover = ""
    )
    {
        internal static readonly MenuEntry Separator = new("");

        internal bool HasPicture => Icon != "" || Cover != "";
    }

    /// <summary>What the menu acts on, shown above its actions.</summary>
    private sealed record MenuHeader(string Title, string Detail, string Cover, string Icon);

    private ContextMenuStrip CreateMenu()
    {
        var menu = new FloatingMenu
        {
            Renderer = new MenuRenderer(this),
            ShowImageMargin = false,
            BackColor = ToColor(MenuColor),
        };
        menu.HandleCreated += (s, e) => RoundWindow(menu.Handle);
        return menu;
    }

    private sealed class FloatingMenu : ContextMenuStrip
    {
        private const int ToolWindow = 0x80;

        /// <summary>Windows does not give a button of the taskbar to a tool window.</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                var settings = base.CreateParams;
                settings.ExStyle |= ToolWindow;
                return settings;
            }
        }
    }

    private void FillMenu(
        ContextMenuStrip menu,
        IReadOnlyList<MenuEntry> entries,
        MenuHeader header = null
    )
    {
        menu.SuspendLayout();
        menu.Items.Clear();
        // Texts line up even when only some lines have a picture.
        float textX = entries.Any(entry => entry.HasPicture) ? 42 : 12;
        float width = MenuMinWidth;
        using (var graphics = CreateGraphics())
            DrawOn(graphics, () =>
            {
                foreach (var entry in entries)
                    width = Math.Max(width, textX + MeasureText(entry.Text, MenuTextSize) + 20);
            });
        // The lines reach both edges, and what they draw stays inside the margin.
        int menuWidth = ToPixels(Math.Min(width, MenuMaxWidth) + 2 * MenuPadding);
        // Windows would measure the texts by itself and cut them. No height means no limit.
        menu.MinimumSize = menu.MaximumSize = new Size(menuWidth, 0);
        if (header != null)
        {
            Add(new ToolStripLabel(header.Title), MenuHeaderHeight, header);
            Add(new ToolStripSeparator(), MenuSeparatorHeight, null);
        }
        foreach (var entry in entries)
            if (entry.Action == null)
                Add(new ToolStripSeparator(), MenuSeparatorHeight, null);
            else
                Add(
                    new ToolStripMenuItem(entry.Text.Replace("&", "&&"), null, (s, e) =>
                        ExecuteAndReport(entry.Action)
                    ),
                    MenuRowHeight,
                    new MenuRow(entry, textX)
                );
        // Windows ignores the padding of a menu, but not the margins of its lines.
        int edge = ToPixels(MenuPadding - 2);
        menu.Items[0].Margin += new Padding(0, edge, 0, 0);
        menu.Items[^1].Margin += new Padding(0, 0, 0, edge);
        menu.ResumeLayout();

        void Add(ToolStripItem item, float height, object content)
        {
            item.AutoSize = false;
            item.Margin = Padding.Empty;
            item.Size = new Size(menuWidth, ToPixels(height));
            item.Tag = content;
            menu.Items.Add(item);
        }
    }

    private sealed record MenuRow(MenuEntry Entry, float TextX);

    /// <summary>Draws outside the window with the same tools, sizes and units.</summary>
    private void DrawOn(Graphics graphics, Action draw)
    {
        var previous = _graphics;
        var state = graphics.Save();
        try
        {
            _graphics = graphics;
            graphics.ScaleTransform(_uiScale, _uiScale);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextHint;
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            draw();
        }
        finally
        {
            graphics.Restore(state);
            _graphics = previous;
        }
    }

    private void DrawMenuRow(MenuRow row, float width, bool isSelected)
    {
        if (isSelected)
            FillGlass(0, 1, width, MenuRowHeight - 2, .1f, MenuHighlightRadius);
        var (entry, textX) = row;
        const float middle = MenuRowHeight / 2;
        if (entry.Cover != "")
            DrawCover(entry.Cover, 9, middle - 12, 24);
        else if (entry.Icon != "")
            DrawIcon(
                entry.Icon,
                21,
                middle,
                15,
                entry.Icon == Icons.HeartFilled ? AccentColor
                    : isSelected ? InkColor
                    : MutedColor
            );
        DrawLabel(entry.Text, textX, 0, width - textX - 12, MenuRowHeight, MenuTextSize);
    }

    private void DrawMenuHeader(MenuHeader header, float width)
    {
        const float coverY = (MenuHeaderHeight - MenuHeaderCover) / 2;
        const float textX = 8 + MenuHeaderCover + 12;
        float textWidth = width - textX - 10;
        DrawCover(header.Cover, 8, coverY, MenuHeaderCover, header.Icon);
        bool hasDetail = !string.IsNullOrEmpty(header.Detail);
        DrawLabel(
            header.Title,
            textX,
            hasDetail ? coverY + 2 : coverY,
            textWidth,
            hasDetail ? 21 : MenuHeaderCover,
            15,
            InkColor,
            1
        );
        if (hasDetail)
            DrawLabel(header.Detail, textX, coverY + 23, textWidth, 19, 13, MutedColor);
    }

    private sealed class MenuRenderer(MainWindow window) : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) =>
            e.Graphics.Clear(ToColor(MenuColor));

        // Windows draws the edge together with the round corners.
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

        // The text is drawn with the rest of the line.
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) =>
            Draw(e, width =>
            {
                if (e.Item.Tag is MenuRow row)
                    window.DrawMenuRow(row, width, e.Item.Selected);
            });

        protected override void OnRenderLabelBackground(ToolStripItemRenderEventArgs e) =>
            Draw(e, width =>
            {
                if (e.Item.Tag is MenuHeader header)
                    window.DrawMenuHeader(header, width);
            });

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) =>
            Draw(e, width => window.DrawRule(10, MenuSeparatorHeight / 2, width - 20, .09f));

        private void Draw(ToolStripItemRenderEventArgs e, Action<float> draw) =>
            window.DrawOn(e.Graphics, () =>
            {
                // Windows moves the lines that are not actions to the right.
                float left = MenuPadding - e.Item.Bounds.Left / window._uiScale;
                window._graphics.TranslateTransform(left, 0);
                draw(e.ToolStrip.Width / window._uiScale - 2 * MenuPadding);
            });
    }
}
