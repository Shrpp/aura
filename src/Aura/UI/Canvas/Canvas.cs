using System.Drawing.Text;

namespace Aura;

/// <summary>
/// Draws texts, shapes and pictures with the look of Aura. It knows nothing about pages, music or
/// the pointer, so any window or menu can use it. Positions are in units that Scale turns into pixels.
/// </summary>
internal sealed partial class Canvas : IDisposable
{
    /// <summary>Where it draws now. A panel that fades in changes it for a moment.</summary>
    internal Graphics Graphics { get; set; }

    /// <summary>Pixels per unit.</summary>
    internal float Scale { get; set; } = 1;

    internal int ToPixels(float value) => (int)Math.Round(value * Scale);

    /// <summary>Starts to draw here, with the units and the quality of every page.</summary>
    internal void Begin(Graphics graphics)
    {
        Graphics = graphics;
        graphics.ScaleTransform(Scale, Scale);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
    }

    /// <summary>Draws somewhere else and then returns to where it was.</summary>
    internal void DrawOn(Graphics graphics, Action draw)
    {
        var previous = Graphics;
        var state = graphics.Save();
        try
        {
            Begin(graphics);
            draw();
        }
        finally
        {
            graphics.Restore(state);
            Graphics = previous;
        }
    }

    /// <summary>Memory of the drawings that are kept to repeat them quickly.</summary>
    internal (long Texts, long Pictures) KeptBytes => (_textRasters.Bytes, _coverRasters.Bytes);

    /// <summary>Forgets the kept drawings. They are made again when they are needed.</summary>
    internal void Release()
    {
        ClearTextOutlines();
        _textRasters.Clear();
        ReleasePictures();
    }

    internal void ReleasePictures() => _coverRasters.Clear();

    public void Dispose()
    {
        Release();
        foreach (var font in _fonts.Values)
            font.Dispose();
    }
}
