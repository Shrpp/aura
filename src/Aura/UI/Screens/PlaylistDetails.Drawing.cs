namespace Aura;

internal sealed partial class PlaylistDetails
{
    private const float Width = 660;
    private const float Height = 456;
    private const float Margin = 28;
    private const float ContentTop = 76;
    private const float CoverSize = 204;
    private const float FieldLeft = Margin + CoverSize + 24;
    private const float FieldWidth = Width - FieldLeft - Margin;
    private const float LabelHeight = 24;
    private const float NameTop = ContentTop + LabelHeight;
    private const float NameHeight = 44;
    private const float DescriptionLabelTop = NameTop + NameHeight + 12;
    private const float DescriptionTop = DescriptionLabelTop + LabelHeight;
    private const float DescriptionHeight = ContentTop + CoverSize - DescriptionTop;
    private const float PrivacyTop = ContentTop + CoverSize + 22;
    private const float PrivacyHeight = 64;
    private const float ButtonsTop = PrivacyTop + PrivacyHeight + 22;

    /// <summary>In the middle of the page, because it asks for all the attention.</summary>
    internal RectangleF GetBounds()
    {
        float windowWidth = Window.ClientSize.Width / Canvas.Scale;
        float room = Window.ClientSize.Height / Canvas.Scale - MainWindow.PlayerHeight;
        return new((windowWidth - Width) / 2, Math.Max(8, (room - Height) / 2), Width, Height);
    }

    internal void Layout()
    {
        Box.Visible =
            Window.OpenOverlay == MainWindow.Overlay.PlaylistDetails && !Window.IsMiniPlayer;
        if (!Box.Visible)
            return;
        Box.AccessibleName = Translate("Description");
        var panel = GetBounds();
        float x = panel.X + FieldLeft + 14;
        float width = FieldWidth - 28;
        Window.PlaceField(Window.InputBox, x, panel.Y + NameTop, width, NameHeight - 1, 16);
        Window.PlaceField(Box, x, panel.Y + DescriptionTop, width, 40, 14);
        Box.SetBounds(
            0,
            Canvas.ToPixels(panel.Y + DescriptionTop + 11),
            0,
            Canvas.ToPixels(DescriptionHeight - 20),
            BoundsSpecified.Y | BoundsSpecified.Height
        );
    }

    internal void Draw(float x, float y)
    {
        Canvas.DrawLabel(Translate("Edit details"), x + Margin, y + 18, 480, 36, 22, InkColor, 1);
        DrawEditableCover(
            _newCover != "" ? _newCover : Edited?.Cover,
            x + Margin,
            y + ContentTop,
            CoverSize,
            Translate("Change cover"),
            ChooseCover
        );
        DrawCoverBadge(x + Margin + CoverSize - 28, y + ContentTop + CoverSize - 28);

        float left = x + FieldLeft;
        DrawFieldLabel(Translate("Name"), left, y + ContentTop);
        Window.DrawField(Window.InputBox, left, y + NameTop, FieldWidth, NameHeight);
        DrawFieldLabel(Translate("Description"), left, y + DescriptionLabelTop);
        Canvas.DrawLabel(
            $"{Box.TextLength} / {MaxDescriptionLength}",
            left + FieldWidth - 100,
            y + DescriptionLabelTop,
            100,
            20,
            12,
            MutedColor,
            0,
            2
        );
        Window.DrawField(Box, left, y + DescriptionTop, FieldWidth, DescriptionHeight);

        const float choiceWidth = (Width - 2 * Margin - 12) / 2;
        DrawPrivacyChoice(
            Translate("Public"),
            Translate("Shows on your profile"),
            true,
            x + Margin,
            y + PrivacyTop,
            choiceWidth
        );
        DrawPrivacyChoice(
            Translate("Private"),
            Translate("Doesn't show on your profile"),
            false,
            x + Margin + choiceWidth + 12,
            y + PrivacyTop,
            choiceWidth
        );
        DrawActions(x + Width - Margin, y + ButtonsTop);
        DrawDelete(x + Margin, y + ButtonsTop);
    }

    private void DrawFieldLabel(string text, float x, float y) =>
        Canvas.DrawLabel(text, x, y, FieldWidth - 110, 20, 13, MutedColor, 1);

    /// <summary>From right to left. Save lights up when there is something to save.</summary>
    private void DrawActions(float right, float y)
    {
        string save = IsSaving ? Translate("Saving…") : Translate("Save");
        float saveWidth = Math.Max(120, Canvas.MeasureText(save, 14, 1) + 40);
        Widgets.DrawButton(
            save,
            right - saveWidth,
            y,
            saveWidth,
            () => RunAndReport(SaveAsync),
            HasChanges && !IsSaving
        );
        string cancel = Translate("Cancel");
        float cancelWidth = Canvas.MeasureText(cancel, 14, 1) + 32;
        float cancelLeft = right - saveWidth - 8 - cancelWidth;
        bool isHovered = Widgets.AddHitArea(cancelLeft, y, cancelWidth, 40, Window.CloseOverlay);
        Canvas.DrawLabel(
            cancel,
            cancelLeft,
            y,
            cancelWidth,
            40,
            14,
            BlendRgb(MutedColor, InkColor, Widgets.GetHoverAmount(isHovered)),
            1,
            1
        );
    }

    private void DrawDelete(float x, float y)
    {
        string text = Translate("Delete playlist");
        float width = Canvas.MeasureText(text, 14, 1) + 2;
        var playlist = Edited;
        bool isHovered = Widgets.AddHitArea(x, y, width + 26, 40, () =>
        {
            if (!IsSaving)
                Window.DeletePlaylistPanel.Open(playlist);
        });
        int color = BlendRgb(MutedColor, DangerColor, Widgets.GetHoverAmount(isHovered));
        Canvas.DrawIcon(Icons.Delete, x + 9, y + 20, 16, color);
        Canvas.DrawLabel(text, x + 26, y, width, 40, 14, color, 1);
    }

    private void DrawPrivacyChoice(
        string name,
        string meaning,
        bool isPublic,
        float x,
        float y,
        float width
    )
    {
        const float dotSize = 18;
        bool isChosen = _isPublic == isPublic;
        bool isHovered = Widgets.AddHitArea(x, y, width, PrivacyHeight, () =>
        {
            _isPublic = isPublic;
            Invalidate();
        });
        float hover = Widgets.GetHoverAmount(isHovered);
        Canvas.FillGlass(
            x,
            y,
            width,
            PrivacyHeight,
            (isChosen ? .09f : .03f) + .04f * hover,
            ControlRadius
        );
        Canvas.DrawOutline(x, y, width, PrivacyHeight, isChosen ? .6f : .12f, ControlRadius);
        float dotX = x + 18;
        float dotY = y + (PrivacyHeight - dotSize) / 2;
        Canvas.DrawOutline(dotX, dotY, dotSize, dotSize, isChosen ? 1 : .4f, dotSize / 2);
        if (isChosen)
            Canvas.FillRoundedRect(dotX + 5, dotY + 5, dotSize - 10, dotSize - 10, InkColor, 4);
        float textX = dotX + dotSize + 14;
        float textWidth = x + width - textX - 12;
        Canvas.DrawLabel(name, textX, y + 11, textWidth, 22, 15, InkColor, 1);
        Canvas.DrawLabel(meaning, textX, y + 33, textWidth, 20, 13, MutedColor);
    }

    /// <summary>Always in sight, so that nobody has to guess that the cover can be pressed.</summary>
    private void DrawCoverBadge(float centerX, float centerY)
    {
        const float size = 36;
        Canvas.FillShape(
            centerX - size / 2,
            centerY - size / 2,
            size,
            size,
            Color.FromArgb(200, Color.Black),
            size / 2
        );
        Canvas.DrawIcon(Icons.Edit, centerX, centerY, 16, 0xffffff);
    }

    /// <summary>A cover that offers to change it when the pointer is over it.</summary>
    internal void DrawEditableCover(
        string cover,
        float x,
        float y,
        float size,
        string label,
        Action action
    )
    {
        DrawCover(cover, x, y, size, Icons.Library);
        bool isHovered = Widgets.AddHitArea(x, y, size, size, action);
        float shown = Widgets.IsLastAreaFocused ? 1 : Widgets.GetHoverAmount(isHovered);
        if (shown <= 0)
            return;
        Canvas.FillShape(
            x,
            y,
            size,
            size,
            Color.FromArgb((int)(160 * shown), Color.Black),
            GetCoverRadius(size)
        );
        Canvas.DrawIcon(Icons.Edit, x + size / 2, y + size / 2 - 14, 34, 0xffffff);
        Canvas.DrawLabel(label, x + 8, y + size / 2 + 14, size - 16, 24, 14, 0xffffff, 1, 1);
    }
}
