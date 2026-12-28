using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ArcaneCrashOlvaso
{
    /// <summary>
    /// One Unreal crash folder. Only the fields named here are read: the same files also hold
    /// login tokens and account ids, which must never reach the window, the clipboard or an export.
    /// </summary>
    internal sealed class CrashReport
    {
        private const string ContextFile = "CrashContext.runtime-xml";
        private const string UserDataFile = "CrashUserData.json";
        private const string Separator = "────────────────────────────────────────────────────────────";

        private string crashType = "";
        private string errorMessage = "";
        private string advice = "";
        private string callStack = "";
        private readonly List<string> details = new List<string>();

        public string Folder { get; private set; }
        public DateTime Time { get; private set; }

        /// <summary>What went wrong in a few words, for the list and for counting repeats.</summary>
        public string Problem { get; private set; }

        private static bool IsCrashFolder(string folder) =>
            File.Exists(Path.Combine(folder, ContextFile)) || File.Exists(Path.Combine(folder, UserDataFile)) ||
            Directory.GetFiles(folder, "*.dmp*").Length > 0;

        /// <summary>Reads every crash below <paramref name="root"/>, newest first. The root may itself be a crash folder.</summary>
        public static List<CrashReport> LoadAll(string root)
        {
            var folders = IsCrashFolder(root) ? new[] { root } : Directory.GetDirectories(root);
            return folders.Where(IsCrashFolder).Select(Load).OrderByDescending(r => r.Time).ToList();
        }

        private static CrashReport Load(string folder)
        {
            var report = new CrashReport { Folder = folder };
            try
            {
                report.Read();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // The game may still be writing the folder; one unreadable crash must not hide the others.
                report.Time = Directory.GetLastWriteTime(folder);
                report.Problem = "Nem olvasható crash";
                report.errorMessage = "Ezt a crasht nem sikerült beolvasni: " + HideUserName(e.Message);
            }
            return report;
        }

        private void Read()
        {
            string xml = ReadShared(Path.Combine(Folder, ContextFile));
            string json = ReadShared(Path.Combine(Folder, UserDataFile));
            MinidumpInfo dump = MinidumpInfo.FromFolder(Folder);

            Time = CrashTime(xml) ?? Directory.GetLastWriteTime(Folder);
            crashType = FirstNonEmpty(XmlValue(xml, "CrashType"), JsonValue(json, "CrashType"));

            // Both files hold the same message, but only the JSON keeps its line breaks.
            string message = HideUserName(FirstNonEmpty(JsonValue(json, "ErrorMessage"), XmlValue(xml, "ErrorMessage")));
            string[] lines = message.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
            errorMessage = lines.Length > 0 ? string.Join(Environment.NewLine, lines) : "(A játék nem írt hibaüzenetet ehhez a crashhez.)";

            bool outOfMemory = XmlValue(xml, "MemoryStats.bIsOOM") == "1";
            string thread = CrashedThread(xml);
            CrashExplanation explanation = CrashExplainer.Explain($"{message} {dump?.CodeText} {crashType}", outOfMemory,
                XmlValue(xml, "BuildVersion"), dump);
            Problem = explanation.Problem;
            advice = explanation.Advice;

            AddDetail("Futásidő a crashig", Duration(XmlValue(xml, "SecondsSinceStart")));
            AddDetail("Kivétel kódja", dump?.CodeText ?? "");
            AddDetail("A hiba helye", dump?.FaultLocation ?? "");
            AddDetail("Összeomlott szál", XmlValue(thread, "ThreadName"));
            AddDetail("Szabad memória", Gigabytes(XmlValue(xml, "MemoryStats.AvailablePhysical"), XmlValue(xml, "MemoryStats.TotalPhysical")));
            AddDetail("Videókártya", FirstNonEmpty(XmlValue(xml, "RHI.AdapterName"), XmlValue(xml, "Misc.PrimaryGPUBrand")));
            AddDetail("Videókártya-driver", XmlValue(xml, "RHI.UserDriverVersion"));
            AddDetail("Grafikus API", XmlValue(xml, "RHI.RHIName"));
            AddDetail("Processzor", XmlValue(xml, "Misc.CPUBrand"));
            AddDetail("Windows", XmlValue(xml, "Misc.OSVersionMajor"));
            AddDetail("Játékverzió", XmlValue(xml, "BuildVersion"));
            AddDetail("ArcaneMP verzió", dump?.ArcaneVersion ?? "");

            string[] mods = JsonValue(json, "ModsActive").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (mods.Length > 0) AddDetail($"Aktív modok ({mods.Length} db, azonosító)", string.Join(", ", mods.Select(m => m.Trim())));

            callStack = string.Join(Environment.NewLine, CallStack(xml, thread, dump?.FaultOffset));
        }

        private void AddDetail(string name, string value)
        {
            if (value.Length > 0) details.Add(name + ": " + value);
        }

        /// <summary>Everything read from the crash. This exact text is shown, copied and exported.</summary>
        public string ToText()
        {
            var text = new StringBuilder();
            text.AppendLine(Time.ToString("yyyy.MM.dd HH:mm:ss") + (crashType.Length > 0 ? "  –  " + crashType : ""));
            AddSection(text, "MI A PROBLÉMA", Problem + "." + (advice.Length > 0 ? Environment.NewLine + advice : ""));
            AddSection(text, "HIBAÜZENET", errorMessage);
            AddSection(text, "RÉSZLETEK", string.Join(Environment.NewLine, details));
            AddSection(text, "HÍVÁSI LÁNC (a hiba helye van felül)", callStack);
            return text.ToString();
        }

        /// <summary>All crashes in one text, starting with how often each problem occurred.</summary>
        public static string ToText(IReadOnlyCollection<CrashReport> reports)
        {
            var text = new StringBuilder();
            text.AppendLine($"ArcaneMP crashek: {reports.Count} db");
            foreach (var group in reports.GroupBy(r => r.Problem).OrderByDescending(g => g.Count()))
                text.AppendLine($"  {group.Count()}x  {group.Key}");
            foreach (CrashReport report in reports)
                text.AppendLine().AppendLine(Separator).Append(report.ToText());
            return text.ToString();
        }

        private static void AddSection(StringBuilder text, string title, string body)
        {
            if (body.Length > 0) text.AppendLine().AppendLine(title).AppendLine(body);
        }

        private static string ReadShared(string path)
        {
            if (!File.Exists(path)) return "";
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                return reader.ReadToEnd();
        }

        // A crashing game can leave a truncated file, which a real XML or JSON parser would reject whole.
        private static string XmlValue(string xml, string tag)
        {
            var match = Regex.Match(xml, "<" + Regex.Escape(tag) + ">(.*?)</" + Regex.Escape(tag) + ">", RegexOptions.Singleline);
            return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : "";
        }

        private static string JsonValue(string json, string key)
        {
            var match = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")", RegexOptions.Singleline);
            if (!match.Success) return "";
            try
            {
                return (new JavaScriptSerializer().Deserialize<string>(match.Groups[1].Value) ?? "").Trim();
            }
            catch (ArgumentException)
            {
                return "";
            }
        }

        private static string CrashedThread(string xml) =>
            Regex.Matches(xml, "<Thread>(.*?)</Thread>", RegexOptions.Singleline).Cast<Match>()
                .Select(m => m.Groups[1].Value).FirstOrDefault(t => t.Contains("<IsCrashed>true</IsCrashed>")) ?? "";

        /// <summary>
        /// The frames from the crash downwards. Unreal's own PCallStack skips a fixed number of frames, which for a
        /// real exception drops the faulting ones, so the crashed thread is used when it contains the faulting address.
        /// </summary>
        private static IEnumerable<string> CallStack(string xml, string crashedThread, ulong? faultOffset)
        {
            string fault = " + 0x" + faultOffset?.ToString("x");
            List<string> fromFault = Frames(XmlValue(crashedThread, "CallStack")).SkipWhile(f => !f.EndsWith(fault)).ToList();
            return fromFault.Count > 0 ? fromFault : Frames(XmlValue(xml, "PCallStack"));
        }

        private static IEnumerable<string> Frames(string stack) =>
            Regex.Matches(stack, @"(\S+)\s+0x[0-9a-fA-F]+\s+\+\s+([0-9a-fA-F]+)").Cast<Match>()
                .Select(frame => $"{frame.Groups[1].Value} + 0x{frame.Groups[2].Value.ToLowerInvariant()}");

        private static string HideUserName(string text) =>
            Regex.Replace(text, @"([A-Za-z]:[\\/]Users[\\/])[^\\/\r\n]+", "$1***", RegexOptions.IgnoreCase);

        private static DateTime? CrashTime(string xml)
        {
            // Unreal stores UTC ticks since year 1, the same unit as DateTime.
            if (!long.TryParse(XmlValue(xml, "TimeOfCrash"), out long ticks)) return null;
            if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks) return null;
            return new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
        }

        private static string Duration(string seconds)
        {
            if (!int.TryParse(seconds, out int total) || total < 0) return "";
            var span = TimeSpan.FromSeconds(total);
            return span.TotalHours >= 1
                ? $"{(int)span.TotalHours} óra {span.Minutes} perc"
                : $"{span.Minutes} perc {span.Seconds} mp";
        }

        private static string Gigabytes(string free, string total)
        {
            if (!ulong.TryParse(free, out ulong freeBytes) || !ulong.TryParse(total, out ulong totalBytes)) return "";
            if (freeBytes == 0) return ""; // the game did not record its memory use
            const double gigabyte = 1024d * 1024 * 1024;
            return $"{freeBytes / gigabyte:0.0} GB / {totalBytes / gigabyte:0.0} GB";
        }

        private static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => v.Length > 0) ?? "";
    }
}
