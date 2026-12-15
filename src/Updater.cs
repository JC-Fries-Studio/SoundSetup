using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SoundSetup;

/// <summary>One file attached to a GitHub release.</summary>
public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size);

/// <summary>The newest SoundSetup release on GitHub, as far as the updater needs it.</summary>
public sealed record ReleaseInfo(string Tag, Version Version, string Notes, string PageUrl, IReadOnlyList<ReleaseAsset> Assets)
{
    /// <summary>The installer: SoundSetup-1.7.3.20-Setup.exe (MicTune-&lt;version&gt;-Setup.exe from an older release).</summary>
    public ReleaseAsset? Setup => Updater.PickSetup(Assets);
    /// <summary>The checksum file for the installer: SoundSetup-1.7.3.20-Setup.exe.sha256 (or SHA256SUMS.txt).</summary>
    public ReleaseAsset? Checksum => Setup == null ? null : Updater.PickChecksum(Assets, Setup.Name);
}

/// <summary>Result of one update check.</summary>
public enum CheckOutcome { UpToDate, NewerAvailable, NoReleases, Offline, RateLimited, Failed }

public sealed record CheckResult(CheckOutcome Outcome, ReleaseInfo? Release = null, string? Message = null);

/// <summary>
/// Auto-update from GitHub Releases (1.2.0). Asks the public GitHub API for the newest release of carlo1996/SoundSetup,
/// with no sign-in. A release is used only when it has the Setup exe and a SHA-256 checksum file for it. The download
/// must match that checksum, or nothing is run.
/// </summary>
public static class Updater
{
    public const string Owner = "JC-Fries-Studio";
    /// <summary>1.7.3.23: the repository is SoundSetup. It was called MicTune, and GitHub still answers the old API path
    /// with a redirect, which is why a stale name here went unnoticed until an asset was needed.</summary>
    public const string Repo = "SoundSetup";
    public const string LatestApiUrl = "https://api.github.com/repos/" + Owner + "/" + Repo + "/releases/latest";
    public const string ReleasesPageUrl = "https://github.com/" + Owner + "/" + Repo + "/releases";
    /// <summary>Downloads are only taken from this repository's own release files, under its present name or the name it
    /// had before the rename, so a release published before the rename keeps working.</summary>
    public const string DownloadPrefix = "https://github.com/" + Owner + "/" + Repo + "/releases/download/";
    static readonly string[] DownloadPrefixes =
    {
        DownloadPrefix,
        "https://github.com/" + Owner + "/MicTune/releases/download/",
    };
    static bool OwnDownload(string url) => DownloadPrefixes.Any(p => url.StartsWith(p, StringComparison.Ordinal));

    static readonly Regex SetupName = new(@"^(?:MicTune|SoundSetup)-(\d+(?:\.\d+){1,3})-Setup\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Hex64 = new(@"\b[0-9a-fA-F]{64}\b", RegexOptions.CultureInvariant);

    /// <summary>This app's version, up to four parts (1.7.0.2). 1.7.0.1 cut it to three, so the updater could not tell 1.7.0.1 from 1.7.0.</summary>
    public static Version CurrentVersion
    {
        get
        {
            var v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }
    }

    public static string Show(Version v) => v.Revision > 0 ? v.ToString(4) : v.ToString(3);

    /// <summary>"v1.2.0", "1.2", "V1.2.0.1" read as a version. Null when it is not a version tag.</summary>
    public static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim();
        if (t.StartsWith("v", StringComparison.OrdinalIgnoreCase)) t = t[1..];
        var m = Regex.Match(t, @"^(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?$");
        if (!m.Success) return null;
        int P(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        return m.Groups[4].Success ? new Version(P(1), P(2), P(3), P(4)) : new Version(P(1), P(2), P(3));
    }

    /// <summary>True when the release is newer than the running app. 1.2.0 and 1.2.0.0 are the same.</summary>
    public static bool IsNewer(Version release, Version current) => Normalize(release) > Normalize(current);

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    /// <summary>Reads the JSON of GitHub's "latest release" answer. Null when it is not a usable SoundSetup release.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) return null;
        if (r.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
        if (r.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;
        string tag = Str(r, "tag_name");
        var version = ParseTag(tag);
        if (version == null) return null;
        var assets = new List<ReleaseAsset>();
        if (r.TryGetProperty("assets", out var a) && a.ValueKind == JsonValueKind.Array)
            foreach (var x in a.EnumerateArray())
            {
                string name = Str(x, "name"), url = Str(x, "browser_download_url");
                long size = x.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : -1;
                if (name.Length > 0 && url.Length > 0) assets.Add(new ReleaseAsset(name, url, size));
            }
        string page = Str(r, "html_url");
        if (page.Length == 0) page = ReleasesPageUrl;
        return new ReleaseInfo(tag, version, CleanNotes(Str(r, "body")), page, assets);

        static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    }

    /// <summary>1.7.3.20: the Setup file is SoundSetup-1.7.3.20-Setup.exe now. A release that still carries the old
    /// MicTune-&lt;version&gt;-Setup.exe name is accepted as well, so an install from before the rename can update once.</summary>
    public static ReleaseAsset? PickSetup(IEnumerable<ReleaseAsset> assets)
    {
        var list = assets.Where(a => SetupName.IsMatch(a.Name) && OwnDownload(a.DownloadUrl)).ToList();
        return list.FirstOrDefault(a => a.Name.StartsWith("SoundSetup-", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(a => a.Name.StartsWith("MicTune-", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"MicTune-1.2.0-Setup.exe.sha256" next to the Setup, or else a SHA256SUMS.txt that lists it.</summary>
    public static ReleaseAsset? PickChecksum(IEnumerable<ReleaseAsset> assets, string setupName)
    {
        var list = assets.Where(a => OwnDownload(a.DownloadUrl)).ToList();
        return list.FirstOrDefault(a => a.Name.Equals(setupName + ".sha256", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(a => a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) || a.Name.Equals("SHA256SUMS", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The SHA-256 for one file from a checksum file, lower case. Accepts "hash  name", "hash *name", a bare hash,
    /// and PowerShell's Get-FileHash table. With several lines, only the line that names the file counts.
    /// </summary>
    public static string? ParseChecksum(string text, string fileName)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var withHash = lines.Where(l => Hex64.IsMatch(l)).ToList();
        if (withHash.Count == 0) return null;
        var named = withHash.Where(l => l.Contains(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
        string? line = named.Count >= 1 ? named[0] : withHash.Count == 1 ? withHash[0] : null;
        if (line == null) return null;
        return Hex64.Match(line).Value.ToLowerInvariant();
    }

    public static string Sha256Of(string path)
    {
        using var f = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
    }

    /// <summary>Release notes as plain text a screen reader reads well: no Markdown marks, at most about 2000 characters.</summary>
    public static string CleanNotes(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var outLines = new List<string>();
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var l = raw.TrimEnd();
            l = Regex.Replace(l, @"^\s{0,3}#{1,6}\s*", "");          // headings
            l = Regex.Replace(l, @"^(\s*)[*+]\s+", "$1- ");           // bullets
            l = Regex.Replace(l, @"\*\*(.+?)\*\*|__(.+?)__", "$1$2");  // bold
            l = Regex.Replace(l, @"`([^`]*)`", "$1");                 // code
            l = Regex.Replace(l, @"\[([^\]]+)\]\(([^)]+)\)", "$1");     // links: the words only
            outLines.Add(l);
        }
        var text = Regex.Replace(string.Join("\n", outLines), @"\n{3,}", "\n\n").Trim();
        if (text.Length > 2000) text = text[..2000].TrimEnd() + "\n(More on the release page.)";
        return text;
    }

    // ---------------- Network ----------------

    static HttpClient NewClient(TimeSpan timeout)
    {
        var c = new HttpClient { Timeout = timeout };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SoundSetup", Show(CurrentVersion)));
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("(JC Fries Studio)"));
        return c;
    }

    /// <summary>Asks GitHub for the newest release. Never throws: problems come back as an outcome with a message in plain words.</summary>
    public static async Task<CheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var c = NewClient(TimeSpan.FromSeconds(20));
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestApiUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            using var resp = await c.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return new CheckResult(CheckOutcome.NoReleases, Message: "No SoundSetup release is published on GitHub yet, so there is nothing to update to.");
            if (IsRateLimited(resp))
                return new CheckResult(CheckOutcome.RateLimited, Message: "GitHub allows only a few update checks an hour from one internet connection, and that limit is used up right now. " + ResetText(resp));
            if (!resp.IsSuccessStatusCode)
                return new CheckResult(CheckOutcome.Failed, Message: $"GitHub answered with an error ({(int)resp.StatusCode}). Try again later.");
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var rel = ParseRelease(json);
            if (rel == null)
                return new CheckResult(CheckOutcome.Failed, Message: "The newest release on GitHub does not have a version tag like v1.2.0, so SoundSetup cannot tell whether it is newer.");
            return IsNewer(rel.Version, CurrentVersion)
                ? new CheckResult(CheckOutcome.NewerAvailable, rel)
                : new CheckResult(CheckOutcome.UpToDate, rel, $"You have the newest version, SoundSetup {Show(CurrentVersion)}.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new CheckResult(CheckOutcome.Offline, Message: "GitHub did not answer in time. Check your internet connection and try again.");
        }
        catch (HttpRequestException)
        {
            return new CheckResult(CheckOutcome.Offline, Message: "SoundSetup could not reach GitHub. Check your internet connection and try again.");
        }
        catch (Exception ex)
        {
            return new CheckResult(CheckOutcome.Failed, Message: "The update check did not work: " + ex.Message);
        }
    }

    static bool IsRateLimited(HttpResponseMessage r)
    {
        if (r.StatusCode == (HttpStatusCode)429) return true;
        if (r.StatusCode != HttpStatusCode.Forbidden) return false;
        return r.Headers.TryGetValues("X-RateLimit-Remaining", out var v) && v.FirstOrDefault() == "0";
    }

    static string ResetText(HttpResponseMessage r)
    {
        if (r.Headers.TryGetValues("X-RateLimit-Reset", out var v) && long.TryParse(v.FirstOrDefault(), out var unix))
        {
            var at = DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime();
            return "Try again after " + at.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".";
        }
        return "Try again in about an hour.";
    }

    public static string UpdateFolder => Path.Combine(Path.GetTempPath(), "MicTune-update");

    /// <summary>
    /// Downloads the Setup and its checksum, and checks the SHA-256. Returns the path of the checked Setup.
    /// Throws UpdateException with a message in plain words when anything is missing or does not match; a bad file is deleted.
    /// </summary>
    public static async Task<string> DownloadAndVerifyAsync(ReleaseInfo rel, IProgress<int>? progress, CancellationToken ct = default)
    {
        var setup = rel.Setup ?? throw new UpdateException($"The release {rel.Tag} on GitHub has no SoundSetup Setup file (SoundSetup-{Show(rel.Version)}-Setup.exe), so it cannot be installed from here.");
        var sumAsset = rel.Checksum ?? throw new UpdateException($"The release {rel.Tag} on GitHub has no checksum file ({setup.Name}.sha256). Without it SoundSetup cannot check the download, so it does not install it.");
        Directory.CreateDirectory(UpdateFolder);
        string target = Path.Combine(UpdateFolder, setup.Name);
        try
        {
            using var c = NewClient(TimeSpan.FromMinutes(15));
            string sumText;
            try { sumText = await c.GetStringAsync(sumAsset.DownloadUrl, ct).ConfigureAwait(false); }
            catch (HttpRequestException) { throw new UpdateException("The checksum file could not be downloaded. Check your internet connection and try again."); }
            var expected = ParseChecksum(sumText, setup.Name)
                ?? throw new UpdateException($"The checksum file {sumAsset.Name} does not have a SHA-256 for {setup.Name}, so SoundSetup does not install it.");

            try
            {
                using var resp = await c.GetAsync(setup.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? setup.Size;
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(target);
                var buf = new byte[81920];
                long done = 0; int last = -1; int n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    done += n;
                    if (total > 0)
                    {
                        int pct = (int)(done * 100 / total);
                        if (pct != last) { last = pct; progress?.Report(pct); }
                    }
                }
            }
            catch (HttpRequestException) { throw new UpdateException("The update could not be downloaded. Check your internet connection and try again."); }

            if (setup.Size > 0 && new FileInfo(target).Length != setup.Size)
                throw new UpdateException("The download is incomplete, so SoundSetup deleted it and installed nothing. Try again.");
            var actual = Sha256Of(target);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException("The downloaded Setup does not match its checksum, so SoundSetup deleted it and installed nothing. Try again later, or download it yourself from the release page.");
            return target;
        }
        catch
        {
            try { File.Delete(target); } catch { }
            throw;
        }
    }

    // ---------------- After the update ----------------

    static string FlagPath => Path.Combine(Settings.Folder, "update-pending.json");

    public sealed record Pending(string From, string To, bool Tray, DateTime StartedUtc);

    /// <summary>Written just before the installer starts, read by the next SoundSetup run.</summary>
    public static void WritePending(Version to, bool tray)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllText(FlagPath, JsonSerializer.Serialize(new Pending(Show(CurrentVersion), Show(to), tray, DateTime.UtcNow)));
        }
        catch { }
    }

    public static void ClearPending() { try { File.Delete(FlagPath); } catch { } }

    /// <summary>The update that just finished, read once and removed. Null when this start is not right after an update.</summary>
    public static Pending? TakePending()
    {
        try
        {
            if (!File.Exists(FlagPath)) return null;
            var p = JsonSerializer.Deserialize<Pending>(File.ReadAllText(FlagPath));
            File.Delete(FlagPath);
            if (p == null || DateTime.UtcNow - p.StartedUtc > TimeSpan.FromHours(2)) return null;
            return p;
        }
        catch { return null; }
    }

    /// <summary>
    /// Starts the checked Setup silently. Windows asks for administrator permission (Yes) once.
    /// /RELAUNCH makes the Setup open SoundSetup again when it is done. Returns false when the permission was not given.
    /// </summary>
    public static bool StartInstaller(string setupPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo(setupPath, "/S /RELAUNCH") { UseShellExecute = true, WorkingDirectory = UpdateFolder });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Old downloads from earlier updates.</summary>
    public static void CleanOldDownloads()
    {
        try
        {
            if (!Directory.Exists(UpdateFolder)) return;
            foreach (var f in Directory.GetFiles(UpdateFolder))
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(1)) File.Delete(f);
        }
        catch { }
    }
}

public sealed class UpdateException(string message) : Exception(message);
