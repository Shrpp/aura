namespace Aura;

/// <summary>
/// The songs that a playlist has more than once, in groups. The user marks which copies go, and
/// nothing is removed without a second press.
/// </summary>
internal sealed class DuplicatesScreen(MainWindow window) : AppScreen(window)
{
    private const float HeaderHeight = 118;
    private const float GroupTitleHeight = 46;
    private const float GroupGap = 14;
    private const float RowHeight = 60;
    private const float CoverSize = 44;
    private const float ChoiceWidth = 150;
    private const float ButtonHeight = 40;
    private const int ConfirmMs = 4000;
    private const int UndoSeconds = 12;
    private const int PauseMs = 350;

    private readonly HashSet<int> _marked = [];
    private long _confirmUntil;

    internal DuplicateRemover Remover { get; } =
        new(window.Spotify, window.IsTestMode ? 1 : PauseMs);
    internal List<DuplicateGroup> Groups { get; private set; } = [];
    internal bool HasRead { get; private set; }

    /// <summary>The places of the copies that go.</summary>
    internal IReadOnlySet<int> Marked => _marked;

    internal void Open(MediaItem playlist)
    {
        if (!Window.PlaylistEditor.HasPlaylistPermission())
            return;
        // Songs that still have to return come before anything else.
        Navigate(Page.Duplicates, Remover.Missing.Count > 0 ? Remover.Playlist : playlist);
    }

    internal void Load() => RunAndReport(ReadAsync);

    /// <summary>The button asks for the second press only for a while.</summary>
    internal void CheckConfirmation()
    {
        if (_confirmUntil != 0 && NowMs >= _confirmUntil)
        {
            _confirmUntil = 0;
            Invalidate();
        }
    }

    private async Task ReadAsync()
    {
        if (Remover.IsRemoving || Remover.Missing.Count > 0)
            return;
        HasRead = false;
        Groups = [];
        _marked.Clear();
        if (!await Remover.LoadAsync(Window.CurrentItem) || IsDisposed)
            return;
        HasRead = true;
        ShowGroups();
        foreach (var copy in Groups.SelectMany(group => group.ExtraCopies))
            _marked.Add(copy.Position);
        Invalidate();
    }

    private void ShowGroups()
    {
        _marked.Clear();
        _confirmUntil = 0;
        Groups = DuplicateFinder.Find(Remover.Rows);
    }

    /// <summary>One copy of each group always stays.</summary>
    internal void Toggle(DuplicateGroup group, PlaylistRow row)
    {
        if (Remover.IsRemoving)
            return;
        _confirmUntil = 0;
        bool isLastOne = group.Rows.Count(copy => !_marked.Contains(copy.Position)) == 1;
        if (_marked.Contains(row.Position))
            _marked.Remove(row.Position);
        else if (isLastOne)
            ShowToast(Translate("One copy has to stay."), 3);
        else
            _marked.Add(row.Position);
        Invalidate();
    }

    /// <summary>The first press only asks.</summary>
    internal void PressRemove()
    {
        if (NowMs >= _confirmUntil)
        {
            _confirmUntil = NowMs + ConfirmMs;
            Invalidate();
            return;
        }
        _confirmUntil = 0;
        RunAndReport(RemoveMarkedAsync);
    }

    private async Task RemoveMarkedAsync()
    {
        var playlist = Remover.Playlist;
        var removed = Remover.Rows.Where(row => _marked.Contains(row.Position)).ToList();
        int total = Remover.Total;
        bool isCurrent;
        try
        {
            isCurrent = await Remover.RemoveAsync(removed);
        }
        finally
        {
            // Also after a failure, because Spotify may have removed some.
            Window.PlaylistEditor.ForgetPlaylistTracks(playlist, Remover.Total - total);
            ShowGroups();
        }
        if (IsDisposed)
            return;
        if (!isCurrent)
        {
            TellItChanged();
            return;
        }
        ShowToast(
            new Toast(
                string.Format(Translate("Removed from {0}"), playlist.Name),
                removed.Count == 1
                    ? removed[0].Song.Title
                    : MainWindow.FormatTrackCount(removed.Count),
                removed[0].Song.Cover,
                Translate("Undo"),
                () => RunAndReport(() => UndoAsync(removed))
            ),
            UndoSeconds
        );
    }

    internal async Task ReturnMissingAsync()
    {
        int total = Remover.Total;
        try
        {
            await Remover.ReturnMissingAsync();
        }
        finally
        {
            Window.PlaylistEditor.ForgetPlaylistTracks(Remover.Playlist, Remover.Total - total);
        }
        ReadAgain();
    }

    private async Task UndoAsync(List<PlaylistRow> removed)
    {
        var playlist = Remover.Playlist;
        bool isCurrent = await Remover.UndoAsync(removed);
        Window.PlaylistEditor.ForgetPlaylistTracks(playlist, isCurrent ? removed.Count : 0);
        if (!isCurrent)
            TellItChanged();
        else
            ReadAgain();
    }

    private void TellItChanged()
    {
        ShowToast(Translate("The playlist changed meanwhile. Aura read it again."), 6);
        ReadAgain();
    }

    private void ReadAgain()
    {
        if (Window.Page == Page.Duplicates && Window.CurrentItem?.Id == Remover.Playlist.Id)
            Load();
    }

    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        float height = Groups.Sum(group =>
            GroupTitleHeight + group.Rows.Count * RowHeight + GroupGap
        );
        float y = Window.BeginScroll(HeaderHeight + height + 32);
        DrawHeader(y);
        y += HeaderHeight;
        foreach (var group in Groups)
        {
            if (Window.IsInViewport(y, GroupTitleHeight))
                Canvas.DrawLabel(
                    group.IsExact
                        ? Translate("The same song")
                        : Translate("The same recording on different releases"),
                    ContentLeft,
                    y + 8,
                    ContentWidth,
                    26,
                    15,
                    MutedColor,
                    1
                );
            y += GroupTitleHeight;
            foreach (var row in group.Rows)
            {
                if (Window.IsInViewport(y, RowHeight))
                    DrawRow(group, row, y);
                y += RowHeight;
            }
            y += GroupGap;
        }
        foreach (var row in Groups.Count == 0 && !Remover.IsRemoving ? Remover.Missing : [])
        {
            Canvas.DrawLabel(
                row.Song.Title + "   ·   " + row.Song.Artist,
                ContentLeft,
                y,
                ContentWidth,
                30,
                15,
                InkColor
            );
            y += 30;
        }
        bool isEmpty = Groups.Count == 0 && Remover.Missing.Count == 0;
        if (isEmpty && Remover.IsLoading)
            Window.DrawSkeletonRows(y, 6);
        if (isEmpty && !HasRead && !Remover.IsLoading)
            Window.DrawLimitNotice(Window.PageRequestKinds[0], y + 8);
        Window.EndScroll();
        if (isEmpty && HasRead)
            Window.DrawEmptyState(
                Translate("No repeated songs"),
                Translate("Each song of this playlist is there once."),
                Translate("Back"),
                Window.NavigateBack
            );
    }

    private void DrawHeader(float y)
    {
        bool isBusy = Remover.IsRemoving;
        bool isMissing = Remover.Missing.Count > 0;
        string action =
            isBusy ? Translate("Asking Spotify…")
            : isMissing ? Translate("Try again")
            : NowMs < _confirmUntil ? Translate("Press again")
            : string.Format(Translate("Remove copies ({0})"), _marked.Count);
        float buttonWidth = Canvas.MeasureText(action, 14, 1) + 44;
        bool hasButton = isBusy || isMissing || _marked.Count > 0;
        float width = ContentWidth - (hasButton ? buttonWidth + 24 : 0);
        Canvas.DrawLabel(
            Translate("Repeated songs"),
            ContentLeft,
            y + 22,
            width,
            44,
            34,
            InkColor,
            2
        );
        Canvas.DrawLabel(Describe(), ContentLeft, y + 70, ContentWidth, 24, 15, MutedColor);
        if (hasButton)
            Widgets.DrawButton(
                action,
                ContentRight - buttonWidth,
                y + 26,
                buttonWidth,
                () =>
                {
                    if (isBusy)
                        return;
                    if (isMissing)
                        RunAndReport(ReturnMissingAsync);
                    else
                        PressRemove();
                },
                !isBusy,
                ButtonHeight
            );
    }

    private string Describe()
    {
        if (Remover.Missing.Count > 0 && !Remover.IsRemoving)
            return string.Format(
                Translate("Not back in {1} yet: {0}. Don't close Aura."),
                MainWindow.FormatTrackCount(Remover.Missing.Count),
                Remover.Playlist.Name
            );
        string name = Window.CurrentItem?.Name ?? "";
        if (Remover.IsLoading)
            return name
                + "   ·   "
                + string.Format(
                    Translate("Loading {0} of {1}"),
                    Remover.ReadCount,
                    Math.Max(Remover.ReadCount, Remover.Total)
                );
        return Groups.Count == 0
            ? name
            : name + "   ·   " + Translate("Press a copy to choose whether it stays.");
    }

    private void DrawRow(DuplicateGroup group, PlaylistRow row, float y)
    {
        bool isLeaving = _marked.Contains(row.Position);
        bool isHovered = Widgets.AddHitArea(ContentLeft, y, ContentWidth, RowHeight, () =>
            Toggle(group, row)
        );
        Window.OfferMenu(row.Song);
        Window.DrawRowHighlight(
            ContentLeft,
            y,
            ContentWidth,
            RowHeight,
            .08f * Widgets.GetHoverAmount(isHovered)
        );
        float middle = y + RowHeight / 2;
        int ink = isLeaving ? FaintColor : InkColor;
        Canvas.DrawLabel(
            (row.Position + 1).ToString("N0", CurrentCulture),
            ContentLeft,
            y,
            44,
            RowHeight,
            14,
            MutedColor
        );
        DrawCover(row.Song.Cover, ContentLeft + 52, middle - CoverSize / 2, CoverSize);
        float x = ContentLeft + 52 + CoverSize + 16;
        float width = ContentRight - ChoiceWidth - 16 - x;
        Canvas.DrawLabel(row.Song.Title, x, middle - 22, width, 24, 15, ink, 1);
        Canvas.DrawLabel(
            string.Join(
                "   ·   ",
                new[]
                {
                    row.Song.Artist,
                    row.Song.Album,
                    TrackListScreen.FormatAdded(row.Song.Added, DateTime.Today),
                }.Where(text => text != "")
            ),
            x,
            middle + 1,
            width,
            20,
            13,
            MutedColor
        );
        // The word and the picture change together, so the colour is not the only sign.
        string choice = isLeaving ? Translate("Will be removed") : Translate("Stays");
        float iconX = ContentRight - ChoiceWidth + 10;
        Canvas.DrawIcon(
            isLeaving ? Icons.Remove : Icons.CheckMark,
            iconX,
            middle,
            14,
            isLeaving ? WaitingColor : ReadyColor
        );
        Canvas.DrawLabel(
            choice,
            iconX + 16,
            y,
            ChoiceWidth - 26,
            RowHeight,
            14,
            isLeaving ? MutedColor : InkColor,
            1
        );
    }
}
