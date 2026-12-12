using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Only constructed after a Steam launch and the fixed build check in Launcher.
internal sealed class Session : IDisposable, Profile.IGame
{
    [StructLayout(LayoutKind.Sequential)]
    struct Region
    {
        public long Start, Image;
        public uint Initial;
        public ushort Partition;
        public long Length;
        public uint State, Protection, Kind;
    }

    const string K = "kernel32.dll";
    [DllImport(K)] static extern SafeProcessHandle OpenProcess(uint rights, bool inherit, int id);
    [DllImport(K, CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(SafeProcessHandle h, int flags, StringBuilder path, ref int length);
    [DllImport(K)] static extern bool ReadProcessMemory(SafeProcessHandle h, long a, byte[] data, long n, out long done);
    [DllImport(K)] static extern bool WriteProcessMemory(SafeProcessHandle h, long a, byte[] data, long n, out long done);
    [DllImport(K)] static extern long VirtualQueryEx(SafeProcessHandle h, long a, out Region info, long size);
    [DllImport(K)] static extern bool VirtualProtectEx(SafeProcessHandle h, long a, long n, uint protection, out uint old);
    [DllImport(K)] static extern bool FlushInstructionCache(SafeProcessHandle h, long a, long n);

    readonly Process game;
    readonly SafeProcessHandle handle;
    readonly long image;

    internal Session(Process p, string path)
    {
        game = p;
        image = p.MainModule.BaseAddress.ToInt64();
        handle = OpenProcess(0x101438, false, p.Id);
        try
        {
            Launcher.Require(!handle.IsInvalid && !p.HasExited, "Cannot access the new AOT3 session. Run Steam and the launcher as a normal user.");
            var actual = new StringBuilder(32768);
            int n = actual.Capacity;
            Launcher.Require(QueryFullProcessImageName(handle, 0, actual, ref n) &&
                String.Equals(actual.ToString(), path, StringComparison.OrdinalIgnoreCase),
                "Steam game path changed.");
        }
        catch { handle.Dispose(); throw; }
    }

    public void Dispose() { handle.Dispose(); }

    byte[] Bytes(long at, int size)
    {
        var data = new byte[size];
        long done;
        Launcher.Require(ReadProcessMemory(handle, at, data, size, out done) && done == size,
                         "AOT3 memory unavailable.");
        return data;
    }

    long Pointer(long at) { return BitConverter.ToInt64(Bytes(at,8),0); }
    int Number(long at) { return BitConverter.ToInt32(Bytes(at,4),0); }
    public bool Early() { return Pointer(image + Profile.Renderer) == 0; }
    public byte[] Read(Profile.Site site) { return Bytes(image + site.Offset, site.Before.Length); }

    public void CheckMapping(Profile.Site site)
    {
        Region r;
        long a = image + site.Offset;
        Launcher.Require(VirtualQueryEx(handle, a, out r, Marshal.SizeOf(typeof(Region))) != 0 &&
            r.Image == image && r.Kind == 0x1000000 && r.State == 0x1000 &&
            r.Protection == (site.Offset == Profile.Table ? 2u : 0x20u) &&
            r.Start <= a && a + site.Before.Length <= r.Start + r.Length,
            "Unexpected AOT3 image mapping.");
    }

    public void Change(Profile.Site site, bool restore)
    {
        var bytes = restore ? site.Before : site.After;
        long addr = image + site.Offset, done;
        CheckMapping(site);
        Launcher.Require(Early(), "Renderer started during setup.");
        if (site.Offset == Profile.Table)
        {
            uint old, ignored;
            Launcher.Require(VirtualProtectEx(handle, addr+20, 1, 8, out old), "Cannot adjust the cache preset.");
            try
            {
                Launcher.Require(old == 2 && Early() &&
                    WriteProcessMemory(handle, addr+20, new byte[] {bytes[20]}, 1, out done) && done == 1,
                    "Cache preset update failed.");
            }
            finally
            {
                Launcher.Require(VirtualProtectEx(handle, addr+20, 1, old, out ignored),
                    "Cannot restore preset protection. Quit AOT3 normally.");
            }
        }
        else
        {
            Launcher.Require(WriteProcessMemory(handle, addr, bytes, bytes.Length, out done) && done == bytes.Length &&
                FlushInstructionCache(handle, addr, bytes.Length), "AOT3 streaming update failed.");
        }
    }

    internal void VerifyRenderer()
    {
        var timer = Stopwatch.StartNew();
        while (!game.HasExited && timer.Elapsed.TotalSeconds < 120)
        {
            long gpu = Pointer(image + Profile.Renderer);
            if (gpu != 0 && Pointer(image + 0x3F675E0) == image + Profile.Table)
            {
                long pool = gpu + 0x61D0 + 0x608;
                int pages = Number(pool + 0x6C);
                if (pages > 0 && pages <= 40160 && Number(pool + 0x40) == 160 &&
                    Number(gpu + 0x410C) == 160 && Number(pool + 0x2C) == 251 &&
                    Number(pool + 0x30) == 16 && Bytes(pool + 0x70,1)[0] == 0) return;
            }
            Thread.Sleep(250);
        }
        throw new InvalidOperationException("Could not verify the 6 GB renderer.");
    }
}
