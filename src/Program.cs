using System;
using System.Threading;
using Microsoft.CommandPalette.Extensions;
using Shmuelie.WinRTServer;
using Shmuelie.WinRTServer.CsWinRT;

namespace ManiCommandPalette;

public static class Program
{
    [MTAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log($"Unhandled: {e.ExceptionObject}");

        if (args.Length > 0 && args[0] == "-RegisterProcessAsComServer")
        {
            Log("Starting as COM server");
            global::Shmuelie.WinRTServer.ComServer server = new();
            ManualResetEvent extensionDisposedEvent = new(false);

            // One extension instance, handed out every time the host asks for IExtension.
            ManiExtension extensionInstance = new(extensionDisposedEvent);
            server.RegisterClass<ManiExtension, IExtension>(() => extensionInstance);
            server.Start();
            Log("COM server started");

            // Block until the host disposes the extension.
            extensionDisposedEvent.WaitOne();
            server.Stop();
            server.UnsafeDispose();
        }
        else
        {
            Console.WriteLine("Not being launched as an extension... exiting.");
        }
    }

    // Diagnostic log: %LOCALAPPDATA%\ManiCommandPalette\extension.log (package-virtualized path is fine, best effort).
    private static void Log(string message)
    {
        try
        {
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ManiCommandPalette");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(dir, "extension.log"),
                $"{DateTime.Now:s} {message}{Environment.NewLine}");
        }
        catch
        {
            // ignore
        }
    }
}
