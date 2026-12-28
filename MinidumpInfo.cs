using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ArcaneCrashOlvaso
{
    /// <summary>The exception record of a Windows minidump, with the module it happened in.</summary>
    internal sealed class MinidumpInfo
    {
        private const uint Signature = 0x504D444D; // "MDMP"
        private const uint ModuleListStream = 4;
        private const uint ExceptionStream = 6;
        private const int ModuleRecordSize = 108;

        // Unreal raises these itself, so the faulting address is only its own RaiseException call.
        private const uint UnrealAssert = 0x4000;
        private const uint UnrealGpuCrash = 0x8000;
        private const uint AccessViolation = 0xC0000005;

        private static readonly Dictionary<uint, string> CodeNames = new Dictionary<uint, string>
        {
            [UnrealAssert] = "a motor saját leállítása (assert)",
            [UnrealGpuCrash] = "a motor saját leállítása (GPU-hiba)",
            [0x80000003] = "EXCEPTION_BREAKPOINT",
            [AccessViolation] = "EXCEPTION_ACCESS_VIOLATION",
            [0xC0000006] = "EXCEPTION_IN_PAGE_ERROR",
            [0xC000001D] = "EXCEPTION_ILLEGAL_INSTRUCTION",
            [0xC0000094] = "EXCEPTION_INT_DIVIDE_BY_ZERO",
            [0xC00000FD] = "EXCEPTION_STACK_OVERFLOW",
            [0xC0000374] = "HEAP_CORRUPTION",
            [0xC0000409] = "STACK_BUFFER_OVERRUN",
            [0xE06D7363] = "C++ exception",
        };

        private uint code;

        public string CodeText => $"0x{code:X8}" + (CodeNames.TryGetValue(code, out string name) ? $" ({name})" : "");

        /// <summary>File the crash happened in; empty when the address says nothing about the cause.</summary>
        public string FaultModule { get; private set; } = "";

        public string FaultVersion { get; private set; } = "";

        /// <summary>Offset of the faulting address in its module; null when <see cref="FaultModule"/> is empty.</summary>
        public ulong? FaultOffset { get; private set; }

        /// <summary>
        /// True when the crash read item -1 of a list: the game looked something up, did not find it, and used the
        /// "not found" answer as a position. The address of that code is no help, because it changes with every update.
        /// </summary>
        public bool ReadsMissingItem { get; private set; }

        /// <summary>Version of the ArcaneMP client that was loaded; empty when it was not.</summary>
        public string ArcaneVersion { get; private set; } = "";

        public string FaultLocation => FaultOffset == null ? ""
            : FaultModule + (FaultVersion.Length > 0 ? $" ({FaultVersion})" : "") + $" + 0x{FaultOffset:X}";

        /// <summary>Reads a dump from a seekable stream; null when it is not a dump. Throws when it is cut off.</summary>
        public static MinidumpInfo Read(Stream stream)
        {
            var reader = new BinaryReader(stream, Encoding.Unicode);
            stream.Position = 0;
            if (reader.ReadUInt32() != Signature) return null;
            reader.ReadUInt32();
            uint streamCount = reader.ReadUInt32();
            uint directory = reader.ReadUInt32();

            long exceptionAt = -1, modulesAt = -1;
            for (uint i = 0; i < Math.Min(streamCount, 256); i++)
            {
                stream.Position = directory + 12L * i;
                uint type = reader.ReadUInt32();
                reader.ReadUInt32();
                uint offset = reader.ReadUInt32();
                if (type == ExceptionStream) exceptionAt = offset;
                if (type == ModuleListStream) modulesAt = offset;
            }
            if (exceptionAt < 0) return null;

            stream.Position = exceptionAt + 8;
            var info = new MinidumpInfo { code = reader.ReadUInt32() };
            stream.Position = exceptionAt + 24;
            ulong address = reader.ReadUInt64();
            List<Module> modules = modulesAt < 0 ? new List<Module>() : ReadModules(reader, modulesAt);

            info.ArcaneVersion = modules.FirstOrDefault(m => m.Name.Equals("ArcaneMPClient.dll", StringComparison.OrdinalIgnoreCase))?.Version ?? "";
            Module faulting = modules.FirstOrDefault(m => address >= m.Start && address - m.Start < m.Size);
            if (faulting != null && info.code != UnrealAssert && info.code != UnrealGpuCrash)
            {
                info.FaultModule = faulting.Name;
                info.FaultVersion = faulting.Version;
                info.FaultOffset = address - faulting.Start;
                info.ReadsMissingItem = info.code == AccessViolation && FindMissingItem(reader, exceptionAt);
            }
            return info;
        }

        private static bool FindMissingItem(BinaryReader reader, long exceptionAt)
        {
            const int accessedAddressAt = 48, contextAt = 164; // in the exception stream
            const int raxAt = 0x78, rdxAt = 0x88; // in the x64 thread context

            Stream stream = reader.BaseStream;
            stream.Position = exceptionAt + accessedAddressAt;
            ulong accessed = reader.ReadUInt64();
            stream.Position = exceptionAt + contextAt;
            long context = reader.ReadUInt32();
            stream.Position = context + raxAt;
            ulong list = reader.ReadUInt64();
            stream.Position = context + rdxAt;
            long item = reader.ReadInt64();
            return item == -1 && accessed == list - 8; // the items are 8 bytes each
        }

        private static List<Module> ReadModules(BinaryReader reader, long modulesAt)
        {
            Stream stream = reader.BaseStream;
            stream.Position = modulesAt;
            uint count = Math.Min(reader.ReadUInt32(), 4096);
            var modules = new List<Module>();
            for (uint i = 0; i < count; i++)
            {
                stream.Position = modulesAt + 4 + (long)ModuleRecordSize * i;
                var module = new Module { Start = reader.ReadUInt64(), Size = reader.ReadUInt32() };
                reader.ReadUInt64(); // checksum and timestamp
                uint nameAt = reader.ReadUInt32();
                reader.ReadUInt64(); // version signature and structure version
                uint high = reader.ReadUInt32(), low = reader.ReadUInt32();
                if (high != 0 || low != 0) module.Version = $"{high >> 16}.{high & 0xFFFF}.{low >> 16}.{low & 0xFFFF}";

                stream.Position = nameAt;
                int length = (int)Math.Min(reader.ReadUInt32(), 1024);
                string path = Encoding.Unicode.GetString(reader.ReadBytes(length));
                // Only the file name: the full path can hold the Windows user name.
                module.Name = path.Substring(path.LastIndexOf('\\') + 1);
                modules.Add(module);
            }
            return modules;
        }

        private sealed class Module
        {
            public ulong Start;
            public uint Size;
            public string Name = "";
            public string Version = "";
        }
    }
}
