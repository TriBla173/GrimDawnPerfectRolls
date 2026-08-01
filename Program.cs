using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace GrimDawnPerfectRolls;

internal static class Program
{
    private const string ExpectedGameDllSha256 =
        "692E95458FFFF086489727B385796EF8831296A9F04E8B28F9E75A7C0DE1B807";

    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint PageExecuteReadWrite = 0x40;
    private const uint DontResolveDllReferences = 0x00000001;

    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(60);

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
        var options = Options.Parse(args);
        var runningAtStart = FindGameWithModule();
        var gameExe = ResolveGameExecutable(options.GamePath, runningAtStart?.Process);
        var gameDll = Path.Combine(Path.GetDirectoryName(gameExe)!, "Game.dll");

        VerifyOfficialGameDll(gameDll);
        Console.WriteLine("Official Game.dll verified.");
        Console.WriteLine($"Path: {gameDll}");

        if (options.CheckOnly)
        {
            Console.WriteLine("Check complete. No files were modified.");
            return 0;
        }

        if (options.SelfTest)
        {
            RunSelfTest(gameDll);
            return 0;
        }

        ProcessModuleMatch match;
        if (runningAtStart is not null)
        {
            match = runningAtStart;
            Console.WriteLine($"Found a running game process. PID: {match.Process.Id}");
            Console.WriteLine("If a character is already loaded, return to the main menu and reload it.");
        }
        else
        {
            Console.WriteLine("Starting Grim Dawn x64 through Steam...");
            StartGame(gameExe);
            match = WaitForGameModule(LaunchTimeout);
        }

        while (true)
        {
            var result = ApplyRuntimePatch(match.Process, match.Module.BaseAddress.ToInt64());
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine(result == PatchState.AlreadyPatched
                ? $"Perfect Rolls is already active in PID {match.Process.Id}."
                : $"Perfect Rolls was applied to PID {match.Process.Id}.");
            Console.ResetColor();
            Console.WriteLine("Game.dll remains untouched. All memory changes disappear when the game exits.");

            if (options.NoWait)
            {
                var replacement = WaitForReplacement(match, TimeSpan.FromSeconds(10));
                if (replacement is null)
                {
                    break;
                }

                Console.WriteLine(
                    $"Steam process handoff detected: PID {match.Process.Id} -> {replacement.Process.Id}");
                match = replacement;
                continue;
            }

            Console.WriteLine("The launcher will remain open and monitor Steam process handoffs...");
            try
            {
                match.Process.WaitForExit();
            }
            catch (InvalidOperationException)
            {
                // The process exited between patching and waiting.
            }

            var next = TryWaitForGameModule(TimeSpan.FromSeconds(10));
            if (next is null)
            {
                Console.WriteLine("Grim Dawn has exited.");
                break;
            }

            Console.WriteLine($"Steam started a replacement game process. Attaching to PID {next.Process.Id}...");
            match = next;
        }

        return 0;
    }

    private static void StartGame(string gameExe)
    {
        try
        {
            var steamStart = new ProcessStartInfo
            {
                FileName = "steam://rungameid/219990",
                UseShellExecute = true
            };
            var steam = Process.Start(steamStart);
            if (steam is not null)
            {
                steam.Dispose();
                return;
            }
        }
        catch
        {
            // Fall back to the executable when the Steam URL handler is unavailable.
        }

        var directStart = new ProcessStartInfo
        {
            FileName = gameExe,
            WorkingDirectory = Path.GetDirectoryName(gameExe)!,
            UseShellExecute = true
        };

        var started = Process.Start(directStart);
        if (started is null)
        {
            throw new InvalidOperationException("Could not start Grim Dawn through Steam or Grim Dawn.exe.");
        }
        started.Dispose();
    }

    private static ProcessModuleMatch WaitForGameModule(TimeSpan timeout)
    {
        return TryWaitForGameModule(timeout) ??
               throw new TimeoutException($"Timed out waiting for Game.dll ({timeout.TotalSeconds:0} seconds).");
    }

    private static ProcessModuleMatch? TryWaitForGameModule(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var match = FindGameWithModule();
            if (match is not null)
            {
                return match;
            }

            Thread.Sleep(25);
        }

        return null;
    }

    private static ProcessModuleMatch? WaitForReplacement(
        ProcessModuleMatch current,
        TimeSpan watchDuration)
    {
        var deadline = DateTime.UtcNow + watchDuration;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (current.Process.HasExited)
                {
                    return TryWaitForGameModule(TimeSpan.FromSeconds(10));
                }
            }
            catch (InvalidOperationException)
            {
                return TryWaitForGameModule(TimeSpan.FromSeconds(10));
            }

            Thread.Sleep(50);
        }

        return null;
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

    private static string ResolveGameExecutable(string? explicitPath, Process? running)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return NormalizeGameExecutable(explicitPath);
        }

        if (running is not null)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(running.MainModule?.FileName))
                {
                    return NormalizeGameExecutable(running.MainModule.FileName);
                }
            }
            catch
            {
                // Fall through to installed-path discovery.
            }
        }

        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, @"x64\Grim Dawn.exe"),
            Path.Combine(Environment.CurrentDirectory, @"x64\Grim Dawn.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                @"Steam\steamapps\common\Grim Dawn\x64\Grim Dawn.exe")
        };

        foreach (var root in GetSteamLibraryRoots())
        {
            candidates.Add(Path.Combine(root, @"steamapps\common\Grim Dawn\x64\Grim Dawn.exe"));
        }

        var found = candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(File.Exists);

        if (found is null)
        {
            throw new FileNotFoundException(
                "Grim Dawn x64 was not found. Extract this launcher into the Grim Dawn installation " +
                "folder, or use --game \"full path to x64\\Grim Dawn.exe\".");
        }

        return Path.GetFullPath(found);
    }

    private static string NormalizeGameExecutable(string path)
    {
        var fullPath = Path.GetFullPath(path.Trim('"'));
        if (Directory.Exists(fullPath))
        {
            fullPath = Path.Combine(fullPath, "Grim Dawn.exe");
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Grim Dawn.exe was not found.", fullPath);
        }

        if (!string.Equals(Path.GetFileName(fullPath), "Grim Dawn.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("--game must point to x64\\Grim Dawn.exe.");
        }

        return fullPath;
    }

    private static IEnumerable<string> GetSteamLibraryRoots()
    {
        var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var registryPath in new[]
                 {
                     @"HKEY_CURRENT_USER\Software\Valve\Steam",
                     @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam"
                 })
        {
            var valueName = registryPath.StartsWith("HKEY_CURRENT_USER", StringComparison.Ordinal)
                ? "SteamPath"
                : "InstallPath";
            var value = Registry.GetValue(registryPath, valueName, null) as string;
            if (!string.IsNullOrWhiteSpace(value))
            {
                steamRoots.Add(value);
            }
        }

        foreach (var steamRoot in steamRoots.ToArray())
        {
            var libraryFile = Path.Combine(steamRoot, @"steamapps\libraryfolders.vdf");
            if (!File.Exists(libraryFile))
            {
                continue;
            }

            foreach (var line in File.ReadLines(libraryFile))
            {
                var marker = "\"path\"";
                var markerIndex = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerIndex < 0)
                {
                    continue;
                }

                var remainder = line[(markerIndex + marker.Length)..].Trim();
                if (remainder.Length >= 2 && remainder[0] == '"' && remainder[^1] == '"')
                {
                    steamRoots.Add(remainder[1..^1].Replace(@"\\", @"\"));
                }
            }
        }

        return steamRoots;
    }

    private static void VerifyOfficialGameDll(string gameDll)
    {
        if (!File.Exists(gameDll))
        {
            throw new FileNotFoundException("Game.dll was not found in the x64 folder.", gameDll);
        }

        using var stream = File.OpenRead(gameDll);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        if (!string.Equals(hash, ExpectedGameDllSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "Game.dll is not the supported official version.\n" +
                $"Current SHA256:  {hash}\n" +
                $"Expected SHA256: {ExpectedGameDllSha256}\n" +
                "Restore the official file first. The patch must also be updated after a game update.");
        }
    }

    private static void RunSelfTest(string gameDll)
    {
        var module = LoadLibraryEx(gameDll, IntPtr.Zero, DontResolveDllReferences);
        if (module == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"Could not map a Game.dll self-test image. Win32 error: {Marshal.GetLastWin32Error()}");
        }

        try
        {
            using var current = Process.GetCurrentProcess();
            var result = ApplyRuntimePatch(current, module.ToInt64());
            if (result != PatchState.Applied)
            {
                throw new InvalidOperationException("The self-test image was unexpectedly already patched.");
            }

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("Offline memory self-test passed: all 12 patches were written and verified.");
            Console.ResetColor();
            Console.WriteLine("The self-test used a temporary memory image and did not start or modify the game.");
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    private static PatchState ApplyRuntimePatch(Process process, long moduleBase)
    {
        var patches = CreatePatches(moduleBase);
        var access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        var processHandle = OpenProcess(access, false, process.Id);
        if (processHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"Could not open the game process. Win32 error: {Marshal.GetLastWin32Error()}");
        }

        try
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

            if (!originals.All(value => value))
            {
                var index = Enumerable.Range(0, patches.Count)
                    .First(i => !originals[i]);
                throw new InvalidDataException(
                    $"Game memory does not match the supported version. Refusing to patch: {patches[index].Name} " +
                    $"(RVA 0x{patches[index].Rva:X})");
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

    private static List<MemoryPatch> CreatePatches(long moduleBase)
    {
        var result = new List<MemoryPatch>
        {
            new(
                "Character attribute roll",
                0x000B9056,
                Bytes("45 0F 45 D9 33 D2 41 F7 F3"),
                Bytes("41 8B D1 FF CA 90 90 90 90")),
            new(
                "Damage and defense attribute roll",
                0x001775AD,
                Bytes("45 0F 45 D9 33 D2 41 F7 F3"),
                Bytes("41 8B D1 FF CA 90 90 90 90")),
            new(
                "Skill attribute roll",
                0x005082E2,
                Bytes("41 0F 45 C9 33 D2 F7 F1"),
                Bytes("41 8B D1 FF CA 90 90 90")),
            new(
                "Damage conversion multiplier",
                0x0016929A,
                Bytes("F3 48 0F 2A C0 F3 0F 59 C4 F3 0F 59 C1"),
                Bytes("0F 28 C1 90 90 90 90 90 90 90 90 90 90"))
        };

        AddPointerPatch(result, moduleBase, "Cooldown modifier prefix", 0x00768618, 0x005063C0, 0x005067B0);
        AddPointerPatch(result, moduleBase, "Cooldown modifier suffix", 0x00768620, 0x00506450, 0x00506870);
        AddPointerPatch(result, moduleBase, "Cooldown modifier record", 0x00768628, 0x005064E0, 0x00506930);
        AddPointerPatch(result, moduleBase, "Cooldown modifier base value", 0x00768690, 0x00507FB0, 0x005080F0);
        AddPointerPatch(result, moduleBase, "Cooldown value prefix", 0x00768778, 0x005063C0, 0x005067B0);
        AddPointerPatch(result, moduleBase, "Cooldown value suffix", 0x00768780, 0x00506450, 0x00506870);
        AddPointerPatch(result, moduleBase, "Cooldown value record", 0x00768788, 0x005064E0, 0x00506930);
        AddPointerPatch(result, moduleBase, "Cooldown value base", 0x007687F0, 0x00507FB0, 0x005080F0);
        return result;
    }

    private static void AddPointerPatch(
        ICollection<MemoryPatch> patches,
        long moduleBase,
        string name,
        long pointerRva,
        long originalTargetRva,
        long patchedTargetRva)
    {
        patches.Add(new MemoryPatch(
            name,
            pointerRva,
            BitConverter.GetBytes(moduleBase + originalTargetRva),
            BitConverter.GetBytes(moduleBase + patchedTargetRva)));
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

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadLibraryEx(
        string fileName,
        IntPtr fileHandle,
        uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeLibrary(IntPtr module);

    private sealed record MemoryPatch(
        string Name,
        long Rva,
        byte[] Original,
        byte[] Patched);

    private sealed record ProcessModuleMatch(
        Process Process,
        ProcessModule Module);

    private sealed record Options(
        string? GamePath,
        bool CheckOnly,
        bool SelfTest,
        bool NoWait)
    {
        public static Options Parse(string[] args)
        {
            string? gamePath = null;
            var checkOnly = false;
            var selfTest = false;
            var noWait = false;

            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "--game":
                        if (++i >= args.Length)
                        {
                            throw new ArgumentException("--game requires a path.");
                        }

                        gamePath = args[i];
                        break;
                    case "--check":
                        checkOnly = true;
                        break;
                    case "--self-test":
                        selfTest = true;
                        break;
                    case "--no-wait":
                        noWait = true;
                        break;
                    default:
                        throw new ArgumentException($"Unknown argument: {args[i]}");
                }
            }

            if (checkOnly && selfTest)
            {
                throw new ArgumentException("--check and --self-test cannot be used together.");
            }

            return new Options(gamePath, checkOnly, selfTest, noWait);
        }
    }

    private enum PatchState
    {
        Applied,
        AlreadyPatched
    }
}
