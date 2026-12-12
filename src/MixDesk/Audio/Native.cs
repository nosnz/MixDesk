using System;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace MixDesk.Audio;

internal static class Mmcss
{
    [DllImport("avrt.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr AvSetMmThreadCharacteristicsW(string taskName, ref int taskIndex);

    [DllImport("avrt.dll")]
    private static extern bool AvRevertMmThreadCharacteristics(IntPtr handle);

    public static IntPtr Enter()
    {
        int idx = 0;
        try { return AvSetMmThreadCharacteristicsW("Pro Audio", ref idx); } catch { return IntPtr.Zero; }
    }

    public static void Leave(IntPtr h)
    {
        if (h != IntPtr.Zero) try { AvRevertMmThreadCharacteristics(h); } catch { }
    }
}

/// <summary>Windows 10 2004+ per-process loopback capture (ActivateAudioInterfaceAsync).</summary>
internal static class ProcessLoopback
{
    private const string VirtualDevice = "VAD\\Process_Loopback";
    private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
    }

    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParams
    {
        public int ActivationType;      // 1 = PROCESS_LOOPBACK
        public uint TargetProcessId;
        public int ProcessLoopbackMode; // 0 include tree, 1 exclude tree
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariantBlob
    {
        public ushort vt;
        public ushort r1, r2, r3;
        public uint cbSize;
        public IntPtr pBlobData;
    }

    [ComVisible(true)]
    private sealed class Handler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new(false);
        public object? Result;
        public int Hr;

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try { op.GetActivateResult(out Hr, out var o); Result = o; }
            catch (Exception ex) { Hr = ex.HResult; }
            Done.Set();
        }
    }

    public static AudioClient Activate(int pid, bool excludeTree)
    {
        var p = new ActivationParams { ActivationType = 1, TargetProcessId = (uint)pid, ProcessLoopbackMode = excludeTree ? 1 : 0 };
        IntPtr pParams = Marshal.AllocHGlobal(Marshal.SizeOf<ActivationParams>());
        IntPtr pVar = Marshal.AllocHGlobal(Marshal.SizeOf<PropVariantBlob>());
        try
        {
            Marshal.StructureToPtr(p, pParams, false);
            var v = new PropVariantBlob { vt = 65 /*VT_BLOB*/, cbSize = (uint)Marshal.SizeOf<ActivationParams>(), pBlobData = pParams };
            Marshal.StructureToPtr(v, pVar, false);
            var h = new Handler();
            ActivateAudioInterfaceAsync(VirtualDevice, IID_IAudioClient, pVar, h, out var op);
            if (!h.Done.Wait(5000)) throw new TimeoutException("Process-Loopback: Aktivierung hängt");
            GC.KeepAlive(op);
            if (h.Hr != 0 || h.Result == null) Marshal.ThrowExceptionForHR(h.Hr != 0 ? h.Hr : unchecked((int)0x80004005));
            return new AudioClient((IAudioClient)h.Result!);
        }
        finally
        {
            Marshal.FreeHGlobal(pVar);
            Marshal.FreeHGlobal(pParams);
        }
    }

    public static bool Supported => Environment.OSVersion.Version.Build >= 19041;
}
