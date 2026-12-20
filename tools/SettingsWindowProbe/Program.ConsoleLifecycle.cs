using System.Reflection;
using System.Windows.Threading;

namespace SettingsWindowProbe;

internal static partial class Program
{
    private static async Task VerifyConsoleLifecycleGuardAsync()
    {
        var type = typeof(FloatDesk.App.Views.OrbWindow).Assembly.GetType("FloatDesk.App.Views.NativeConsoleStartupGuard", true)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        using var first = new System.Windows.Forms.Form { Width = 320, Height = 220, Text = "YueYu disposable console fixture" };
        first.Show();
        using var guard = (IDisposable)Activator.CreateInstance(type, flags, null, [Environment.ProcessId], null)!;
        type.GetMethod("Reveal", flags)!.Invoke(guard, [first.Handle]);
        using var replacement = new System.Windows.Forms.Form { Width = 320, Height = 220, Text = "YueYu disposable reconnect fixture" };
        replacement.Show();
        await Task.Delay(120);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var concealed = (bool)type.GetMethod("IsConcealed", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [replacement.Handle])!;
        if (!concealed) throw new InvalidOperationException("A recreated console frame was shown after the initial reveal.");
        type.GetMethod("Suspend", flags)!.Invoke(guard, null);
        first.Hide(); first.Show();
        await Task.Delay(120);
        if (!(bool)type.GetMethod("IsConcealed", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [first.Handle])!)
            throw new InvalidOperationException("A suspended console frame became visible again.");
        Console.WriteLine("console.recreatedFrameRemainsConcealed=PASS");
    }
}
