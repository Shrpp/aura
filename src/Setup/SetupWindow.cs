namespace Aura;

/// <summary>The only window of the setup and of the uninstaller.</summary>
internal sealed class SetupWindow : Form
{
    private const int DesignWidth = 560;
    private const int DesignHeight = 380;
    private const int Edge = 48;
    private const int TextWidth = DesignWidth - 2 * Edge;
    private const string Documents = "https://github.com/Shrpp/aura/blob/main/";

    private static readonly Color Ink = Color.White;
    private static readonly Color Muted = Color.FromArgb(166, 166, 172);

    private enum Step
    {
        Ready,
        Working,
        Done,
        Failed,
    }

    private readonly bool _installs;
    private readonly float _scale;
    private readonly List<(RectangleF Area, Action Action)> _hitAreas = [];
    private Point _pointer;
    private Step _step;
    private float _progress;
    private bool _deletesData;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr window,
        int attribute,
        ref int value,
        int size
    );

    internal SetupWindow(bool installs)
    {
        _installs = installs;
        Text = installs ? Translate("Install Aura") : Translate("Uninstall Aura");
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 10, 12);
        DoubleBuffered = true;
        _scale = DeviceDpi / 96f;
        ClientSize = new((int)(DesignWidth * _scale), (int)(DesignHeight * _scale));
    }

    private Action MainAction =>
        _step switch
        {
            Step.Working => null,
            Step.Done when _installs => OpenAuraAndClose,
            Step.Done => Close,
            _ => Start,
        };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11 rounds the window. Windows 10 ignores the request.
        const int roundCornersAttribute = 33;
        int corners = 2;
        _ = DwmSetWindowAttribute(Handle, roundCornersAttribute, ref corners, sizeof(int));
    }

    private void OpenAuraAndClose()
    {
        Installer.OpenAura();
        Close();
    }

    private async void Start()
    {
        _step = Step.Working;
        _progress = 0;
        Invalidate();
        var progress = new Progress<float>(part =>
        {
            _progress = part;
            Invalidate();
        });
        try
        {
            await Task.Run(() =>
            {
                if (_installs)
                    Installer.Install(((IProgress<float>)progress).Report);
                else
                    Installer.Uninstall(_deletesData);
            });
            _step = Step.Done;
        }
        catch (Exception ex) when (Installer.IsExpected(ex))
        {
            _step = Step.Failed;
        }
        Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Half a copy would not open.
        e.Cancel = _step == Step.Working && e.CloseReason == CloseReason.UserClosing;
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (keys == Keys.Enter)
            MainAction?.Invoke();
        else if (keys == Keys.Escape)
            Close();
        else
            return base.ProcessCmdKey(ref message, keys);
        return true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _pointer = e.Location;
        Cursor = _hitAreas.Any(hit => hit.Area.Contains(_pointer)) ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        var action = _hitAreas.LastOrDefault(hit => hit.Area.Contains(e.Location)).Action;
        if (action != null)
        {
            action();
            return;
        }
        // The rest of the window moves it, as a title bar would.
        const int titleBarPress = 0xA1;
        const int titleBar = 2;
        Capture = false;
        var message = Message.Create(Handle, titleBarPress, (IntPtr)titleBar, IntPtr.Zero);
        WndProc(ref message);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.ScaleTransform(_scale, _scale);
        _hitAreas.Clear();
        Artwork.DrawLogo(graphics, Edge, 48, 34, Ink);
        Artwork.DrawWordmark(graphics, Edge + 52, 54, 22, Ink);
        if (_step != Step.Working)
            DrawClose(graphics);
        var (title, detail) = GetTexts();
        DrawText(graphics, title, Typeface.Bold, 30, Ink, Edge, 122, TextWidth);
        DrawText(graphics, detail, Typeface.Regular, 15, Muted, Edge, 168, TextWidth);
        if (_step == Step.Working)
            DrawProgress(graphics);
        else
            DrawActions(graphics);
    }

    private (string Title, string Detail) GetTexts() =>
        (_step, _installs) switch
        {
            (Step.Ready, true) => (
                Translate("Install Aura"),
                Translate("It includes everything it needs. It takes about 180 MB on this PC.")
            ),
            (Step.Working, true) => (
                Translate("Installing…"),
                Translate("If Aura was open, it closes first.")
            ),
            (Step.Done, true) => (
                Translate("Aura is ready"),
                Translate("It is on your desktop and in the Start menu.")
            ),
            (Step.Ready, false) => (
                Translate("Uninstall Aura"),
                Translate("Aura and its shortcuts leave this PC.")
            ),
            (Step.Working, false) => (
                Translate("Uninstalling…"),
                Translate("If Aura was open, it closes first.")
            ),
            (Step.Done, false) => (
                Translate("Aura is gone"),
                Translate("You can install it again whenever you want.")
            ),
            _ => (
                Translate("It could not finish"),
                Translate("Close Aura, check that there is free space and try again.")
            ),
        };

    private void DrawActions(Graphics graphics)
    {
        string label = _step switch
        {
            Step.Failed => Translate("Try again"),
            Step.Done => _installs ? Translate("Open Aura") : Translate("Close"),
            _ => _installs ? Translate("Install") : Translate("Uninstall"),
        };
        DrawButton(graphics, label, Edge, 276);
        if (_step != Step.Ready)
            return;
        if (!_installs)
        {
            DrawDataChoice(graphics);
            return;
        }
        string consent = Translate("By installing it you accept:");
        const int y = 228;
        DrawText(graphics, consent, Typeface.Regular, 13, Muted, Edge, y, TextWidth);
        float x = Edge + Measure(graphics, consent, Typeface.Regular, 13) + 10;
        x = DrawLink(graphics, Translate("Terms of use"), x, y, "TERMS.md");
        DrawLink(graphics, Translate("Privacy"), x + 18, y, "PRIVACY.md");
    }

    private void DrawDataChoice(Graphics graphics)
    {
        const int y = 224;
        const int size = 20;
        string label = Translate("Also delete my session and my settings");
        using var box = CreateRoundedRect(Edge, y, size, size, 6);
        using var pen = new Pen(_deletesData ? Ink : Muted, 1.5f);
        using var fill = new SolidBrush(Ink);
        if (_deletesData)
            graphics.FillPath(fill, box);
        graphics.DrawPath(pen, box);
        if (_deletesData)
        {
            using var check = new Pen(BackColor, 2.4f);
            graphics.DrawLines(
                check,
                [
                    new PointF(Edge + 5, y + 10),
                    new PointF(Edge + 9, y + 14),
                    new PointF(Edge + 15, y + 6),
                ]
            );
        }
        DrawText(graphics, label, Typeface.Regular, 14, Ink, Edge + 32, y + 1, TextWidth);
        AddHitArea(Edge, y - 8, TextWidth, size + 16, () =>
        {
            _deletesData = !_deletesData;
            Invalidate();
        });
    }

    private void DrawButton(Graphics graphics, string label, float x, float y)
    {
        const float height = 46;
        float textWidth = Measure(graphics, label, Typeface.SemiBold, 15);
        float width = textWidth + 56;
        bool isHovered = AddHitArea(x, y, width, height, MainAction);
        using var shape = CreateRoundedRect(x, y, width, height, height / 2);
        using var brush = new SolidBrush(isHovered ? Color.FromArgb(222, 222, 226) : Ink);
        graphics.FillPath(brush, shape);
        DrawText(graphics, label, Typeface.SemiBold, 15, BackColor, x + 28, y + 13, width);
    }

    private float DrawLink(Graphics graphics, string label, float x, float y, string document)
    {
        float width = Measure(graphics, label, Typeface.SemiBold, 13);
        bool isHovered = AddHitArea(x - 4, y - 8, width + 8, 34, () => OpenDocument(document));
        DrawText(graphics, label, Typeface.SemiBold, 13, Ink, x, y, width + 10);
        using var line = new SolidBrush(isHovered ? Ink : Color.FromArgb(100, Ink));
        graphics.FillRectangle(line, x, y + 19, width, 1);
        return x + width;
    }

    private static void OpenDocument(string name) =>
        Process.Start(new ProcessStartInfo(Documents + name) { UseShellExecute = true })?.Dispose();

    private void DrawClose(Graphics graphics)
    {
        const float x = DesignWidth - 34;
        const float y = 28;
        bool isHovered = AddHitArea(x - 16, y - 16, 32, 32, Close);
        using var pen = new Pen(isHovered ? Ink : Muted, 1.8f);
        graphics.DrawLine(pen, x - 5, y - 5, x + 5, y + 5);
        graphics.DrawLine(pen, x + 5, y - 5, x - 5, y + 5);
    }

    private void DrawProgress(Graphics graphics)
    {
        const float y = 296;
        const float height = 6;
        using var track = CreateRoundedRect(Edge, y, TextWidth, height, height / 2);
        using var background = new SolidBrush(Color.FromArgb(38, 38, 42));
        graphics.FillPath(background, track);
        // Deleting takes a moment and has no steps to count.
        float width = _installs ? TextWidth * _progress : TextWidth;
        if (width < height)
            return;
        using var bar = CreateRoundedRect(Edge, y, width, height, height / 2);
        using var brush = Artwork.CreateHaloBrush(new(Edge, y, TextWidth, height));
        graphics.FillPath(brush, bar);
    }

    /// <returns>Whether the pointer is over it.</returns>
    private bool AddHitArea(float x, float y, float width, float height, Action action)
    {
        var area = new RectangleF(x * _scale, y * _scale, width * _scale, height * _scale);
        _hitAreas.Add((area, action));
        return area.Contains(_pointer);
    }

    private static GraphicsPath CreateRoundedRect(
        float x,
        float y,
        float width,
        float height,
        float radius
    )
    {
        float corner = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(x, y, corner, corner, 180, 90);
        path.AddArc(x + width - corner, y, corner, corner, 270, 90);
        path.AddArc(x + width - corner, y + height - corner, corner, corner, 0, 90);
        path.AddArc(x, y + height - corner, corner, corner, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Fills the outline of the letters, as the app does, so both look the same.</summary>
    private static void DrawText(
        Graphics graphics,
        string text,
        FontFamily family,
        float size,
        Color color,
        float x,
        float y,
        float width
    )
    {
        using var path = new GraphicsPath();
        var area = new RectangleF(x, y, width, size * 4);
        path.AddString(
            text,
            family,
            (int)GetStyle(family),
            size,
            area,
            StringFormat.GenericTypographic
        );
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    private static float Measure(Graphics graphics, string text, FontFamily family, float size)
    {
        using var font = new Font(family, size, GetStyle(family), GraphicsUnit.Pixel);
        return graphics.MeasureString(text, font, 1000, StringFormat.GenericTypographic).Width;
    }

    private static FontStyle GetStyle(FontFamily family) =>
        family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
}
