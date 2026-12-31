namespace Aura;

/// <summary>The picture of the Spotify account, next to the output.</summary>
internal sealed partial class MainWindow
{
    internal const float AccountPhotoSize = 28;

    private string _accountName = "";

    internal string AccountName => _accountName;

    private string _accountPhoto = "";

    internal void ReadAccountPicture(JsonNode account)
    {
        _accountName = GetText(account, "display_name");
        _accountPhoto = GetImageUrl(account);
        Invalidate();
    }

    /// <summary>A circle with the photo, or the first letter of the name without one.</summary>
    /// <param name="stateColor">Colour of the small dot that tells whether the output is ready.</param>
    internal void DrawAccountPhoto(
        float x,
        float middle,
        int stateColor,
        float size = AccountPhotoSize
    )
    {
        float scale = size / AccountPhotoSize;
        float dot = 9 * MathF.Sqrt(scale);
        const float ring = 2;
        float y = middle - size / 2;
        var photo = _accountPhoto == "" ? null : CoverStore.Find(_accountPhoto);
        if (photo != null)
            Canvas.DrawPicture(photo, x, y, size, size, size / 2);
        else
        {
            Canvas.FillRoundedRect(x, y, size, size, Shade(0x2b2b2b), size / 2);
            string initial = StringInfo
                .GetNextTextElement(_accountName.Trim())
                .ToUpper(CurrentCulture);
            if (initial == "")
                Canvas.DrawIcon(Icons.Person, x + size / 2, middle, 12 * scale, MutedColor);
            else
                Canvas.DrawLabel(initial, x, y, size, size, 13 * scale, InkColor, 1, 1);
        }
        float dotX = x + size - dot + 1 / scale;
        float dotY = y + size - dot + 1 / scale;
        Canvas.FillRoundedRect(
            dotX - ring,
            dotY - ring,
            dot + 2 * ring,
            dot + 2 * ring,
            BackgroundColor,
            dot / 2 + ring
        );
        Canvas.FillRoundedRect(dotX, dotY, dot, dot, stateColor, dot / 2);
    }
}
