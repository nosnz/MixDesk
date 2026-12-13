using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using Avalonia;
using MixDesk.Audio;

namespace MixDesk;

public static class Program
{
    /// <summary>Name of the local socket (Linux) / pipe (Windows) a second start uses to reach the running MixDesk.</summary>
    internal static readonly string InstancePipe = "MixDesk.Instance." + Environment.UserName;

    [STAThread]
    public static int Main(string[] args)
    {
        AudioBackend.Current = OperatingSystem.IsWindows() ? new WindowsBackend()
                             : LinuxBackend.Supported ? new LinuxBackend()
                             : new NullBackend();

        int st = Array.IndexOf(args, "--selftest");
        if (st >= 0) return BackendSelfTest.Run(st + 1 < args.Length ? args[st + 1] : "selftest.txt");

        bool tool = args.Contains("--shot");
        if (!tool && TellRunningInstance(args)) return 0;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "mixdesk" })
        .LogToTrace();

    /// <summary>One MixDesk per user: a second start only brings the running one to the front.</summary>
    static bool TellRunningInstance(string[] args)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", InstancePipe, PipeDirection.Out);
            c.Connect(150);
            string msg = args.Contains("--compact") ? "compact" : args.Contains("--large") ? "large" : "show";
            var b = Encoding.UTF8.GetBytes(msg);
            c.Write(b, 0, b.Length);
            c.Flush();
            return true;
        }
        catch { return false; }
    }

    /// <summary>Listens for later starts (see <see cref="TellRunningInstance"/>).</summary>
    internal static void ListenForOtherStarts(Action<string> onMessage)
    {
        var t = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var s = new NamedPipeServerStream(InstancePipe, PipeDirection.In, 1);
                    s.WaitForConnection();
                    using var r = new StreamReader(s, Encoding.UTF8);
                    onMessage(r.ReadToEnd().Trim());
                }
                catch { Thread.Sleep(1000); }
            }
        }) { IsBackground = true, Name = "MixDesk instance" };
        t.Start();
    }
}
