namespace Aura;

/// <summary>Turns a picture of the user into the cover that Spotify accepts for a playlist.</summary>
internal static class CoverUpload
{
    /// <summary>Spotify counts the picture as Base64 text, which takes a third more.</summary>
    internal const int MaxBytes = 256 * 1024 / 4 * 3;
    internal const int Side = 640;
    private const int MaxFileBytes = 30_000_000;
    private const int MaxPictureSide = 12000;
    private const int OrientationProperty = 0x112;

    /// <summary>The square in the middle of the picture, for the screen and as a JPEG.</summary>
    internal static (Bitmap Picture, byte[] Jpeg) Prepare(string path)
    {
        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
                throw new ArgumentException();
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            // Without the full check, only the size is read before knowing that it fits.
            using var image = Image.FromStream(stream, false, false);
            if (image.Width > MaxPictureSide || image.Height > MaxPictureSide)
                throw new ArgumentException();
            Straighten(image);
            var picture = CropSquare(image);
            return (picture, Encode(picture));
        }
        // GDI+ says that it has no memory when it does not know the format.
        catch (Exception ex)
            when (ex
                    is ArgumentException
                        or IOException
                        or UnauthorizedAccessException
                        or OutOfMemoryException
                        or ExternalException
            )
        {
            throw new InvalidOperationException(Translate("Aura can't use that picture."));
        }
    }

    /// <summary>Phones save the photo as the sensor saw it, with a note on how to turn it.</summary>
    private static void Straighten(Image image)
    {
        if (!image.PropertyIdList.Contains(OrientationProperty))
            return;
        image.RotateFlip(
            image.GetPropertyItem(OrientationProperty).Value[0] switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone,
            }
        );
    }

    private static Bitmap CropSquare(Image image)
    {
        int shortSide = Math.Min(image.Width, image.Height);
        int side = Math.Min(Side, shortSide);
        var picture = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(picture);
        // A JPEG has no transparency.
        graphics.Clear(Color.Black);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(
            image,
            new Rectangle(0, 0, side, side),
            (image.Width - shortSide) / 2,
            (image.Height - shortSide) / 2,
            shortSide,
            shortSide,
            GraphicsUnit.Pixel,
            edges
        );
        return picture;
    }

    /// <summary>With the best quality that fits.</summary>
    private static byte[] Encode(Bitmap picture)
    {
        var encoder = ImageCodecInfo
            .GetImageEncoders()
            .First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
        using var settings = new EncoderParameters(1);
        for (long quality = 90; ; quality -= 10)
        {
            settings.Param[0] = new EncoderParameter(
                System.Drawing.Imaging.Encoder.Quality,
                quality
            );
            using var stream = new MemoryStream();
            picture.Save(stream, encoder, settings);
            if (stream.Length <= MaxBytes || quality <= 10)
                return stream.ToArray();
        }
    }
}
