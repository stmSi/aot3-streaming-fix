using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;

// The only supported image is the unmodified Steam executable for build 26917873.
// Read the original spans from the verified local copy for comparison and recovery.
internal sealed class Profile
{
    internal const int Table = 0x363AF10;
    internal const int Renderer = 0x3F69C60;
    internal const string Build = "7025ed923ee5561d4102f3bcb33739039347076d05e8f7625da41d4d374fee13";

    internal sealed class Site
    {
        internal readonly int Offset;
        internal readonly byte[] Before, After;
        internal Site(int offset, byte[] before, byte[] after)
        {
            Offset = offset;
            Before = before;
            After = after;
        }
    }

    internal interface IGame
    {
        bool Early();
        void CheckMapping(Site site);
        byte[] Read(Site site);
        void Change(Site site, bool restore);
    }

    readonly List<Site> sites = new List<Site>();

    static byte[] SpanAt(Stream file, int offset, int count)
    {
        file.Position = offset;
        using (var reader = new BinaryReader(file, System.Text.Encoding.UTF8, true))
        {
            byte[] data = reader.ReadBytes(count);
            Launcher.Require(data.Length == count, "Incomplete game image.");
            return data;
        }
    }

    void QueueSite(Stream file, int offset, string hex)
    {
        byte[] replacement = new byte[hex.Length/2];
        for (int i = 0; i < replacement.Length; i++)
            replacement[i] = Convert.ToByte(hex.Substring(2*i, 2), 16);
        sites.Add(new Site(offset, SpanAt(file, offset - 0xC00, replacement.Length), replacement));
    }

    internal Profile(Stream file)
    {
        file.Position = 0;
        using (var hash = SHA256.Create())
            Launcher.Require(BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant() == Build,
                "Unsupported AOT3.exe. Requires Steam build 26917873. Check the release page for updates.");
        byte[] table = SpanAt(file, 0x3639F10, 96);
        Launcher.Require(table[20] == 112 && table[44] == 160, "Unexpected streaming presets.");
        var tuned = (byte[])table.Clone();
        tuned[20] = 160;
        sites.Add(new Site(Table, table, tuned));

        // Atomic completion count. Publish fence and cursor before incrementing.
        QueueSite(file, 0xBA90C0, "f0ff8d68040000");
        const string publish = "488b837804000048890cd048ff8388040000f0ff8368040000";
        QueueSite(file, 0xB67933, publish);
        QueueSite(file, 0xBA8CCB, publish);
        QueueSite(file, 0xBA8E18, "488b83780400004c8904d048ff8388040000f0ff8368040000");
        // Retain the original capacity check and submit at 32-request boundaries.
        QueueSite(file, 0xBA8DA2, "ffc54c8b43104983f8014883d9ff483b8b70040000732540f6c51f741f413bef731a");
        // Brief PAUSE loop after releasing both locks if pending work did not move.
        QueueSite(file, 0xB6CC7F,
            "807b0800488da9a80000004c8db108060000488db9c00600004c8db908090000755ceb06f390fec8" +
            "75fa488bcbff1566269f02488d4b48ff156c269f028b77104d8bcf4c8bc5498bd6488bcfe810bf03" +
            "00488d4b48ff1546269f02807b0800488bcb7514ff1507289f028b47103b470c740c29f075b4ebac");
    }

    internal void Verify(IGame game)
    {
        foreach (var s in sites)
        {
            game.CheckMapping(s);
            Launcher.Require(game.Read(s).SequenceEqual(s.After), "Could not verify Version 2.");
        }
    }

    internal void Apply(IGame game)
    {
        Launcher.Require(game.Early(), "Renderer already active. Startup missed.");
        foreach (var s in sites)
        {
            game.CheckMapping(s);
            Launcher.Require(game.Read(s).SequenceEqual(s.Before), "Game image differs from the supported build.");
        }
        int attempted = 0;
        try
        {
            foreach (var s in sites)
            {
                Launcher.Require(game.Early(), "Startup window closed.");
                attempted++;
                game.Change(s, false);
                Launcher.Require(game.Read(s).SequenceEqual(s.After), "Could not confirm a Version 2 change.");
            }
            Verify(game);
        }
        catch
        {
            // Only attempt recovery while the renderer is still absent.
            while (attempted > 0 && game.Early())
            {
                var s = sites[--attempted];
                if (!game.Read(s).SequenceEqual(s.Before))
                {
                    game.Change(s, true);
                    Launcher.Require(game.Read(s).SequenceEqual(s.Before), "Recovery incomplete. Quit AOT3 normally.");
                }
            }
            throw;
        }
    }
}
