using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using FloatDesk.App.Brightness;
using FloatDesk.App.Views;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyNightColorAsync()
    {
        var window = new Window { Width = 180, Height = 140, Left = 30, Top = 30, ShowActivated = false,
            Background = System.Windows.Media.Brushes.White, ShowInTaskbar = false, Topmost = true };
        using var night = new NightModeController(Dispatcher.CurrentDispatcher);
        try
        {
            window.Show(); await PumpAsync(120);
            var point = window.PointToScreen(new System.Windows.Point(60, 75));
            var before = ReadSupportPixel(point);
            var foreground = GetNightForegroundWindow();
            night.SetDimmingPercent(60); night.SetEnabled(true); await PumpAsync(120);
            if (!night.UsesFullscreenColor) throw new InvalidOperationException("Native color backend unavailable.");
            var after = ReadSupportPixel(point);
            if (foreground != GetNightForegroundWindow()) throw new InvalidOperationException("Dimming stole foreground focus.");
            if (System.Windows.Application.Current.Windows.OfType<NightDimWindow>().Any(mask => mask.IsVisible))
                throw new InvalidOperationException("Color mode unexpectedly created a window mask.");
            using (night.Suspend())
            { if (night.UsesFullscreenColor) throw new InvalidOperationException("Capture suspension did not restore color."); }
            if (!night.UsesFullscreenColor) throw new InvalidOperationException("Color mode did not resume.");
            for (var i = 0; i < 6; i++)
            {
                window.Hide(); window.Show(); await PumpAsync(20);
                if (!night.UsesFullscreenColor) throw new InvalidOperationException("Popup changed color backend ownership.");
            }
            night.SetEnabled(false);
            var fallback = new NightDimWindow();
            new WindowInteropHelper(fallback).EnsureHandle(); fallback.Show(); await PumpAsync(50);
            var hr = (int)typeof(NightDimWindow).GetProperty("PeekExclusionHResult", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(fallback)!;
            fallback.Close();
            if (hr != 0) throw new InvalidOperationException("DWM refused fallback Peek exclusion.");
            Console.WriteLine(FormattableString.Invariant($"night.nativeColorApplyReadRestore=PASS;captureSuspendResume=PASS;popupCycles=6;focusPreserved=PASS;noWindowMask=PASS;fallbackPeekExclusion=PASS;gdiPixel={before}->{after};hardwareCursorVisual=UNVERIFIED"));
        }
        finally { night.SetEnabled(false); window.Close(); }
    }
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern nint GetNightForegroundWindow();
}
