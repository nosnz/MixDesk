using System;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace MixDesk.Audio;

/// <summary>Sets the Windows default playback/recording device (IPolicyConfig, as the Sound control panel does).</summary>
public static class DefaultDevice
{
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
        [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
        [PreserveSig] int ResetDeviceFormat(IntPtr a);
        [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
        [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
        [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
        [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
        [PreserveSig] int SetEndpointVisibility(IntPtr a, int b);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient { }

    /// <summary>Makes the first active device whose name contains <paramref name="nameContains"/> the default for the given roles.</summary>
    public static string Set(DataFlow flow, string nameContains, params Role[] roles)
    {
        var dev = Devices.List(flow).FirstOrDefault(d => d.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase))
                  ?? throw new InvalidOperationException("Gerät nicht gefunden: " + nameContains);
        var pc = (IPolicyConfig)new PolicyConfigClient();
        try
        {
            foreach (var r in roles.Length > 0 ? roles : new[] { Role.Console, Role.Multimedia, Role.Communications })
                Marshal.ThrowExceptionForHR(pc.SetDefaultEndpoint(dev.Id, r));
        }
        finally { Marshal.ReleaseComObject(pc); }
        return dev.Name;
    }
}
