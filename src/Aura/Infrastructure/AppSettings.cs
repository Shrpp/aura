namespace Aura;

/// <summary>Preferences of this PC. It never holds keys or account data.</summary>
internal sealed class AppSettings
{
    internal const string SystemLanguage = "";

    /// <summary>A code of <see cref="Language"/> or empty to follow Windows.</summary>
    public string Language { get; set; } = SystemLanguage;
    public Theme Theme { get; set; }
    public bool UsesCoverLight { get; set; } = true;
    public int LightPercent { get; set; } = 100;

    /// <summary>The button of the DJ has the picture of the cover instead of its colours.</summary>
    public bool ShowsCoverOnDj { get; set; }
    public bool UsesAnimations { get; set; } = true;
    public int InterfacePercent { get; set; } = 100;
    public bool AcceptsOtherLyricVersions { get; set; } = true;
    public bool ShowsMiniLyrics { get; set; } = true;
    public int LyricsOffsetMs { get; set; }
    public bool ContinuesWithRecommendations { get; set; } = true;
    public bool UsesCollectionGrid { get; set; } = true;
    public bool KeepsPlayingOnClose { get; set; } = true;

    /// <summary>Pauses Aura PC when the headphones go away.</summary>
    public bool PausesOnUnplug { get; set; } = true;
    public bool ResumesOnReconnect { get; set; }

    /// <summary>Whether the user was already told where Aura goes when its window closes.</summary>
    public bool KnowsTray { get; set; }
    public bool UsesGlobalShortcuts { get; set; }

    /// <summary>The palette opens over the other apps with its own keys.</summary>
    public bool UsesGlobalPalette { get; set; }
    public int PaletteKeys { get; set; } = (int)(Keys.Control | Keys.Alt | Keys.K);

    /// <summary>
    /// Last volume of Aura PC, because Soloist forgets it when it closes. It starts at the value
    /// Soloist uses by itself.
    /// </summary>
    public int ReceiverVolume { get; set; } = 40;

    /// <summary>Length of the soft change between songs, or 0 without it.</summary>
    public int FadeSeconds { get; set; }
    public bool FadesAlbums { get; set; }
    public bool UsesEqualizer { get; set; }

    /// <summary>Decibels for each frequency of <see cref="SystemEqualizer"/>.</summary>
    public int[] EqualizerGains { get; set; } = new int[10];

    /// <summary>Left, top, width and height in pixels, or null before the first close.</summary>
    public int[] WindowBounds { get; set; }
    public bool IsMaximized { get; set; }

    /// <summary>Permissions the user chose not to grant, so that Aura does not insist.</summary>
    public string DeclinedPermissions { get; set; } = "";

    /// <summary>The guide of the first day stopped halfway, so the next start continues it.</summary>
    public bool IsGuidePending { get; set; }

    internal static string DefaultFile => Path.Combine(DataFolder, "settings.json");

    internal static AppSettings Load(string file)
    {
        try
        {
            return File.Exists(file)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? new()
                : new();
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    internal void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(this));
        File.Move(file + ".tmp", file, true);
    }
}
