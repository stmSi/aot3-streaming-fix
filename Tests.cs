using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

internal static class Tests
{
    // No process is launched or accessed. Only the original Steam image is read.
    sealed class Fake : Profile.IGame
    {
        internal readonly Dictionary<int,byte[]> State = new Dictionary<int,byte[]>();
        internal readonly List<Profile.Site> Changes = new List<Profile.Site>();
        internal bool active, conflict;
        internal int failAt;
        public bool Early() { return !active; }
        public void CheckMapping(Profile.Site site) {}
        public byte[] Read(Profile.Site site)
        {
            if (conflict) return new byte[0];
            return State.ContainsKey(site.Offset) ? State[site.Offset] : site.Before;
        }
        public void Change(Profile.Site site, bool restore)
        {
            if (restore) { State.Remove(site.Offset); return; }
            Changes.Add(site);
            if (Changes.Count == failAt)
            {
                var partial = (byte[])site.Before.Clone();
                partial[Array.FindIndex(Enumerable.Range(0, partial.Length).ToArray(),
                    i => partial[i] != site.After[i])] ^= 1;
                State[site.Offset] = partial;
                throw new InvalidOperationException("simulated partial change");
            }
            State[site.Offset] = site.After;
        }
    }

    static void Refuses(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Expected refusal");
    }

    static void Run(Profile profile)
    {
        foreach (var bad in new [] {new Fake {active=true}, new Fake {conflict=true}})
        {
            Refuses(() => profile.Apply(bad));
            Launcher.Require(bad.Changes.Count == 0, "Guard failed.");
        }
        for (int n = 1; n <= 7; n++)
        {
            var game = new Fake {failAt=n};
            Refuses(() => profile.Apply(game));
            Launcher.Require(game.Changes.Count == n && game.State.Count == 0, "Rollback failed.");
        }

        var good = new Fake();
        profile.Apply(good);
        Launcher.Require(good.Changes.Count == 7, "Site count mismatch.");
        using (var data = new MemoryStream())
        using (var writer = new BinaryWriter(data))
        using (var sha = SHA256.Create())
        {
            foreach (var s in good.Changes)
            {
                writer.Write(s.Offset);
                writer.Write(s.Before);
                writer.Write(s.After);
            }
            // SHA-256 of the original working V2 launcher's offset + before + after triples.
            string actual = BitConverter.ToString(sha.ComputeHash(data.ToArray())).Replace("-","").ToLowerInvariant();
            Launcher.Require(actual == "cdaff0bf548e7a1f5507735bf08bd8ef645d9b605f87cc4a6f0c79e92435a334",
                            "V2 parity failure.");
        }
        Refuses(() => profile.Apply(good));
        Console.WriteLine("PASS   V2 byte parity, startup checks, all seven partial failures and duplicate application.");
    }

    static void Paths()
    {
        string root = Path.Combine(Path.GetTempPath(),"AOT3-test-" + Guid.NewGuid().ToString("N"));
        string apps = Path.Combine(root,"steamapps");
        string library = Path.Combine(root,"A player's library \u2606");
        string extra = Path.Combine(library,"steamapps");
        string folder = Path.Combine(extra,"common","AOT3");
        string image = Path.Combine(folder,"AOT3.exe");
        Directory.CreateDirectory(apps);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(apps,"libraryfolders.vdf"),
                "\t\"path\"\t\"" + library.Replace(@"\", @"\\") + "\"");
            Refuses(() => Launcher.FindGame(root));
            File.WriteAllText(image,"test");
            File.WriteAllText(Path.Combine(extra,"appmanifest_2916700.acf"),"test");
            Launcher.Require(Launcher.FindGame(root) == image,"Secondary library not found.");
            Launcher.CheckMods(folder);
            string mod = Path.Combine(folder,"dinput8.dll");
            File.WriteAllText(mod, "do not touch");
            Refuses(() => Launcher.CheckMods(folder));
            Launcher.Require(File.ReadAllText(mod) == "do not touch", "Mod changed.");
            File.Move(mod,mod+".held-by-aot3-streaming");
            Refuses(() => Launcher.CheckMods(folder));
        }
        finally { Directory.Delete(root,true); }
    }

    static int Main()
    {
        try
        {
            Paths();
            Launcher.Require(Launcher.SixGB(6141L<<20) && !Launcher.SixGB(4L<<30) &&
                !Launcher.SixGB(8L<<30), "GPU size check failed.");
            Refuses(() => new Profile(new MemoryStream(new byte[128])));
            Console.WriteLine("PASS   Library discovery, mod conflicts, GPU filter, unknown build.");
            string game = Launcher.FindGame(Launcher.SteamRoot());
            using (var f = File.OpenRead(game)) Run(new Profile(f));
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
