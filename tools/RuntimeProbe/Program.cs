using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace FloatDesk.RuntimeProbe;

/// <summary>
/// Minimal probe that uses the same bundled .NET runtime as the product.
/// Purpose: separate "runtime / OS problem" from "product code problem" on a
/// machine that reports 0x80131506 (COR_E_EXECUTIONENGINE).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Console.WriteLine($"runtime-dir: {RuntimeEnvironment.GetRuntimeDirectory()}");
            Console.WriteLine($"framework:   {RuntimeEnvironment.GetSystemVersion()}");
            Console.WriteLine($"os:          {Environment.OSVersion.Version} ({(Environment.Is64BitOperatingSystem ? "x64" : "x86")})");
            Console.WriteLine($"process:     {(Environment.Is64BitProcess ? "x64" : "x86")}");
        }
        catch (Exception error)
        {
            Console.WriteLine("basic: FAIL " + error.GetType().Name + " " + error.Message);
            return 10;
        }

        var wantsWpf = false;
        foreach (var argument in args)
        {
            if (string.Equals(argument, "--wpf", StringComparison.OrdinalIgnoreCase))
            {
                wantsWpf = true;
            }
        }

        if (!wantsWpf)
        {
            Console.WriteLine("console: OK");
            return 0;
        }

        return RunWpf();
    }

    private static int RunWpf()
    {
        try
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var window = new Window
            {
                Title = "YueYuOrb runtime probe",
                Width = 360,
                Height = 140,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = "WPF probe running"
            };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                application.Shutdown();
            };
            timer.Start();

            application.Run(window);
            Console.WriteLine("wpf: OK");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("wpf: FAIL " + error.GetType().Name + " " + error.Message);
            return 11;
        }
    }
}
