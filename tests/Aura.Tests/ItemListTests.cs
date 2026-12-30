namespace Aura;

/// <summary>The lists of the user are read without a window or Spotify.</summary>
internal static class ItemListTests
{
    internal static async Task RunAsync(Action<bool, string> check)
    {
        var answers = new Queue<TaskCompletionSource<ItemPage>>();
        var asked = new List<string>();
        var list = new ItemList(start =>
        {
            asked.Add(start);
            answers.Enqueue(new());
            return answers.Last().Task;
        });
        static MediaItem[] Name(params string[] ids) =>
            [.. ids.Select(id => new MediaItem(id, id))];
        string Ids() => string.Concat(list.Items.Select(item => item.Id));

        var old = list.ReloadAsync();
        var recent = list.ReloadAsync();
        var oldAnswer = answers.Dequeue();
        answers.Dequeue().SetResult(new(Name("a", "b"), "2", 4));
        await recent;
        oldAnswer.SetResult(new(Name("x"), "", 1));
        await old;
        check(
            Ids() == "ab" && list.HasMore && list.Total == 4,
            "a late answer never replaces a newer list"
        );

        list.Insert(new("new", "new"));
        var more = list.LoadMoreAsync();
        await list.LoadMoreAsync();
        answers.Dequeue().SetResult(new(Name("b", "c"), "", 5));
        await more;
        check(
            Ids() == "newabc" && !list.HasMore && asked is ["0", "0", "3"],
            "the next page counts what was added here and repeats nothing"
        );

        var failed = list.ReloadAsync();
        answers.Dequeue().SetException(new HttpRequestException());
        bool hasFailed = false;
        try
        {
            await failed;
        }
        catch (HttpRequestException)
        {
            hasFailed = true;
        }
        check(
            hasFailed && Ids() == "newabc" && !list.IsLoading,
            "without an answer the list stays as it was"
        );
    }
}
