using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace GrimDawnPerfectRolls;

internal static class Program
{
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint PageExecuteReadWrite = 0x40;
    private const uint ImageScnMemExecute = 0x20000000;
    private const uint ImageScnMemRead = 0x40000000;

    private static readonly BytePattern IntegerRollLocator = BytePattern.Parse(
        "2B C1 8D 88 FF FF FF 7F 0F 48 C1 45 85 C9 89 03 " +
        "?? ?? ?? ?? ?? ?? ?? ?? ?? 41 03 D2 66 0F 6E D2 0F 5B D2 F3 0F 58 D1 0F 28 C2");
    private static readonly BytePattern SkillRollLocator = BytePattern.Parse(
        "2B C1 8D 88 FF FF FF 7F 0F 48 C1 45 85 C9 B9 01 00 00 00 41 89 03 " +
        "?? ?? ?? ?? ?? ?? ?? ?? 41 03 D2 66 0F 6E D2 0F 5B D2 F3 0F 58 D1 0F 28 C2");
    private static readonly BytePattern ConversionLocator = BytePattern.Parse(
        "8B C1 41 89 03 49 8B 49 10 ?? ?? ?? ?? ?? ?? ?? ?? ?? ?? ?? ?? ?? " +
        "F3 0F 58 C2 F3 0F 58 C5 F3 0F 59 04 99 F3 0F 5F C3");
    private static readonly BytePattern OriginalCooldownHandlers = BytePattern.Parse(
        "48 89 5C 24 08 48 89 74 24 10 57 48 83 EC 20 48 8B 02 48 8B FA " +
        "48 8B 51 60 48 8B D9 0F 57 D2 48 8B CF 49 8B F0 FF 50 48 F3 0F 11 43 ?? 48 85 F6 74 ??");
    private static readonly BytePattern MaximumCooldownHandlerTails = BytePattern.Parse(
        "F3 0F 10 4B ?? 0F 28 D0 0F 2E CE 74 ?? 0F 28 C1 B9 01 00 00 00 " +
        "F3 0F 59 C2 F3 0F 59 05 ?? ?? ?? ?? F3 0F 2C C0 85 C0 0F 44 C1");
    private static readonly BytePattern MaximumCooldownBase = BytePattern.Parse(
        "48 83 EC 28 0F 28 D9 0F 57 E4 0F 2F DC 0F 86 ?? ?? ?? ?? " +
        "48 8B 41 10 F3 0F 5F DC 48 8B 49 18");
    private static readonly BytePattern CooldownTableDiscriminator = BytePattern.Parse(
        "B8 01 00 00 00 C3 CC CC CC CC CC CC CC CC CC CC 0F 57 C0 C3 CC CC CC CC");

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Title = "Grim Dawn Perfect Rolls - Runtime Patch";

        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Error.WriteLine();
            Console.Error.WriteLine("Runtime patch failed:");
            Console.Error.WriteLine(ex.Message);
            Console.ResetColor();
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length != 0)
        {
            throw new ArgumentException(
                "This version does not accept game paths or launch options. Run it without arguments.");
        }

        Console.WriteLine("Perfect Rolls monitor is running.");
        Console.WriteLine("Start Grim Dawn normally through Steam, GOG, or any other shortcut.");
        Console.WriteLine("Close this window or press Ctrl+C to stop monitoring.");
        while (true)
        {
            Console.WriteLine();
            Console.WriteLine("Waiting for a Grim Dawn x64 process...");
            var match = WaitForGameModuleIndefinitely();
            Console.WriteLine($"Detected Grim Dawn. PID: {match.Process.Id}");
            try
            {
                var result = ApplyRuntimePatch(match.Process, match.Module.BaseAddress.ToInt64());
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine(result == PatchState.AlreadyPatched
                    ? $"Perfect Rolls is already active in PID {match.Process.Id}."
                    : $"Perfect Rolls was applied to PID {match.Process.Id}.");
                Console.ResetColor();
                Console.WriteLine(
                    "Game.dll remains untouched. All memory changes disappear when the game exits.");
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Error.WriteLine("Could not apply Perfect Rolls to this game process:");
                Console.Error.WriteLine(ex.Message);
                Console.ResetColor();
                Console.WriteLine("The monitor will try again after this game process exits.");
            }

            try
            {
                match.Process.WaitForExit();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // The game exited between detection and waiting, or its wait handle was unavailable.
            }
            finally
            {
                match.Process.Dispose();
            }

            Console.WriteLine("Grim Dawn has exited. Monitoring continues.");
        }
    }

    private static ProcessModuleMatch WaitForGameModuleIndefinitely()
    {
        while (true)
        {
            var match = FindGameWithModule();
            if (match is not null)
            {
                return match;
            }

            Thread.Sleep(250);
        }
    }

    private static ProcessModuleMatch? FindGameWithModule()
    {
        foreach (var process in Process.GetProcessesByName("Grim Dawn"))
        {
            try
            {
                foreach (ProcessModule module in process.Modules)
                {
                    if (string.Equals(module.ModuleName, "Game.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        return new ProcessModuleMatch(process, module);
                    }
                }

                process.Dispose();
            }
            catch
            {
                process.Dispose();
            }
        }

        return null;
    }

    private static PatchState ApplyRuntimePatch(Process process, long moduleBase)
    {
        var access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var processHandle = OpenProcess(access, false, process.Id);
        if (processHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"Could not open the game process. Win32 error: {Marshal.GetLastWin32Error()}");
        }

        try
        {
            var patches = LocatePatches(processHandle, moduleBase);
            if (InspectPatchState(processHandle, moduleBase, patches) == PatchState.AlreadyPatched)
            {
                return PatchState.AlreadyPatched;
            }

            var applied = new List<MemoryPatch>();
            try
            {
                foreach (var patch in patches)
                {
                    WriteBytes(processHandle, moduleBase + patch.Rva, patch.Patched);
                    applied.Add(patch);
                }

                foreach (var patch in patches)
                {
                    var actual = ReadBytes(processHandle, moduleBase + patch.Rva, patch.Patched.Length);
                    if (!actual.SequenceEqual(patch.Patched))
                    {
                        throw new IOException($"Post-write verification failed: {patch.Name}");
                    }
                }
            }
            catch
            {
                foreach (var patch in applied.AsEnumerable().Reverse())
                {
                    try
                    {
                        WriteBytes(processHandle, moduleBase + patch.Rva, patch.Original);
                    }
                    catch
                    {
                        // Preserve the original exception; best-effort rollback only.
                    }
                }

                throw;
            }

            return PatchState.Applied;
        }
        finally
        {
            CloseHandle(processHandle);
        }
    }

    private static PatchState InspectPatchState(
        IntPtr processHandle,
        long moduleBase,
        IReadOnlyList<MemoryPatch> patches)
    {
        var originals = new List<bool>(patches.Count);
        var patched = new List<bool>(patches.Count);
        foreach (var patch in patches)
        {
            var actual = ReadBytes(processHandle, moduleBase + patch.Rva, patch.Original.Length);
            originals.Add(actual.SequenceEqual(patch.Original));
            patched.Add(actual.SequenceEqual(patch.Patched));
        }

        if (patched.All(value => value))
        {
            return PatchState.AlreadyPatched;
        }

        if (originals.All(value => value))
        {
            return PatchState.Applied;
        }

        var unexpectedIndex = Enumerable.Range(0, patches.Count)
            .FirstOrDefault(i => !originals[i] && !patched[i], -1);
        if (unexpectedIndex >= 0)
        {
            throw new InvalidDataException(
                $"A located patch point has unexpected bytes. Refusing to patch: " +
                $"{patches[unexpectedIndex].Name} (RVA 0x{patches[unexpectedIndex].Rva:X})");
        }

        throw new InvalidDataException(
            "The patch points are in a mixed original/patched state. Restart Grim Dawn before trying again.");
    }

    private static List<MemoryPatch> LocatePatches(IntPtr processHandle, long moduleBase)
    {
        var image = ReadModuleImage(processHandle, moduleBase);
        var result = new List<MemoryPatch>();

        var integerLocators = RequireMatches(image, IntegerRollLocator, 2, "integer attribute rolls");
        for (var index = 0; index < integerLocators.Count; index++)
        {
            result.Add(new MemoryPatch(
                $"Integer attribute roll {index + 1}",
                integerLocators[index] + 0x10,
                Bytes("45 0F 45 D9 33 D2 41 F7 F3"),
                Bytes("41 8B D1 FF CA 90 90 90 90")));
        }

        var skillLocator = RequireSingleMatch(image, SkillRollLocator, "skill attribute roll");
        result.Add(new MemoryPatch(
            "Skill attribute roll",
            skillLocator + 0x16,
            Bytes("41 0F 45 C9 33 D2 F7 F1"),
            Bytes("41 8B D1 FF CA 90 90 90")));

        var conversionLocator = RequireSingleMatch(image, ConversionLocator, "damage conversion");
        result.Add(new MemoryPatch(
            "Damage conversion multiplier",
            conversionLocator + 0x09,
            Bytes("F3 48 0F 2A C0 F3 0F 59 C4 F3 0F 59 C1"),
            Bytes("0F 28 C1 90 90 90 90 90 90 90 90 90 90")));

        var originalHandlers = LocateCooldownHandlerGroup(
            image,
            OriginalCooldownHandlers,
            expectedCount: 3,
            fieldOffset: 0x2C,
            functionAdjustment: 0,
            "original cooldown handlers");
        var maximumHandlers = LocateCooldownHandlerGroup(
            image,
            MaximumCooldownHandlerTails,
            expectedCount: 3,
            fieldOffset: 0x04,
            functionAdjustment: -0x40,
            "maximum cooldown handlers");
        var maximumBaseRva = RequireSingleMatch(image, MaximumCooldownBase, "maximum cooldown base handler");
        var discriminatorRva = RequireSingleMatch(
            image,
            CooldownTableDiscriminator,
            "cooldown table discriminator");

        var originalTargets = new[] { 0x40, 0x48, 0x50 }
            .Select(field => moduleBase + originalHandlers[(byte)field])
            .ToArray();
        var maximumTargets = new[] { 0x40, 0x48, 0x50 }
            .Select(field => moduleBase + maximumHandlers[(byte)field])
            .ToArray();
        var maximumBase = moduleBase + maximumBaseRva;
        var discriminator = moduleBase + discriminatorRva;

        var tables = LocateCooldownTables(image, originalTargets, maximumTargets);
        var originalBaseCandidates = tables
            .Select(table => table.BaseHandler)
            .Where(value => value != maximumBase)
            .Distinct()
            .ToArray();
        if (originalBaseCandidates.Length != 1)
        {
            throw new InvalidDataException(
                $"Expected one original cooldown base handler, found {originalBaseCandidates.Length}.");
        }

        var originalBase = originalBaseCandidates[0];
        var targetTables = tables
            .Where(table => table.Discriminator == discriminator &&
                            (table.BaseHandler == originalBase || table.BaseHandler == maximumBase))
            .OrderBy(table => table.Rva)
            .ToArray();
        if (targetTables.Length != 2)
        {
            throw new InvalidDataException(
                $"Expected exactly two cooldown roll tables, found {targetTables.Length}.");
        }

        for (var tableIndex = 0; tableIndex < targetTables.Length; tableIndex++)
        {
            var table = targetTables[tableIndex];
            for (var handlerIndex = 0; handlerIndex < 3; handlerIndex++)
            {
                result.Add(new MemoryPatch(
                    $"Cooldown table {tableIndex + 1} handler {handlerIndex + 1}",
                    table.Rva + handlerIndex * 8,
                    BitConverter.GetBytes(originalTargets[handlerIndex]),
                    BitConverter.GetBytes(maximumTargets[handlerIndex])));
            }

            result.Add(new MemoryPatch(
                $"Cooldown table {tableIndex + 1} base value",
                table.Rva + 0x78,
                BitConverter.GetBytes(originalBase),
                BitConverter.GetBytes(maximumBase)));
        }

        if (result.Count != 12)
        {
            throw new InvalidDataException($"Expected 12 patch points, located {result.Count}.");
        }

        return result;
    }

    private static IReadOnlyList<long> RequireMatches(
        ModuleImage image,
        BytePattern pattern,
        int expectedCount,
        string name)
    {
        var matches = image.FindExecutableMatches(pattern).Order().ToArray();
        if (matches.Length != expectedCount)
        {
            throw new InvalidDataException(
                $"Signature '{name}' expected {expectedCount} unique match(es), found {matches.Length}.");
        }

        return matches;
    }

    private static long RequireSingleMatch(ModuleImage image, BytePattern pattern, string name)
    {
        return RequireMatches(image, pattern, 1, name)[0];
    }

    private static Dictionary<byte, long> LocateCooldownHandlerGroup(
        ModuleImage image,
        BytePattern pattern,
        int expectedCount,
        int fieldOffset,
        long functionAdjustment,
        string name)
    {
        var matches = RequireMatches(image, pattern, expectedCount, name);
        var result = new Dictionary<byte, long>();
        foreach (var match in matches)
        {
            var field = image.ReadByte(match + fieldOffset);
            if (field is not (0x40 or 0x48 or 0x50) ||
                !result.TryAdd(field, match + functionAdjustment))
            {
                throw new InvalidDataException($"Signature '{name}' has an invalid handler layout.");
            }
        }

        if (result.Count != 3)
        {
            throw new InvalidDataException($"Signature '{name}' did not resolve all three handlers.");
        }

        return result;
    }

    private static IReadOnlyList<CooldownTable> LocateCooldownTables(
        ModuleImage image,
        IReadOnlyList<long> originalTargets,
        IReadOnlyList<long> maximumTargets)
    {
        var result = new List<CooldownTable>();
        foreach (var section in image.Sections.Where(section => section.IsReadable && !section.IsExecutable))
        {
            for (var offset = 0; offset <= section.Data.Length - 0x80; offset += 8)
            {
                var firstIsOriginal = PointerTripletMatches(section.Data, offset, originalTargets);
                var firstIsMaximum = PointerTripletMatches(section.Data, offset, maximumTargets);
                if ((!firstIsOriginal && !firstIsMaximum) ||
                    !PointerTripletMatches(section.Data, offset + 0x30, maximumTargets))
                {
                    continue;
                }

                var baseHandler = BitConverter.ToInt64(section.Data, offset + 0x78);
                if (!image.IsExecutableAddress(baseHandler))
                {
                    continue;
                }

                result.Add(new CooldownTable(
                    section.Rva + offset,
                    BitConverter.ToInt64(section.Data, offset + 0x48),
                    baseHandler));
            }
        }

        if (result.Count < 2)
        {
            throw new InvalidDataException($"Expected cooldown handler tables, found {result.Count}.");
        }

        return result;
    }

    private static bool PointerTripletMatches(byte[] data, int offset, IReadOnlyList<long> targets)
    {
        return BitConverter.ToInt64(data, offset) == targets[0] &&
               BitConverter.ToInt64(data, offset + 8) == targets[1] &&
               BitConverter.ToInt64(data, offset + 16) == targets[2];
    }

    private static ModuleImage ReadModuleImage(IntPtr processHandle, long moduleBase)
    {
        var dosHeader = ReadBytes(processHandle, moduleBase, 0x40);
        if (BitConverter.ToUInt16(dosHeader, 0) != 0x5A4D)
        {
            throw new InvalidDataException("Game.dll does not contain a valid DOS header.");
        }

        var ntHeaderRva = BitConverter.ToInt32(dosHeader, 0x3C);
        if (ntHeaderRva <= 0 || ntHeaderRva > 0x100000)
        {
            throw new InvalidDataException("Game.dll contains an invalid PE header offset.");
        }

        var fileHeader = ReadBytes(processHandle, moduleBase + ntHeaderRva, 24);
        if (BitConverter.ToUInt32(fileHeader, 0) != 0x00004550)
        {
            throw new InvalidDataException("Game.dll does not contain a valid PE signature.");
        }

        var sectionCount = BitConverter.ToUInt16(fileHeader, 6);
        var optionalHeaderSize = BitConverter.ToUInt16(fileHeader, 20);
        if (sectionCount is 0 or > 96 || optionalHeaderSize < 0x70)
        {
            throw new InvalidDataException("Game.dll contains an unsupported PE layout.");
        }

        var optionalHeader = ReadBytes(processHandle, moduleBase + ntHeaderRva + 24, optionalHeaderSize);
        if (BitConverter.ToUInt16(optionalHeader, 0) != 0x020B)
        {
            throw new InvalidDataException("Only a 64-bit Game.dll image is supported.");
        }

        var imageSize = BitConverter.ToUInt32(optionalHeader, 0x38);
        var sectionTableAddress = moduleBase + ntHeaderRva + 24 + optionalHeaderSize;
        var sectionHeaders = ReadBytes(processHandle, sectionTableAddress, sectionCount * 40);
        var sections = new List<ImageSection>();
        for (var index = 0; index < sectionCount; index++)
        {
            var offset = index * 40;
            var nameBytes = sectionHeaders.AsSpan(offset, 8);
            var zero = nameBytes.IndexOf((byte)0);
            var name = Encoding.ASCII.GetString(zero >= 0 ? nameBytes[..zero] : nameBytes);
            var virtualSize = BitConverter.ToUInt32(sectionHeaders, offset + 8);
            var rva = BitConverter.ToUInt32(sectionHeaders, offset + 12);
            var rawSize = BitConverter.ToUInt32(sectionHeaders, offset + 16);
            var characteristics = BitConverter.ToUInt32(sectionHeaders, offset + 36);
            var size = virtualSize == 0 ? rawSize : virtualSize;
            if (size == 0 || rva >= imageSize || size > imageSize - rva || size > int.MaxValue)
            {
                continue;
            }

            if ((characteristics & (ImageScnMemExecute | ImageScnMemRead)) == 0)
            {
                continue;
            }

            sections.Add(new ImageSection(
                name,
                rva,
                ReadBytes(processHandle, moduleBase + rva, checked((int)size)),
                characteristics));
        }

        if (sections.Count == 0 || sections.All(section => !section.IsExecutable))
        {
            throw new InvalidDataException("Game.dll does not expose a readable executable section.");
        }

        return new ModuleImage(moduleBase, sections);
    }

    private static byte[] Bytes(string hex)
    {
        return hex.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => byte.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .ToArray();
    }

    private static byte[] ReadBytes(IntPtr process, long address, int length)
    {
        var buffer = new byte[length];
        if (!ReadProcessMemory(
                process,
                new IntPtr(address),
                buffer,
                (UIntPtr)buffer.Length,
                out var read) ||
            read.ToUInt64() != (ulong)buffer.Length)
        {
            throw new IOException(
                $"Could not read game memory at 0x{address:X}. Win32 error: {Marshal.GetLastWin32Error()}");
        }

        return buffer;
    }

    private static void WriteBytes(IntPtr process, long address, byte[] bytes)
    {
        var pointer = new IntPtr(address);
        if (!VirtualProtectEx(
                process,
                pointer,
                (UIntPtr)bytes.Length,
                PageExecuteReadWrite,
                out var oldProtection))
        {
            throw new IOException(
                $"Could not change memory protection at 0x{address:X}. Win32 error: {Marshal.GetLastWin32Error()}");
        }

        try
        {
            if (!WriteProcessMemory(
                    process,
                    pointer,
                    bytes,
                    (UIntPtr)bytes.Length,
                    out var written) ||
                written.ToUInt64() != (ulong)bytes.Length)
            {
                throw new IOException(
                    $"Could not write game memory at 0x{address:X}. Win32 error: {Marshal.GetLastWin32Error()}");
            }

            FlushInstructionCache(process, pointer, (UIntPtr)bytes.Length);
        }
        finally
        {
            VirtualProtectEx(
                process,
                pointer,
                (UIntPtr)bytes.Length,
                oldProtection,
                out _);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(
        uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(
        IntPtr process,
        IntPtr baseAddress,
        [Out] byte[] buffer,
        UIntPtr size,
        out UIntPtr bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(
        IntPtr process,
        IntPtr baseAddress,
        byte[] buffer,
        UIntPtr size,
        out UIntPtr bytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtectEx(
        IntPtr process,
        IntPtr address,
        UIntPtr size,
        uint newProtection,
        out uint oldProtection);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushInstructionCache(
        IntPtr process,
        IntPtr baseAddress,
        UIntPtr size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    private sealed record MemoryPatch(
        string Name,
        long Rva,
        byte[] Original,
        byte[] Patched);

    private sealed record CooldownTable(
        long Rva,
        long Discriminator,
        long BaseHandler);

    private sealed record ImageSection(
        string Name,
        long Rva,
        byte[] Data,
        uint Characteristics)
    {
        public bool IsExecutable => (Characteristics & ImageScnMemExecute) != 0;
        public bool IsReadable => (Characteristics & ImageScnMemRead) != 0;

        public bool ContainsRva(long rva)
        {
            return rva >= Rva && rva < Rva + Data.LongLength;
        }
    }

    private sealed class ModuleImage(long moduleBase, IReadOnlyList<ImageSection> sections)
    {
        public long ModuleBase { get; } = moduleBase;
        public IReadOnlyList<ImageSection> Sections { get; } = sections;

        public IReadOnlyList<long> FindExecutableMatches(BytePattern pattern)
        {
            var result = new List<long>();
            foreach (var section in Sections.Where(section => section.IsExecutable))
            {
                var searchOffset = 0;
                while (searchOffset <= section.Data.Length - pattern.Anchor.Length)
                {
                    var relativeAnchor = section.Data.AsSpan(searchOffset).IndexOf(pattern.Anchor);
                    if (relativeAnchor < 0)
                    {
                        break;
                    }

                    var anchorOffset = searchOffset + relativeAnchor;
                    var candidate = anchorOffset - pattern.AnchorOffset;
                    if (candidate >= 0 &&
                        candidate <= section.Data.Length - pattern.Length &&
                        pattern.IsMatch(section.Data, candidate))
                    {
                        result.Add(section.Rva + candidate);
                    }

                    searchOffset = anchorOffset + 1;
                }
            }

            return result;
        }

        public byte ReadByte(long rva)
        {
            var section = Sections.FirstOrDefault(section => section.ContainsRva(rva)) ??
                          throw new InvalidDataException($"RVA 0x{rva:X} is outside the scanned PE sections.");
            return section.Data[checked((int)(rva - section.Rva))];
        }

        public bool IsExecutableAddress(long address)
        {
            var rva = address - ModuleBase;
            return Sections.Any(section => section.IsExecutable && section.ContainsRva(rva));
        }
    }

    private sealed class BytePattern
    {
        private readonly byte[] values;
        private readonly byte[] masks;

        private BytePattern(byte[] values, byte[] masks, int anchorOffset, byte[] anchor)
        {
            this.values = values;
            this.masks = masks;
            AnchorOffset = anchorOffset;
            Anchor = anchor;
        }

        public int Length => values.Length;
        public int AnchorOffset { get; }
        public byte[] Anchor { get; }

        public static BytePattern Parse(string pattern)
        {
            var tokens = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var values = new byte[tokens.Length];
            var masks = new byte[tokens.Length];
            for (var index = 0; index < tokens.Length; index++)
            {
                if (tokens[index] == "??")
                {
                    continue;
                }

                values[index] = byte.Parse(tokens[index], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                masks[index] = 0xFF;
            }

            var bestStart = -1;
            var bestLength = 0;
            for (var index = 0; index < masks.Length;)
            {
                if (masks[index] == 0)
                {
                    index++;
                    continue;
                }

                var start = index;
                while (index < masks.Length && masks[index] != 0)
                {
                    index++;
                }

                if (index - start > bestLength)
                {
                    bestStart = start;
                    bestLength = index - start;
                }
            }

            if (bestStart < 0)
            {
                throw new ArgumentException("A byte pattern must contain at least one fixed byte.");
            }

            return new BytePattern(
                values,
                masks,
                bestStart,
                values.AsSpan(bestStart, bestLength).ToArray());
        }

        public bool IsMatch(byte[] data, int offset)
        {
            for (var index = 0; index < values.Length; index++)
            {
                if (masks[index] != 0 && data[offset + index] != values[index])
                {
                    return false;
                }
            }

            return true;
        }
    }

    private sealed record ProcessModuleMatch(
        Process Process,
        ProcessModule Module);

    private enum PatchState
    {
        Applied,
        AlreadyPatched
    }
}
