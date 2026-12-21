using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace GlowDown
{
    // A published release, as far as updating needs it.
    sealed class Release
    {
        public Version Version;
        public string Tag, Page, Notes;
        public string SetupName, SetupUrl, ZipUrl, SumsUrl;
    }

    // Update check against the project's GitHub releases. Runs when requested from About
    // or when "Check once a week" is on. Sends a plain request with a
    // "GlowDown/<version>" user agent; downloads are checked against SHA256SUMS.txt.
    static class Updates
    {
        public const string Repo = "motormaroon/GlowDown-clean";
        public const string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases?per_page=30";
        public const string ProjectUrl = "https://github.com/" + Repo;
        public const string PageUrl = ProjectUrl + "/releases";

        public static Version Current { get { return Normal(new Version(Program.Version)); } }

        static Version Normal(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        // "v1.2.3" or "1.2" or "v1.2.3-beta" -> 1.2.3; null when it isn't a version.
        public static Version ParseTag(string tag)
        {
            if (tag == null) return null;
            var m = Regex.Match(tag.Trim(), @"^v?(\d+)\.(\d+)(?:\.(\d+))?");
            if (!m.Success) return null;
            return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
        }

        public static bool IsNewer(Release r) { return r != null && r.Version != null && r.Version > Current; }

        public static Release Parse(string json)
        {
            try
            {
                return ParseRelease(new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>);
            }
            catch (Exception) { return null; }
        }

        public static Release Newest(string json)
        {
            var releases = new JavaScriptSerializer().DeserializeObject(json) as object[];
            if (releases == null) return null;
            Release newest = null;
            foreach (var entry in releases)
            {
                var release = ParseRelease(entry as Dictionary<string, object>);
                if (release != null && (newest == null || release.Version > newest.Version)) newest = release;
            }
            return newest;
        }

        static Release ParseRelease(Dictionary<string, object> o)
        {
            object draft;
            if (o == null || (o.TryGetValue("draft", out draft) && Equals(draft, true))) return null;
            var r = new Release { Tag = Get(o, "tag_name"), Page = Get(o, "html_url") ?? PageUrl, Notes = Get(o, "body") };
            r.Version = ParseTag(r.Tag);
            if (r.Version == null) return null;
            var assets = o.ContainsKey("assets") ? o["assets"] as object[] : null;
            if (assets != null)
                foreach (var a in assets)
                {
                    var d = a as Dictionary<string, object>;
                    if (d == null) continue;
                    string name = Get(d, "name"), url = Get(d, "browser_download_url");
                    if (name == null || url == null) continue;
                    if (name.StartsWith("GlowDown-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { r.SetupName = name; r.SetupUrl = url; }
                    else if (name.EndsWith("-portable.zip", StringComparison.OrdinalIgnoreCase)) r.ZipUrl = url;
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) r.SumsUrl = url;
                }
            return r;
        }

        static string Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v as string : null; }

        // The hash for a file in sha256sum format ("<hash>  <name>" or "<hash> *<name>").
        public static string HashFor(string sums, string name)
        {
            if (sums == null) return null;
            foreach (string line in sums.Split('\n'))
            {
                var m = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
                if (m.Success && string.Equals(m.Groups[2].Value.Trim(), name, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value.ToLowerInvariant();
            }
            return null;
        }

        public static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
        }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "GlowDown/" + Program.Version;
            wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return wc;
        }

        // Plain words for a failed request.
        static string Why(Exception e)
        {
            var we = e as WebException;
            var resp = we != null ? we.Response as HttpWebResponse : null;
            if (resp != null && resp.StatusCode == HttpStatusCode.NotFound) return "GitHub did not return a release. Open Releases in your browser to check.";
            if (resp != null && (int)resp.StatusCode == 403) return "GitHub is limiting requests right now; try again later.";
            if (we != null && (we.Status == WebExceptionStatus.NameResolutionFailure || we.Status == WebExceptionStatus.ConnectFailure)) return "Couldn't reach GitHub (offline?).";
            if (we != null && we.Status == WebExceptionStatus.Timeout) return "GitHub didn't answer in time.";
            return "The check failed (" + e.GetType().Name + ").";
        }

        // Runs on a worker thread and reports back on the calling (UI) thread.
        public static void Check(Action<Release, string> done)
        {
            var ui = SynchronizationContext.Current;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Release r = null; string error = null;
                try
                {
                    using (var wc = Client()) r = Newest(wc.DownloadString(ApiUrl));
                    if (r == null) error = "No versioned release was found. Open Releases in your browser to check.";
                }
                catch (Exception e) { error = Why(e); }
                Post(ui, () => done(r, error));
            });
        }

        // Downloads the installer next to its checksums and verifies it. Synchronous; returns
        // the installer's path, or null with the reason. The self-test runs it on file:// URLs.
        public static string DownloadVerified(Release r, string folder, out string error)
        {
            error = null;
            if (r.SetupUrl == null || r.SumsUrl == null) { error = "This release has no installer to download."; return null; }
            try
            {
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, Path.GetFileName(r.SetupName));
                string expected;
                using (var wc = Client())
                {
                    expected = HashFor(wc.DownloadString(r.SumsUrl), r.SetupName);
                    if (expected == null) { error = "The checksum file doesn't list the installer."; return null; }
                    if (File.Exists(target)) File.Delete(target);
                    wc.DownloadFile(r.SetupUrl, target);
                }
                if (Sha256(target) != expected)
                {
                    try { File.Delete(target); } catch (Exception) { }
                    error = "The download didn't match its checksum, so it was deleted.";
                    return null;
                }
                return target;
            }
            catch (Exception e) { error = Why(e); return null; }
        }

        public static void Download(Release r, Action<string, string> done)
        {
            var ui = SynchronizationContext.Current;
            string folder = Path.Combine(Path.GetTempPath(), "GlowDown-update");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error;
                string path = DownloadVerified(r, folder, out error);
                Post(ui, () => done(path, error));
            });
        }

        // The installer closes this copy (GlowDown.exe --exit), updates it, and starts it again.
        public static bool RunInstaller(string path)
        {
            try { Process.Start(new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true }); return true; }
            catch (Exception e) { Log.Error("Starting the installer", e); return false; }
        }

        public static void OpenPage(string url)
        {
            try { Process.Start(new ProcessStartInfo(url ?? PageUrl) { UseShellExecute = true }); }
            catch (Exception e) { Log.Error("Opening the releases page", e); }
        }

        static void Post(SynchronizationContext ui, Action a)
        {
            if (ui != null) ui.Post(delegate { a(); }, null); else a();
        }
    }
}
