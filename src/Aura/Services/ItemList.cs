namespace Aura;

/// <param name="Next">Where the following page starts, or an empty text at the end.</param>
internal readonly record struct ItemPage(IReadOnlyList<MediaItem> Items, string Next, int Total);

/// <summary>
/// A list of the user that Spotify gives in pages. What was there stays until its replacement
/// arrives, and only the answer to the last request counts.
/// </summary>
/// <param name="read">Reads the page that starts at a position. Some are a number and others not.</param>
internal sealed class ItemList(Func<string, Task<ItemPage>> read)
{
    private const string Start = "0";

    private int _ticket;

    internal List<MediaItem> Items { get; } = [];

    /// <summary>How many there are in Spotify, also those that were not read yet.</summary>
    internal int Total { get; private set; }

    /// <summary>Where the next page starts, or an empty text when there are no more.</summary>
    internal string Next { get; private set; } = "";

    internal bool HasMore => Next != "";

    internal bool IsLoading { get; private set; }

    /// <summary>Spotify gave it since Aura opened. Otherwise it is what this PC remembers.</summary>
    internal bool IsFresh { get; private set; }

    internal event Action Changed;

    /// <summary>A page arrived from Spotify.</summary>
    internal event Action Read;

    /// <summary>Shows what this PC remembers until Spotify answers.</summary>
    internal void Restore(IReadOnlyCollection<MediaItem> items, int total)
    {
        if (IsFresh || Items.Count > 0)
            return;
        Items.AddRange(items);
        Total = total;
    }

    internal Task ReloadAsync() => LoadAsync(Start);

    internal Task LoadMoreAsync() => IsLoading || !HasMore ? Task.CompletedTask : LoadAsync(Next);

    private async Task LoadAsync(string start)
    {
        int ticket = ++_ticket;
        IsLoading = true;
        Changed?.Invoke();
        try
        {
            var page = await read(start);
            if (ticket != _ticket)
                return;
            if (start == Start)
                Items.Clear();
            var known = Items.Select(item => item.Id).ToHashSet();
            Items.AddRange(page.Items.Where(item => known.Add(item.Id)));
            Next = page.Next;
            Total = page.Total;
            IsFresh = true;
            Read?.Invoke();
        }
        finally
        {
            if (ticket == _ticket)
            {
                IsLoading = false;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Adds what the user just created or saved, without reading the list again.</summary>
    internal void Insert(MediaItem item)
    {
        Items.Insert(0, item);
        Total++;
        // The pages that are left moved one place.
        if (int.TryParse(Next, out int offset))
            Next = (offset + 1).ToString();
    }

    /// <summary>Takes out what the user no longer saves, without reading the list again.</summary>
    internal void Remove(string id)
    {
        if (Items.RemoveAll(item => item.Id == id) == 0)
            return;
        Total = Math.Max(0, Total - 1);
        if (int.TryParse(Next, out int offset))
            Next = Math.Max(0, offset - 1).ToString();
    }

    internal void Reset()
    {
        _ticket++;
        IsLoading = IsFresh = false;
        Next = "";
        Total = 0;
        Items.Clear();
    }
}
