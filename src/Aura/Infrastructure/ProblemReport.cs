namespace Aura;

/// <summary>
/// Sends what the person wrote to the maintainer, through a script that turns it into an email.
/// See docs/reports.md.
/// </summary>
internal static class ProblemReport
{
    internal const int MaxTextLength = 1500;

    /// <summary>Without it, the report can only be copied.</summary>
    private const string Address = "";

    /// <summary>The script refuses anything that does not start like this.</summary>
    private const string FirstLine = "Aura report";
    private const int MaxErrors = 5;

    private static readonly List<string> _errors = [];

    internal static IReadOnlyList<string> Errors => _errors;

    /// <summary>
    /// Remembers what failed until Aura closes. The message stays out, because it can name a song,
    /// a playlist or a device.
    /// </summary>
    internal static void Note(Exception ex)
    {
        if (ex is OperationCanceledException)
            return;
        string entry = $"{DateTime.UtcNow:HH:mm} UTC {Describe(ex)}";
        if (_errors.Count > 0 && _errors[^1] == entry)
            return;
        _errors.Add(entry);
        if (_errors.Count > MaxErrors)
            _errors.RemoveAt(0);
    }

    internal static string Describe(Exception ex)
    {
        string status = ex is HttpRequestException { StatusCode: { } code } ? $" {(int)code}" : "";
        return ex.GetType().Name + status + FindPlace(ex);
    }

    /// <summary>The method of Aura where it failed. An async one is inside a class with its name.</summary>
    private static string FindPlace(Exception ex)
    {
        foreach (var frame in new StackTrace(ex).GetFrames())
        {
            var method = frame.GetMethod();
            string type = method?.DeclaringType?.FullName ?? "";
            if (!type.StartsWith(nameof(Aura) + "."))
                continue;
            var name = Regex.Match(type + "." + method.Name, @"<(\w+)>");
            return " in " + (name.Success ? name.Groups[1].Value : method.Name);
        }
        return "";
    }

    internal static bool CanSend => Address != "";

    /// <returns>False when the report did not arrive.</returns>
    internal static async Task<bool> SendAsync(string report, HttpMessageHandler handler = null)
    {
        using var http = new HttpClient(handler ?? new HttpClientHandler())
        {
            Timeout = TimeSpan.FromSeconds(25),
            MaxResponseContentBufferSize = 1024 * 1024,
        };
        try
        {
            using var content = new StringContent(FirstLine + "\n" + report);
            string address = handler == null ? Address : "https://reports.invalid/";
            using var answer = await http.PostAsync(address, content);
            // Google also answers with a page when the script fails, so only its own word counts.
            return answer.IsSuccessStatusCode && await answer.Content.ReadAsStringAsync() == "sent";
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return false;
        }
    }
}
