using System.Linq;
using System.Text.RegularExpressions;

namespace ArcaneCrashOlvaso
{
    /// <summary>What went wrong, in plain Hungarian.</summary>
    internal sealed class CrashExplanation
    {
        /// <summary>The problem in a few words, for the list and the top of the report.</summary>
        public string Problem { get; }

        /// <summary>Likely causes and what to try; empty for an unknown error.</summary>
        public string Advice { get; }

        public CrashExplanation(string problem, string advice)
        {
            Problem = problem;
            Advice = advice;
        }
    }

    internal static class CrashExplainer
    {
        private const string GpuAdvice =
            "ArcaneMP alatt ez több különböző gépen is előfordult, ezért elsőként a modokra vagy a játékra gyanakodj: próbálj ki " +
            "egy olyan szervert, amely nem kér modokat. Ha ott is összeomlik, jöhet a tuning kikapcsolása, majd egy másik driver.";

        // Offsets are only valid for the build they were found in.
        private const string KnownBugBuild = "1.0.2206568";
        private const string KnownBugModule = "HogwartsLegacy.exe";

        // Two copies of a loop that uses a failed lookup (-1) as an array index. Seen on three unrelated PCs.
        private static readonly ulong[] MissingItemOffsets = { 0x1A2FBEE, 0x1A39D79 };

        private static readonly CrashExplanation MissingItem = new CrashExplanation(
            "Ismert játékhiba, nem a géped hibája",
            "A játék olyan elemet akart betölteni egy listából, amely nincs benne. Ugyanez több különböző gépen is előfordult, ezért " +
            "driver vagy beállítás nem segít rajta: a játékban, az ArcaneMP-ben vagy egy modban kell kijavítani. Addig próbálj ki egy " +
            "olyan szervert, amely nem kér modokat.");

        private static readonly CrashExplanation OutOfMemory = new CrashExplanation(
            "Elfogyott a memória",
            "A RAM vagy a videómemória telt be. Zárj be más programokat, vedd lejjebb a textúraminőséget, " +
            "és hagyd a Windowsra a lapozófájl méretét.");

        // The first match wins, so the more specific patterns come first.
        private static readonly (string Pattern, CrashExplanation Explanation)[] Known =
        {
            (@"out of (video )?memory|E_OUTOFMEMORY", OutOfMemory),
            (@"DXGI_ERROR_DEVICE_HUNG", new CrashExplanation(
                "Lefagyott a videókártya",
                "A videókártya nem végzett időben a kapott munkával, ezért a Windows leállította. " + GpuAdvice)),
            (@"DXGI_ERROR_DEVICE_|DXGI_ERROR_DRIVER_|D3D device (being )?lost|GPUCrash", new CrashExplanation(
                "Leállt a videókártya vagy a drivere",
                "A játék elvesztette a kapcsolatot a videókártyával. " + GpuAdvice)),
            (@"EXCEPTION_ACCESS_VIOLATION", new CrashExplanation(
                "Programhiba (rossz memóriacím)",
                "A játék, az ArcaneMP vagy egy mod olyan memóriát akart használni, amelyet nem lehet. A hiba helye a részleteknél " +
                "látszik; ha az a HogwartsLegacy.exe, attól még egy mod is okozhatta. Ha ismétlődik, próbálj ki egy olyan szervert, amely nem kér modokat.")),
            (@"EXCEPTION_STACK_OVERFLOW", new CrashExplanation(
                "Programhiba (végtelen ismétlődés)",
                "Betelt a program hívási verme. Ezt a játék vagy egy mod hibája okozza.")),
            (@"EXCEPTION_IN_PAGE_ERROR", new CrashExplanation(
                "Lemezolvasási hiba",
                "A Windows nem tudott beolvasni egy fájlrészt. Ellenőrizd a meghajtó állapotát és a játékfájlokat.")),
            (@"EXCEPTION_ILLEGAL_INSTRUCTION", new CrashExplanation(
                "Hibás processzorutasítás",
                "Sérült fájl, instabil processzortuning vagy nem támogatott processzor lehet az oka.")),
            (@"serial size mismatch|corrupt data|failed to (open|load|read)", new CrashExplanation(
                "Sérült vagy hiányzó fájl",
                "Egy játékfájl vagy mod sérült, hiányzik, vagy nem ehhez a játékverzióhoz való. " +
                "Ellenőriztesd a játékfájlokat az indítóban, és frissítsd a modokat.")),
            (@"assert", new CrashExplanation(
                "A játékmotor hibát talált és leállt",
                "A lenti hibaüzenet írja le, mi volt a gond.")),
        };

        public static CrashExplanation Explain(string evidence, bool outOfMemory, string gameBuild, MinidumpInfo dump)
        {
            if (outOfMemory) return OutOfMemory;
            if (gameBuild == KnownBugBuild && dump?.FaultModule == KnownBugModule &&
                MissingItemOffsets.Any(offset => offset == dump.FaultOffset)) return MissingItem;
            return Known.FirstOrDefault(k => Regex.IsMatch(evidence, k.Pattern, RegexOptions.IgnoreCase)).Explanation
                ?? new CrashExplanation("Ismeretlen hiba", "");
        }
    }
}
