using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MixDesk;

/// <summary>
/// Gives a window its own taskbar identity (AppUserModelID + relaunch command), so "MixDesk" and
/// "MixDesk Compact" show up and pin as two separate programs although they are one process.
/// The IDs match the shortcuts the installer creates.
/// </summary>
static class TaskbarIdentity
{
    public const string ConsoleId = "MixDesk.Console";
    public const string CompactId = "MixDesk.Compact";

    public static void Apply(IntPtr hwnd, bool compact)
    {
        try
        {
            string exe = Environment.ProcessPath ?? "MixDesk.exe";
            string dir = Path.GetDirectoryName(exe) ?? "";
            string icon = compact ? Path.Combine(dir, "mixdesk-compact.ico") : exe;
            if (!File.Exists(icon)) icon = exe;
            var iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
            if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0 || store == null) return;
            try
            {
                Set(store, 2, $"\"{exe}\" {(compact ? "--compact" : "--large")}");   // RelaunchCommand
                Set(store, 3, icon + ",0");                                           // RelaunchIconResource
                Set(store, 4, compact ? "MixDesk Compact" : "MixDesk");               // RelaunchDisplayNameResource
                Set(store, 5, compact ? CompactId : ConsoleId);                       // AppUserModel.ID
                store.Commit();
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { /* cosmetic only */ }
    }

    static void Set(IPropertyStore store, uint pid, string value)
    {
        var key = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = pid };
        var pv = new PropVariant { vt = 31 /* VT_LPWSTR */, p = Marshal.StringToCoTaskMemUni(value) };
        try { store.SetValue(ref key, ref pv); }
        finally { Marshal.FreeCoTaskMem(pv.p); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey { public Guid fmtid; public uint pid; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr p;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
}
