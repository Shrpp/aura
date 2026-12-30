namespace Aura;

/// <summary>Invented covers, so that the snapshots show the interface as it looks in use.</summary>
internal static class DemoCovers
{
    private static readonly (int Background, int Shape, int Detail)[] Palettes =
    [
        (0x1c2f6e, 0xf2a65a, 0xf7e7ce),
        (0x7a1f3d, 0xff6f61, 0xffd9c0),
        (0x0f4c4a, 0x7ee0b5, 0xf4f1de),
        (0x3a1c71, 0xd76d77, 0xffaf7b),
        (0xe8e4d9, 0x222222, 0xc8553d),
        (0x16324f, 0x3da5d9, 0xfec601),
        (0x2d2a32, 0xddd92a, 0xeeefa8),
        (0x541388, 0xf1e9da, 0xffd400),
    ];

    internal static string GetUrl(int index) => "demo:" + index % Palettes.Length;

    internal static void AddTo(Dictionary<string, Bitmap> covers)
    {
        for (int i = 0; i < Palettes.Length; i++)
            covers.TryAdd(GetUrl(i), Create(i));
    }

    internal static Bitmap Create(int index, int size = 224)
    {
        var (background, shape, detail) = Palettes[index % Palettes.Length];
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(ToColor(background));
        using var shapeBrush = new SolidBrush(ToColor(shape));
        using var detailBrush = new SolidBrush(ToColor(detail));
        switch (index % 4)
        {
            case 0:
                graphics.FillEllipse(shapeBrush, size * .2f, size * .25f, size * .6f, size * .6f);
                graphics.FillRectangle(detailBrush, 0, size * .68f, size, size * .04f);
                break;
            case 1:
                for (int i = 0; i < 5; i++)
                    graphics.FillRectangle(
                        i % 2 == 0 ? shapeBrush : detailBrush,
                        size * (.12f + i * .16f),
                        size * (.2f + i * .09f),
                        size * .1f,
                        size * .5f
                    );
                break;
            case 2:
                graphics.FillPie(
                    shapeBrush,
                    -size * .3f,
                    size * .2f,
                    size * 1.2f,
                    size * 1.2f,
                    270,
                    90
                );
                graphics.FillEllipse(detailBrush, size * .62f, size * .12f, size * .2f, size * .2f);
                break;
            default:
                graphics.FillPolygon(
                    shapeBrush,
                    [
                        new PointF(0, size),
                        new PointF(size * .55f, size * .2f),
                        new PointF(size, size),
                    ]
                );
                graphics.FillRectangle(
                    detailBrush,
                    size * .1f,
                    size * .1f,
                    size * .3f,
                    size * .03f
                );
                break;
        }
        return bitmap;
    }
}
