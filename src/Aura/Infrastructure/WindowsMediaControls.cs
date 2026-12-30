namespace Aura;

internal enum MediaCommand
{
    Play,
    Pause,
    Toggle,
    Next,
    Previous,
}

/// <summary>
/// Shows Aura in the Windows media controls and receives the media keys, even in the background.
/// It calls the Windows interfaces directly because the official .NET wrapper adds about 25 MB.
/// Method order and identifiers come from windows.media.h and must not change.
/// </summary>
internal sealed class WindowsMediaControls : IDisposable
{
    private const int StatusStopped = 2;
    private const int StatusPlaying = 3;
    private const int StatusPaused = 4;
    private const int TypeMusic = 1;

    private readonly IMediaControls _controls;
    private readonly IDisplayUpdater _display;
    private readonly ButtonHandler _handler;
    private readonly long _handlerToken;
    private Song _shownTrack;
    private int _shownStatus = -1;

    private WindowsMediaControls(IntPtr window, Action<MediaCommand> onCommand)
    {
        var factory = GetFactory<IMediaControlsInterop>(
            "Windows.Media.SystemMediaTransportControls"
        );
        var id = typeof(IMediaControls).GUID;
        _controls = factory.GetForWindow(window, ref id);
        _display = _controls.GetDisplayUpdater();
        _controls.SetIsPlayEnabled(1);
        _controls.SetIsPauseEnabled(1);
        _controls.SetIsNextEnabled(1);
        _controls.SetIsPreviousEnabled(1);
        _handler = new(onCommand);
        _handlerToken = _controls.AddButtonPressed(_handler);
    }

    /// <summary>
    /// Returns null when Windows does not offer them. Commands arrive on a background thread.
    /// </summary>
    internal static WindowsMediaControls TryCreate(IntPtr window, Action<MediaCommand> onCommand)
    {
        try
        {
            return new(window, onCommand);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return null;
        }
    }

    internal void Show(Song track, bool isPlaying)
    {
        int status =
            track == null ? StatusStopped
            : isPlaying ? StatusPlaying
            : StatusPaused;
        try
        {
            if (track?.Id != _shownTrack?.Id || track?.Cover != _shownTrack?.Cover)
                ShowTrack(track);
            if (status == _shownStatus)
                return;
            _controls.SetIsEnabled((byte)(track == null ? 0 : 1));
            _controls.SetPlaybackStatus(status);
            _shownStatus = status;
        }
        catch (COMException)
        {
            // Windows can restart this service. The next update tries again.
            _shownStatus = -1;
        }
    }

    private void ShowTrack(Song track)
    {
        _display.ClearAll();
        if (track != null)
        {
            _display.SetType(TypeMusic);
            var music = _display.GetMusicProperties();
            UseText(track.Title, music.SetTitle);
            UseText(track.Artist, music.SetArtist);
            if (Uri.TryCreate(track.Cover, UriKind.Absolute, out var cover))
                _display.SetThumbnail(CreateImageReference(cover));
        }
        _display.Update();
        _shownTrack = track;
    }

    private static object CreateImageReference(Uri image)
    {
        object uri = null;
        UseText(image.AbsoluteUri, text =>
            uri = GetFactory<IUriFactory>("Windows.Foundation.Uri").CreateUri(text)
        );
        return GetFactory<IImageReferenceFactory>(
                "Windows.Storage.Streams.RandomAccessStreamReference"
            )
            .CreateFromUri(uri);
    }

    public void Dispose()
    {
        try
        {
            _controls.RemoveButtonPressed(_handlerToken);
            _controls.SetIsEnabled(0);
        }
        catch (COMException)
        {
            // Windows removes the entry when the window closes.
        }
    }

    private static T GetFactory<T>(string className)
    {
        object factory = null;
        UseText(className, text =>
        {
            var id = typeof(T).GUID;
            RoGetActivationFactory(text, ref id, out factory);
        });
        return (T)factory;
    }

    // Windows Runtime text has its own type, which must be released.
    private static void UseText(string value, Action<IntPtr> use)
    {
        WindowsCreateString(value, value.Length, out var text);
        try
        {
            use(text);
        }
        finally
        {
            WindowsDeleteString(text);
        }
    }

    [DllImport("combase.dll", PreserveSig = false)]
    private static extern void RoGetActivationFactory(
        IntPtr className,
        ref Guid id,
        [MarshalAs(UnmanagedType.IUnknown)] out object factory
    );

    [DllImport("combase.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void WindowsCreateString(string source, int length, out IntPtr text);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr text);

    private sealed class ButtonHandler(Action<MediaCommand> onCommand) : IButtonPressedHandler
    {
        public void Invoke(object sender, IButtonPressedArgs args)
        {
            MediaCommand? command = args.GetButton() switch
            {
                0 => MediaCommand.Play,
                1 => MediaCommand.Pause,
                6 => MediaCommand.Next,
                7 => MediaCommand.Previous,
                _ => null,
            };
            if (command is MediaCommand known)
                onCommand(known);
        }
    }

    // Every Windows Runtime interface starts with these three methods, unused here.
    // The "Reserved" methods only keep the position of the ones that follow.

    [ComImport]
    [Guid("0557e996-7b23-5bae-aa81-ea0d671143a4")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IButtonPressedHandler
    {
        void Invoke([MarshalAs(UnmanagedType.IUnknown)] object sender, IButtonPressedArgs args);
    }

    [ComImport]
    [Guid("b7f47116-a56f-4dc8-9e11-92031f4a87c2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IButtonPressedArgs
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        int GetButton();
    }

    [ComImport]
    [Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMediaControlsInterop
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        IMediaControls GetForWindow(IntPtr window, ref Guid id);
    }

    [ComImport]
    [Guid("99fa3ff4-1742-42a6-902e-087d41f965ec")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMediaControls
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        int GetPlaybackStatus();
        void SetPlaybackStatus(int value);
        IDisplayUpdater GetDisplayUpdater();
        int GetSoundLevel();
        byte GetIsEnabled();
        void SetIsEnabled(byte value);
        byte GetIsPlayEnabled();
        void SetIsPlayEnabled(byte value);
        byte GetIsStopEnabled();
        void SetIsStopEnabled(byte value);
        byte GetIsPauseEnabled();
        void SetIsPauseEnabled(byte value);
        byte GetIsRecordEnabled();
        void SetIsRecordEnabled(byte value);
        byte GetIsFastForwardEnabled();
        void SetIsFastForwardEnabled(byte value);
        byte GetIsRewindEnabled();
        void SetIsRewindEnabled(byte value);
        byte GetIsPreviousEnabled();
        void SetIsPreviousEnabled(byte value);
        byte GetIsNextEnabled();
        void SetIsNextEnabled(byte value);
        byte GetIsChannelUpEnabled();
        void SetIsChannelUpEnabled(byte value);
        byte GetIsChannelDownEnabled();
        void SetIsChannelDownEnabled(byte value);
        long AddButtonPressed(IButtonPressedHandler handler);
        void RemoveButtonPressed(long token);
    }

    [ComImport]
    [Guid("8abbc53e-fa55-4ecf-ad8e-c984e5dd1550")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDisplayUpdater
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        int GetMediaType();
        void SetType(int value);
        IntPtr GetAppMediaId();
        void SetAppMediaId(IntPtr value);
        IntPtr GetThumbnail();
        void SetThumbnail([MarshalAs(UnmanagedType.IUnknown)] object value);
        IMusicProperties GetMusicProperties();
        void ReservedVideoProperties();
        void ReservedImageProperties();
        void ReservedCopyFromFile();
        void ClearAll();
        void Update();
    }

    [ComImport]
    [Guid("6bbf0c59-d0a0-4d26-92a0-f978e1d18e7b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMusicProperties
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        IntPtr GetTitle();
        void SetTitle(IntPtr value);
        IntPtr GetAlbumArtist();
        void SetAlbumArtist(IntPtr value);
        IntPtr GetArtist();
        void SetArtist(IntPtr value);
    }

    [ComImport]
    [Guid("44a9796f-723e-4fdf-a218-033e75b0c084")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUriFactory
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object CreateUri(IntPtr text);
    }

    [ComImport]
    [Guid("857309dc-3fbf-4e7d-986f-ef3b1a07a964")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageReferenceFactory
    {
        void GetIids();
        void GetRuntimeClassName();
        void GetTrustLevel();
        void ReservedCreateFromFile();

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object CreateFromUri([MarshalAs(UnmanagedType.IUnknown)] object uri);
    }
}
