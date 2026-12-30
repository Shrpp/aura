namespace Aura;

/// <summary>
/// The setup runs on the .NET Framework that Windows brings, and shares files with the app.
/// These are the pieces of .NET 10 that those files use and the older one does not have.
/// </summary>
internal static class MathF
{
    internal const float PI = (float)Math.PI;

    internal static float Cos(float angle) => (float)Math.Cos(angle);

    internal static float Round(float value) => (float)Math.Round(value);
}

internal static class StreamExtensions
{
    internal static void ReadExactly(this Stream stream, byte[] buffer)
    {
        int count = 0;
        while (count < buffer.Length)
        {
            int read = stream.Read(buffer, count, buffer.Length - count);
            if (read == 0)
                throw new EndOfStreamException();
            count += read;
        }
    }
}
