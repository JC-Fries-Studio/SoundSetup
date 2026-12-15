using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SoundSetup;

/// <summary>
/// Sends a feedback message through the form-to-email service. No account, no browser and no mail program:
/// the message goes from the app straight to JC Fries Studio. No address is shown anywhere in the app.
/// Kept free of WinForms so the test suite can compile and check it.
/// </summary>
static class Feedback
{
    /// <summary>The Formspree form the feedback window posts to.</summary>
    public const string Endpoint = "https://formspree.io/f/mwlblkbl";

    /// <summary>Which app sent the message.</summary>
    public const string AppName = "SoundSetup";

    public const string OkText = "Sent. Thank you.";
    public const string FailText = "It was not sent. Check your internet connection and try again.";
    public const string EmptyText = "Type a message first.";
    public const string NotSetUpText = "Feedback is not set up in this build.";
    public const string SendingText = "Sending...";

    public enum Result { Sent, Empty, NotSetUp, Failed }

    /// <summary>Posts the message and the app version. Never throws: every outcome comes back as a Result.</summary>
    public static async Task<Result> SendAsync(string message, string version, CancellationToken ct = default)
    {
        string text = (message ?? "").Trim();
        if (text.Length == 0) return Result.Empty;
        if (Endpoint.Length == 0) return Result.NotSetUp;
        try
        {
            using var http = NewClient(TimeSpan.FromSeconds(15), version);
            using var content = new StringContent(Body(text, version), Encoding.UTF8, "application/json");
            using var resp = await http.PostAsync(Endpoint, content, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode ? Result.Sent : Result.Failed;
        }
        catch (Exception) { return Result.Failed; }
    }

    /// <summary>The body the form receives: which app, which version, and the message itself. Nothing else.</summary>
    public static string Body(string message, string version) =>
        JsonSerializer.Serialize(new { app = AppName, version, message });

    /// <summary>The line the window shows and the screen reader reads for each outcome.</summary>
    public static string TextFor(Result r) => r switch
    {
        Result.Sent => OkText,
        Result.Empty => EmptyText,
        Result.NotSetUp => NotSetUpText,
        _ => FailText
    };

    static HttpClient NewClient(TimeSpan timeout, string version)
    {
        var c = new HttpClient { Timeout = timeout };
        string v = version.Length > 0 ? version : "1.0";
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SoundSetup", v));
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(JC Fries Studio)"));
        return c;
    }
}
