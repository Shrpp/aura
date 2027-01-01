using System.Text.Json.Serialization;

namespace Aura;

/// <summary>
/// Long lists of songs, encrypted on this PC. They go between bytes and songs directly: a text in
/// the middle would take several times the memory of the list.
/// </summary>
internal static class SavedJson
{
    /// <summary>The saved list, or null when there is none or it cannot be read.</summary>
    internal static T Read<T>(string file)
        where T : class
    {
        byte[] json = ServiceSecret.ReadBytes(file);
        if (json.Length == 0)
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(
                json,
                new JsonSerializerOptions { Converters = { new SharedTexts() } }
            );
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static void Save<T>(string file, T list) =>
        ServiceSecret.Save(file, JsonSerializer.SerializeToUtf8Bytes(list));

    /// <summary>
    /// Thousands of songs repeat artists and albums, so each text is made only once. It remembers
    /// them, so each reading needs its own.
    /// </summary>
    private sealed class SharedTexts : JsonConverter<string>
    {
        private const int LongestShared = 256;
        private readonly HashSet<string> _texts = [];

        public override string Read(
            ref Utf8JsonReader reader,
            Type type,
            JsonSerializerOptions options
        )
        {
            // A letter never takes fewer bytes than characters.
            if (reader.HasValueSequence || reader.ValueSpan.Length > LongestShared)
                return reader.GetString();
            Span<char> letters = stackalloc char[LongestShared];
            ReadOnlySpan<char> text = letters[..reader.CopyString(letters)];
            var known = _texts.GetAlternateLookup<ReadOnlySpan<char>>();
            if (known.TryGetValue(text, out string shared))
                return shared;
            shared = text.ToString();
            _texts.Add(shared);
            return shared;
        }

        public override void Write(
            Utf8JsonWriter writer,
            string value,
            JsonSerializerOptions options
        ) => writer.WriteStringValue(value);
    }
}
