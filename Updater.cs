using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ArcaneCrashOlvaso
{
    /// <summary>
    /// Replaces the exe with the newest GitHub release. Windows lets a running exe be renamed but not overwritten,
    /// so the old one is moved aside and deleted at the next start, which is also when the new version first runs.
    /// </summary>
    internal sealed class Updater
    {
        public const string DownloadPage = "https://github.com/GraceLutz/ArcaneMPCrashdumper/releases/latest";
        private const string LatestRelease = "https://api.github.com/repos/GraceLutz/ArcaneMPCrashdumper/releases/latest";

        private static readonly AssemblyName Own = Assembly.GetExecutingAssembly().GetName();

        /// <summary>The newer version on GitHub.</summary>
        public Version Version { get; private set; }

        /// <summary>False when the new version has to be downloaded by hand, for example because the folder is read-only.</summary>
        public bool Installed { get; private set; }

        /// <summary>Null when there is nothing newer or GitHub cannot be reached. Blocks, so call it in the background.</summary>
        public static Updater Run()
        {
            Release release;
            try
            {
                release = new JavaScriptSerializer().Deserialize<Release>(Encoding.UTF8.GetString(Download(LatestRelease)));
            }
            catch (Exception e) when (e is WebException || e is ArgumentException || e is InvalidOperationException)
            {
                return null; // offline, or nothing is released yet
            }
            finally
            {
                TryDelete(Application.ExecutablePath + ".old");
            }

            if (!Version.TryParse((release?.tag_name ?? "").TrimStart('v', 'V'), out Version latest) || latest <= Own.Version) return null;
            return new Updater { Version = latest, Installed = Install(release, Application.ExecutablePath) };
        }

        private static bool Install(Release release, string exe)
        {
            string fresh = exe + ".new", old = exe + ".old";
            try
            {
                File.WriteAllBytes(fresh, DownloadProgram(release));
                AssemblyName name = AssemblyName.GetAssemblyName(fresh);
                if (name.Name != Own.Name || name.Version <= Own.Version) throw new InvalidDataException("Not a newer version of this program.");

                File.Move(exe, old);
                try
                {
                    File.Move(fresh, exe);
                }
                catch
                {
                    File.Move(old, exe);
                    throw;
                }
                return true;
            }
            catch (Exception e) when (e is WebException || e is IOException || e is UnauthorizedAccessException ||
                                      e is InvalidDataException || e is BadImageFormatException)
            {
                TryDelete(fresh);
                return false;
            }
        }

        /// <summary>The exe from the release, which may be attached as it is or in a ZIP.</summary>
        private static byte[] DownloadProgram(Release release)
        {
            Asset asset = Find(release, ".exe") ?? Find(release, ".zip") ?? throw new InvalidDataException("No program is attached to the release.");
            byte[] file = Download(asset.browser_download_url);
            using (var sha256 = SHA256.Create())
            {
                string digest = "sha256:" + string.Concat(sha256.ComputeHash(file).Select(b => b.ToString("x2")));
                if (asset.digest != null && !asset.digest.Equals(digest, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The download is damaged.");
            }
            if (HasExtension(asset.name, ".exe")) return file;

            using (var zip = new ZipArchive(new MemoryStream(file)))
            {
                ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e => HasExtension(e.Name, ".exe")) ?? throw new InvalidDataException("No program in the ZIP.");
                using (Stream content = entry.Open())
                using (var program = new MemoryStream())
                {
                    content.CopyTo(program);
                    return program.ToArray();
                }
            }
        }

        private static Asset Find(Release release, string extension) =>
            release.assets?.FirstOrDefault(asset => HasExtension(asset.name, extension));

        private static bool HasExtension(string name, string extension) => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

        private static byte[] Download(string url)
        {
            using (var client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = Own.Name; // GitHub refuses requests without one
                return client.DownloadData(url);
            }
        }

        private static void TryDelete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Still in use or read-only; the next start tries again.
            }
        }

        // Named as in the GitHub API.
        private sealed class Release
        {
            public string tag_name { get; set; }
            public Asset[] assets { get; set; }
        }

        private sealed class Asset
        {
            public string name { get; set; }
            public string digest { get; set; }
            public string browser_download_url { get; set; }
        }
    }
}
