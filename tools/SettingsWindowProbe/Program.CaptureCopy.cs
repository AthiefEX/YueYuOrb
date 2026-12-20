using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using FloatDesk.App.Capture;
using FloatDesk.App.Views;
using FloatDesk.Core.Geometry;
using FloatDesk.Core.Models;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyCaptureCopyAsync()
    {
        // Preserve the user's clipboard in memory only. Restore only if nobody has copied since.
        var previous = System.Windows.Clipboard.GetDataObject();
        uint ownedSequence = 0;
        var bytes = new byte[320 * 180 * 4];
        for (var i = 0; i < bytes.Length; i += 4)
        { bytes[i] = (byte)(i / 4 % 320 % 251); bytes[i + 1] = (byte)(i / 4 / 320 % 251); bytes[i + 2] = 127; bytes[i + 3] = 255; }
        using var frame = new CaptureFrame(new PixelRect(-200, 50, 320, 180), 320 * 4, bytes);
        var editor = new CaptureEditorWindow(frame, AppSettings.CreateDefault().Capture with { AutoSave = false });
        try
        {
            editor.Show(); await PumpAsync(100);
            var export = typeof(CaptureEditorWindow).GetMethod("ExportAndCompleteAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            await (Task)export.Invoke(editor, [false])!;
            ownedSequence = GetCaptureClipboardSequence();
            if (!await editor.Completed.WaitAsync(TimeSpan.FromSeconds(15))) throw new InvalidOperationException("Editor copy failed.");
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add("--capture-read-child");
            using var child = Process.Start(start)!;
            var output = await child.StandardOutput.ReadToEndAsync();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            if (child.ExitCode != 0) throw new InvalidOperationException("Cross-process clipboard image read failed.");
            Console.WriteLine(output);
        }
        finally
        {
            editor.Close();
            for (var attempt = 0; ownedSequence != 0 && ownedSequence == GetCaptureClipboardSequence() && attempt < 10; attempt++)
            {
                try
                {
                    if (previous is not null) System.Windows.Clipboard.SetDataObject(previous, true);
                    else System.Windows.Clipboard.Clear();
                    Console.WriteLine("capture.clipboardRestore=PASS");
                    break;
                }
                catch (COMException) when (attempt < 9) { await Task.Delay(100); }
            }
        }
    }

    private static void VerifyCaptureClipboardChild()
    {
        var bitmap = System.Windows.Clipboard.GetImage() ?? throw new InvalidOperationException("WpfImageMissing");
        if (bitmap.PixelWidth != 320 || bitmap.PixelHeight != 180) throw new InvalidOperationException("WpfImageSizeMismatch");
        var pixels = new byte[320 * 180 * 4];
        var normalized = new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        normalized.CopyPixels(pixels, 320 * 4, 0);
        for (var i = 0; i < pixels.Length; i += 4)
            if (pixels[i] != i / 4 % 320 % 251 || pixels[i + 1] != i / 4 / 320 % 251 || pixels[i + 2] != 127)
                throw new InvalidOperationException("WpfImageCropped");
        using var forms = System.Windows.Forms.Clipboard.GetImage() ?? throw new InvalidOperationException("DibImageMissing");
        using var received = new System.Drawing.Bitmap(forms);
        if (received.Width != 320 || received.Height != 180 || received.GetPixel(319,179).B != 68 || received.GetPixel(319,179).G != 179)
            throw new InvalidOperationException("DibImageCropped");
        Console.WriteLine("capture.realEditorCopyCrossProcess=PASS;wpfAllPixels=PASS;winformsDibFarCorner=PASS;size=320x180");
    }
    [DllImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber")] private static extern uint GetCaptureClipboardSequence();
}
