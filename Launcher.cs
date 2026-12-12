using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("AOT3 Streaming Fix")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly: System.Reflection.AssemblyDescription("Unofficial AOT3 Steam launcher for build 26917873")]

internal static class Launcher
{
    internal static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static string SteamRoot()
    {
        foreach (string key in new [] { @"HKEY_CURRENT_USER\Software\Valve\Steam",
                 @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam" })
        {
            string path = Registry.GetValue(key, key.Contains("CURRENT_USER") ?
                "SteamPath" : "InstallPath", null) as string;
            if (path != null && Path.IsPathRooted(path) && File.Exists(Path.Combine(path,"steam.exe")))
                return Path.GetFullPath(path);
        }
        throw new InvalidOperationException("Open the Steam desktop client and sign in first.");
    }

    internal static IEnumerable<string> Libraries(string root)
    {
        yield return root;
        string vdf = Path.Combine(root,"steamapps","libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        foreach (string line in File.ReadLines(vdf))
        {
            Match m = Regex.Match(line, "^\\s*\"path\"\\s+\"([^\"]+)\"");
            if (!m.Success) continue;
            string path = m.Groups[1].Value.Replace(@"\\", @"\");
            if (Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) yield return Path.GetFullPath(path);
        }
    }

    internal static string FindGame(string root)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string library in Libraries(root))
        {
            string apps = Path.Combine(library, "steamapps");
            string game = Path.Combine(apps,"common","AOT3","AOT3.exe");
            if (File.Exists(Path.Combine(apps,"appmanifest_2916700.acf")) && File.Exists(game))
                candidates.Add(game);
        }
        Require(candidates.Count == 1, "Expected one installed copy of Steam AOT3 (2916700). Check Steam Storage.");
        return new List<string>(candidates)[0];
    }

    internal static void CheckMods(string folder)
    {
        foreach (string name in new [] { "dinput8.dll", "dinput8.dll.held-by-aot3-streaming" })
            Require(!File.Exists(Path.Combine(folder, name)),
                "Found " + name + ". Finish any previous session and use a clean installation. No files moved.");
    }

    internal static bool SixGB(long bytes)
    {
        return bytes >= 5900L*1024*1024 && bytes <= 6200L*1024*1024;
    }

    internal static void CheckGPU()
    {
        using (var video = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video"))
        {
            if (video != null)
                foreach (string id in video.GetSubKeyNames())
                    using (var adapter = video.OpenSubKey(id + @"\0000"))
                    {
                        if (adapter == null) continue;
                        object size = adapter.GetValue("HardwareInformation.qwMemorySize");
                        if (size is long && SixGB((long)size)) return;
                    }
        }
        throw new InvalidOperationException("Could not confirm a 6 GB graphics adapter. Only the 6 GB profile is supported.");
    }

    static void RequireClosed()
    {
        Process[] running = Process.GetProcessesByName("AOT3");
        foreach (var p in running) p.Dispose();
        Require(running.Length == 0, "AOT3 is already open. Save and quit normally before using this launcher.");
    }

    static Process StartGame(string steam, string game)
    {
        RequireClosed();
        var info = new ProcessStartInfo(Path.Combine(steam,"steam.exe"), "-applaunch 2916700");
        info.UseShellExecute = false;
        info.WorkingDirectory = steam;
        using (var client = Process.Start(info)) { }
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 90)
        {
            var matches = Process.GetProcessesByName("AOT3");
            Require(matches.Length <= 1, "Multiple AOT3 processes detected.");
            if (matches.Length == 1)
            {
                var p = matches[0];
                // The Windows loader can take a moment to populate MainModule.
                ProcessModule image = null;
                try { image = p.MainModule; }
                catch (System.ComponentModel.Win32Exception) { }
                if (image != null)
                {
                    Require(String.Equals(image.FileName, game, StringComparison.OrdinalIgnoreCase),
                            "Unexpected game path. Check the Steam library.");
                    return p;
                }
                p.Dispose();
            }
            Thread.Sleep(20);
        }
        throw new InvalidOperationException("Steam did not start AOT3 in time. Check Steam for updates or prompts.");
    }

    static int Main(string[] args)
    {
        bool check = args.Length == 1 && args[0] == "--check";
        bool launched = false;
        try
        {
            Console.WriteLine("AOT3  /  STREAMING FIX V2     Steam 26917873  |  6 GB");
            Console.WriteLine("Unofficial, one session only. No changes to game files.\n");
            Require(args.Length == 0 || check, "Only --check is supported.");
            bool owner;
            using (var gate = new Mutex(true, @"Local\AOT3StreamingFixV2_2916700", out owner))
            {
                Require(owner, "Another copy of the launcher is already working.");
                string steam = SteamRoot();
                string game = FindGame(steam);
                Console.WriteLine("[1/3] Found Steam and AOT3.");
                CheckGPU();
                using (var file = File.Open(game, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var profile = new Profile(file);
                    Console.WriteLine("[2/3] Verified game build and detected a 6 GB adapter.");
                    RequireClosed();
                    CheckMods(Path.GetDirectoryName(game));
                    if (check) { Console.WriteLine("Ready. Check only. Game was not started."); return 0; }
                    Console.WriteLine("[3/3] Launching through Steam. Keep this window open until verified.");
                    launched = true;
                    using (var p = StartGame(steam, game))
                    using (var session = new Session(p, game))
                    {
                        profile.Apply(session);
                        session.VerifyRenderer();
                        profile.Verify(session);
                    }
                }
                Console.WriteLine("\nACTIVE   2,510 MiB cache limit | batch 32 | paced retries");
                Console.WriteLine("The launcher will close. Play normally.");
                Thread.Sleep(4000);
                GC.KeepAlive(gate);
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("\nSTOPPED   " + e.Message);
            if (launched) Console.WriteLine("Unverified session. If AOT3 opened, quit normally before playing or retrying.");
            if (args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press Enter to close.");
                Console.ReadLine();
            }
            return 1;
        }
    }
}
