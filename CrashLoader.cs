using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace ArcaneCrashOlvaso
{
    /// <summary>
    /// Finds the crashes in folders and in ZIP or RAR files. Archives are read in memory and never unpacked to
    /// disk: the crash files hold login tokens, which must not be left behind in a temporary folder.
    /// </summary>
    internal static class CrashLoader
    {
        private const string ContextFile = "CrashContext.runtime-xml";
        private const string UserDataFile = "CrashUserData.json";

        // Enough to find ArcaneMP\Saved\Crashes\<crash> from the folder above, without searching a whole drive.
        private const int MaxFolderDepth = 4;

        /// <summary>
        /// Reads every crash in the given folders and archives, newest first.
        /// <paramref name="problems"/> gets one message for each path that gave no crash.
        /// </summary>
        public static List<CrashReport> Load(IEnumerable<string> paths, out List<string> problems)
        {
            var reports = new List<CrashReport>();
            problems = new List<string>();
            foreach (string path in paths)
            {
                try
                {
                    bool isFile = File.Exists(path);
                    if (!isFile && !Directory.Exists(path))
                    {
                        problems.Add("Ez a mappa vagy fájl nem létezik ezen a gépen:\r\n" + path);
                        continue;
                    }
                    List<CrashReport> found = isFile ? FromArchive(path) : CrashFolders(path, MaxFolderDepth).Select(FromFolder).ToList();
                    if (found.Count == 0) problems.Add("Nincs benne crash:\r\n" + path);
                    reports.AddRange(found);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    problems.Add("Nem sikerült beolvasni:\r\n" + path + "\r\n" + e.Message);
                }
            }
            return reports.OrderByDescending(r => r.Time).ToList();
        }

        private static List<string> CrashFolders(string folder, int depth)
        {
            if (Directory.GetFiles(folder).Any(IsCrashFile)) return new List<string> { folder };

            var found = new List<string>();
            if (depth == 0) return found;
            foreach (string child in Directory.GetDirectories(folder))
            {
                try
                {
                    found.AddRange(CrashFolders(child, depth - 1));
                }
                catch (UnauthorizedAccessException)
                {
                    // A protected folder cannot be one of the game's own.
                }
            }
            return found;
        }

        private static CrashReport FromFolder(string folder)
        {
            DateTime saved = Directory.GetLastWriteTime(folder);
            try
            {
                var crash = new CrashFiles();
                foreach (string file in Directory.GetFiles(folder).Where(IsCrashFile).OrderBy(IsPackedDump))
                    crash.Add(file, () => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return crash.ToReport(folder, saved);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // The game may still be writing the folder; one unreadable crash must not hide the others.
                return CrashReport.Unreadable(folder, saved, e.Message);
            }
        }

        private static IOException PasswordProtected() =>
            new IOException("A fájl jelszóval védett. Csomagold ki, és a kicsomagolt mappát húzd be.");

        private static List<CrashReport> FromArchive(string path)
        {
            var crashes = new Dictionary<string, CrashFiles>(StringComparer.OrdinalIgnoreCase);

            void Read(IEntry entry, Func<Stream> open)
            {
                if (entry.IsDirectory || entry.Key == null || !IsCrashFile(entry.Key)) return;
                if (entry.IsEncrypted) throw PasswordProtected();
                string folder = entry.Key.Substring(0, entry.Key.Length - FileName(entry.Key).Length);
                if (!crashes.TryGetValue(folder, out CrashFiles crash)) crashes.Add(folder, crash = new CrashFiles());
                crash.Add(entry.Key, open);
            }

            try
            {
                using (IArchive archive = ArchiveFactory.OpenArchive(path))
                {
                    if (archive.IsSolid)
                    {
                        // Opening one entry of a solid archive unpacks everything before it, so go through it once.
                        using (IReader reader = archive.ExtractAllEntries())
                            while (reader.MoveToNextEntry())
                                Read(reader.Entry, reader.OpenEntryStream);
                    }
                    else
                    {
                        foreach (IArchiveEntry entry in archive.Entries) Read(entry, entry.OpenEntryStream);
                    }
                }
            }
            catch (SharpCompress.Common.CryptographicException)
            {
                throw PasswordProtected();
            }
            catch (Exception e) when (!(e is IOException || e is UnauthorizedAccessException || e is OutOfMemoryException))
            {
                // A damaged archive can fail anywhere inside the library, not only with its own exceptions.
                throw new IOException("Ez nem ZIP vagy RAR fájl, vagy sérült. Ha letöltötted, próbáld újra letölteni.", e);
            }
            return crashes.Values.Select(crash => crash.ToReport(path, File.GetLastWriteTime(path))).ToList();
        }

        private static string FileName(string path) => path.Substring(path.LastIndexOfAny(new[] { '/', '\\' }) + 1);

        private static bool IsCrashFile(string path)
        {
            string name = FileName(path);
            return name.Equals(ContextFile, StringComparison.OrdinalIgnoreCase) ||
                   name.Equals(UserDataFile, StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) || IsPackedDump(name);
        }

        private static bool IsPackedDump(string name) => name.EndsWith(".dmp.gzip", StringComparison.OrdinalIgnoreCase);

        /// <summary>What was read so far from the files of one crash.</summary>
        private sealed class CrashFiles
        {
            private string context = "";
            private string userData = "";
            private MinidumpInfo dump;

            public void Add(string path, Func<Stream> open)
            {
                string name = FileName(path);
                if (name.Equals(ContextFile, StringComparison.OrdinalIgnoreCase)) context = ReadText(open);
                else if (name.Equals(UserDataFile, StringComparison.OrdinalIgnoreCase)) userData = ReadText(open);
                else if (dump == null) dump = ReadDump(open, IsPackedDump(name)); // the packed dump is a copy of the other one
            }

            public CrashReport ToReport(string location, DateTime saved) => new CrashReport(location, context, userData, dump, saved);

            private static string ReadText(Func<Stream> open)
            {
                using (var reader = new StreamReader(open(), Encoding.UTF8))
                    return reader.ReadToEnd();
            }

            private static MinidumpInfo ReadDump(Func<Stream> open, bool packed)
            {
                try
                {
                    using (Stream file = open())
                    {
                        if (file.CanSeek && !packed) return MinidumpInfo.Read(file);
                        using (Stream content = packed ? new GZipStream(file, CompressionMode.Decompress) : file)
                        using (var memory = new MemoryStream())
                        {
                            content.CopyTo(memory);
                            return MinidumpInfo.Read(memory);
                        }
                    }
                }
                catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException ||
                                          e is UnauthorizedAccessException || e is OutOfMemoryException)
                {
                    return null; // the text files still describe the crash without the dump
                }
            }
        }
    }
}
