using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>What the sections are made of: groups of rows and groups of cards to choose.</summary>
internal sealed partial class SettingsScreen
{
    private const float ButtonHeight = 36;

    /// <summary>A part of a group. It knows its height before it is drawn.</summary>
    /// <param name="Draw">Draws it from this height down.</param>
    private sealed record Row(float Height, Action<float> Draw);

    private void DrawGroupTitle(string title)
    {
        Canvas.DrawLabel(title, _left, _y + 12, _width, 26, 14, MutedColor, 1);
        _y += 42;
    }

    /// <summary>Rows that share one card, with a thin line between them.</summary>
    /// <param name="rows">Those that are null are left out.</param>
    private void DrawGroup(string title, params Row[] rows)
    {
        if (title != "")
            DrawGroupTitle(title);
        Row[] shown = [.. rows.Where(row => row != null)];
        if (shown.Length == 0)
            return;
        Canvas.FillGlass(
            _left - CardPadding,
            _y,
            _width + 2 * CardPadding,
            shown.Sum(row => row.Height),
            .055f,
            ControlRadius + 4
        );
        for (int i = 0; i < shown.Length; i++)
        {
            if (i > 0)
                Canvas.DrawRule(_left, _y, _width, .07f);
            shown[i].Draw(_y);
            _y += shown[i].Height;
        }
        _y += 12;
    }

    /// <summary>A row that only makes sense with another one on. It opens and closes.</summary>
    private Row Reveal(string key, bool isShown, Row row)
    {
        float amount = Widgets.GlideTo("reveal/" + key, isShown ? 1 : 0);
        if (amount <= 0)
            return null;
        if (amount >= 1)
            return row;
        float height = row.Height * amount;
        return new(height, y =>
        {
            var state = Canvas.Graphics.Save();
            Canvas.Graphics.SetClip(
                new RectangleF(_left - CardPadding, y, _width + 2 * CardPadding, height),
                CombineMode.Intersect
            );
            row.Draw(y);
            Canvas.Graphics.Restore(state);
        });
    }

    /// <summary>A title with a detail under it, and room for a control on the right.</summary>
    /// <param name="drawControl">It gets the middle of the row.</param>
    /// <param name="press">Runs when any part of the row is pressed.</param>
    private Row CreateRow(
        string title,
        string detail,
        float controlWidth = 0,
        Action<float, float> drawControl = null,
        Action press = null,
        string icon = ""
    )
    {
        const float detailTop = 34;
        float textLeft = _left + (icon == "" ? 0 : 34);
        float textWidth =
            _left + _width - textLeft - (controlWidth == 0 ? 0 : controlWidth + CardPadding);
        float height =
            detail == "" ? 56 : detailTop + Canvas.MeasureParagraph(detail, textWidth, 13) + 14;
        return new(height, y =>
        {
            float hover = 0;
            if (press != null)
            {
                float x = _left - CardPadding + 4;
                float width = _width + 2 * CardPadding - 8;
                bool isHovered = Widgets.AddHitArea(x, y + 4, width, height - 8, press);
                hover = Widgets.GetHoverAmount(isHovered);
                Canvas.FillGlass(x, y + 4, width, height - 8, .06f * hover, ControlRadius);
            }
            float middle = y + height / 2;
            if (icon != "")
                Canvas.DrawIcon(icon, _left + 10, middle, 17, MutedColor);
            if (detail == "")
                Canvas.DrawLabel(title, textLeft, y, textWidth, height, 16, InkColor, 1);
            else
            {
                Canvas.DrawLabel(title, textLeft, y + 10, textWidth, 23, 16, InkColor, 1);
                Canvas.DrawParagraph(detail, textLeft, y + detailTop, textWidth, 13);
            }
            drawControl?.Invoke(middle, hover);
        });
    }

    private Row CreateActionRow(string title, string detail, string action, Action run)
    {
        float buttonWidth = MeasureButton(action);
        return CreateRow(title, detail, buttonWidth, (middle, _) =>
            Widgets.DrawButton(
                action,
                _left + _width - buttonWidth,
                middle - ButtonHeight / 2,
                buttonWidth,
                run,
                false,
                ButtonHeight
            )
        );
    }

    private float MeasureButton(string text) => Canvas.MeasureText(text, 14, 1) + 32;

    /// <summary>Asks for a second press before doing something that cannot be undone.</summary>
    private Row CreateConfirmedRow(string title, string detail, string action, Action run)
    {
        const float padding = 32;
        return CreateRow(title, detail, ConfirmButton.GetWidth(action, padding), (middle, _) =>
            ConfirmButton.Draw(
                action,
                _left + _width,
                middle - ButtonHeight / 2,
                ButtonHeight,
                padding,
                () => PressConfirmed(run)
            )
        );
    }

    internal void PressConfirmed(Action run)
    {
        if (!ConfirmButton.Confirm())
            return;
        run();
        ConfirmButton.Change(StepLook.Done);
    }

    private Row CreateSwitchRow(string title, string detail, bool isOn, Action<bool> change) =>
        CreateRow(
            title,
            detail,
            Widgets.SwitchWidth,
            (middle, hover) =>
                Widgets.DrawSwitch(
                    title,
                    _left + _width - Widgets.SwitchWidth,
                    middle,
                    isOn,
                    hover
                ),
            () => Window.ChangeSetting(() => change(!isOn))
        );

    /// <summary>Opens a page in the browser.</summary>
    private Row CreateLinkRow(string title, string detail, string address, string icon = "") =>
        CreateRow(
            title,
            detail,
            16,
            (middle, hover) =>
                Canvas.DrawIcon(
                    Icons.OpenOutside,
                    _left + _width - 8,
                    middle,
                    14,
                    BlendRgb(MutedColor, InkColor, hover)
                ),
            () => OpenUrl(address),
            icon
        );

    /// <summary>What a bar with stops chooses, and what it shows.</summary>
    /// <param name="Value">The chosen value in words, on the right of the title.</param>
    /// <param name="Preview">Runs at each stop while it moves.</param>
    /// <param name="Commit">Runs when it is released.</param>
    /// <param name="Origin">Where the filled part starts, from 0 to 1.</param>
    private sealed record Steps(
        string Value,
        int Last,
        int Selected,
        Action<int> Preview,
        Action<int> Commit,
        float Origin = 0
    );

    /// <param name="start">Room on the left of the bar, and on its right.</param>
    /// <param name="drawPicture">Something above the bar that shows what it does.</param>
    /// <param name="drawEnds">Draws in the room of both sides. It gets the middle of the bar.</param>
    private Row CreateSliderRow(
        string title,
        string detail,
        Steps steps,
        float pictureHeight = 0,
        Action<RectangleF> drawPicture = null,
        float ends = 0,
        Action<float> drawEnds = null
    )
    {
        const float knob = 11;
        float valueWidth = Canvas.MeasureText(steps.Value, 15, 1) + 4;
        float detailHeight =
            detail == "" ? 0 : Canvas.MeasureParagraph(detail, _width - valueWidth - 20, 13);
        float textHeight = 38 + detailHeight;
        float picture = pictureHeight == 0 ? 0 : pictureHeight + 12;
        return new(textHeight + picture + 48, y =>
        {
            Canvas.DrawLabel(title, _left, y + 10, _width - valueWidth - 20, 23, 16, InkColor, 1);
            Canvas.DrawLabel(
                steps.Value,
                _left + _width - valueWidth,
                y + 10,
                valueWidth,
                23,
                15,
                InkColor,
                1,
                2
            );
            if (detail != "")
                Canvas.DrawParagraph(detail, _left, y + 34, _width - valueWidth - 20, 13);
            drawPicture?.Invoke(new(_left, y + textHeight + 6, _width, pictureHeight));
            float middle = y + textHeight + picture + 22;
            drawEnds?.Invoke(middle);
            Widgets.DrawStepSlider(
                title,
                _left + ends + knob,
                middle,
                _width - 2 * (ends + knob),
                steps.Last,
                steps.Selected,
                steps.Preview,
                steps.Commit,
                steps.Origin
            );
        });
    }

    /// <summary>Several looks to choose from, each with its picture.</summary>
    /// <param name="selected">Which one has the line around it, or -1.</param>
    /// <param name="drawPicture">Draws the inside of a card, above its name.</param>
    private void DrawCards(
        string title,
        int columns,
        float pictureHeight,
        IReadOnlyList<string> names,
        int selected,
        Action<int> change,
        Action<RectangleF, int> drawPicture
    )
    {
        const float gap = 10;
        const float nameHeight = 36;
        const float inset = 8;
        if (title != "")
            DrawGroupTitle(title);
        float left = _left - CardPadding;
        float width = (_width + 2 * CardPadding - (columns - 1) * gap) / columns;
        float height = pictureHeight + nameHeight + inset;
        for (int i = 0; i < names.Count; i++)
        {
            int index = i;
            float x = left + i % columns * (width + gap);
            float y = _y + i / columns * (height + gap);
            bool isHovered = Widgets.AddHitArea(x, y, width, height, () => change(index));
            float hover = Widgets.GetHoverAmount(isHovered);
            float chosen = Widgets.GlideTo(title + "/" + i, i == selected ? 1 : 0);
            Canvas.FillGlass(
                x,
                y,
                width,
                height,
                .055f + .045f * Math.Max(hover, chosen),
                ControlRadius + 4
            );
            drawPicture(new(x + inset, y + inset, width - 2 * inset, pictureHeight), i);
            Canvas.DrawLabel(
                names[i],
                x + inset,
                y + height - nameHeight,
                width - 2 * inset,
                nameHeight - 2,
                14,
                BlendRgb(MutedColor, InkColor, Math.Max(hover, chosen)),
                1,
                1
            );
            if (chosen > 0)
            {
                using var edge = CreateRoundedRect(
                    x + 1,
                    y + 1,
                    width - 2,
                    height - 2,
                    ControlRadius + 3
                );
                using var pen = new Pen(GetClearInk(chosen), 2);
                Canvas.Graphics.DrawPath(pen, edge);
            }
        }
        int lines = (names.Count + columns - 1) / columns;
        _y += lines * (height + gap) + 4;
    }
}
