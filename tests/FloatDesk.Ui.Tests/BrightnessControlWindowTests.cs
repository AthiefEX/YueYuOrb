using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;
using FloatDesk.App.Brightness;
using FloatDesk.App.Views;
using FloatDesk.Core.Contracts;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class BrightnessControlWindowTests
{
    [Fact]
    public void OpeningRestoresPlacementBeforeRevealingWhileBrightnessReadIsPending()
    {
        RunSta(() =>
        {
            using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
            var snapshot = new TaskCompletionSource<BrightnessSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var service = new FakeBrightness { Snapshot = snapshot.Task };
            var screen = System.Windows.Forms.Screen.PrimaryScreen!;
            using var window = new BrightnessControlWindow(service, night, new())
            {
                RememberedPlacement = new("brightness-panel", screen.DeviceName, 1, 1, 360, 360)
            };
            double? opacityWhenShown = null;
            window.IsVisibleChanged += (_, _) => { if (window.IsVisible) opacityWhenShown ??= window.Opacity; };

            window.Show();
            Pump(50);

            Assert.Equal(0d, opacityWhenShown);
            Assert.Equal(1d, window.Opacity);
            Assert.False(snapshot.Task.IsCompleted);
            var placement = PopupWindowInteraction.CapturePlacement(window, "brightness-panel");
            Assert.Equal(screen.DeviceName, placement.MonitorId);
            if (screen.WorkingArea.Width > window.ActualWidth + 20) Assert.InRange(placement.RelativeX, 0.98, 1.0);
        });
    }

    [Fact]
    public void PopupIsCoveredByWindowEventsWithoutWaitingForPolling()
    {
        RunSta(() =>
        {
            using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
            using var popup = new PopupWindowThread();
            night.SetDimmingPercent(0);
            night.SetEnabled(true);
            // Disable polling entirely: covering this new popup must be event driven.
            ((DispatcherTimer)typeof(NightModeController)
                .GetField("_stackTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(night)!).Stop();
            popup.Show();
            var foreground = GetForegroundWindow();
            Pump(75);
            var windows = (List<NightDimWindow>)typeof(NightModeController)
                .GetField("_windows", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(night)!;
            var mask = windows.Single(w => System.Windows.Forms.Screen.FromHandle(
                new System.Windows.Interop.WindowInteropHelper(w).Handle).DeviceName ==
                System.Windows.Forms.Screen.FromHandle(popup.Handle).DeviceName);
            var handle = new System.Windows.Interop.WindowInteropHelper(mask).Handle;
            Assert.True(IsAbove(handle, popup.Handle));
            Assert.Equal(foreground, GetForegroundWindow());
            popup.Hide();
            popup.Show();
            Pump(75);
            Assert.True(IsAbove(handle, popup.Handle));
            using (night.Suspend())
            {
                popup.Hide(); popup.Show(); Pump(75);
                Assert.All(windows, w => Assert.False(w.IsVisible));
            }
        });
    }

    [Fact]
    public void DimmingChangesAreCoalescedAndClosingFlushesLastValue()
    {
        RunSta(() =>
        {
            using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
            using var window = new BrightnessControlWindow(new FakeBrightness(), night, new());
            var changed = typeof(BrightnessControlWindow).GetEvent("DimmingCommitted");
            Assert.NotNull(changed);
            var saved = new List<int>();
            var previews = new List<int>();
            window.DimmingPreviewChanged += previews.Add;
            changed.AddEventHandler(window, (Action<int>)saved.Add);
            window.Show(); Pump(70);
            Assert.Empty(saved);
            var slider = FindDimmingSlider(window);
            slider.Value = 50; slider.Value = 61; slider.Value = 72;
            Assert.Equal(3, previews.Count);
            Assert.Equal(72, previews[^1]);
            Assert.Empty(saved);
            Pump(350);
            Assert.Equal(72, Assert.Single(saved));
            slider.Value = 83;
            window.Close();
            Assert.Equal(2, saved.Count);
            Assert.Equal(83, saved[1]);
            Pump(350);
            Assert.Equal(2, saved.Count);
        });
    }

    [Fact]
    public void LaterTopmostPopupIsCoveredWithoutTakingFocusAndSuspensionHidesMask()
    {
        RunSta(() =>
        {
            using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
            using var popup = new PopupWindowThread();
            night.SetDimmingPercent(0); // Exercise native stacking without darkening the test desktop.
            night.SetEnabled(true);
            popup.Show();
            var foreground = GetForegroundWindow();
            Pump(400);
            var windows = (List<NightDimWindow>)typeof(NightModeController)
                .GetField("_windows", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(night)!;
            var mask = windows.Single(w => System.Windows.Forms.Screen.FromHandle(
                new System.Windows.Interop.WindowInteropHelper(w).Handle).DeviceName ==
                System.Windows.Forms.Screen.FromHandle(popup.Handle).DeviceName);
            var maskHandle = new System.Windows.Interop.WindowInteropHelper(mask).Handle;
            Assert.True(IsAbove(maskHandle, popup.Handle));
            Assert.Equal(foreground, GetForegroundWindow());
            using (night.Suspend())
            {
                Pump(200);
                Assert.All(windows, w => Assert.False(w.IsVisible));
            }
            Pump(200);
            Assert.True(mask.IsVisible);
            Assert.True(IsAbove(maskHandle, popup.Handle));
            night.SetEnabled(false);
            Pump(200);
            Assert.All(windows, w => Assert.False(w.IsVisible));
        });
    }

    private static Slider FindDimmingSlider(System.Windows.DependencyObject node)
    {
        if (node is Slider slider && System.Windows.Automation.AutomationProperties.GetName(slider) == "黑夜降暗程度") return slider;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var found = FindDimmingSliderOrNull(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
            if (found is not null) return found;
        }
        throw new InvalidOperationException("Dimming slider not found.");
    }
    private static Slider? FindDimmingSliderOrNull(System.Windows.DependencyObject node)
    {
        if (node is Slider slider && System.Windows.Automation.AutomationProperties.GetName(slider) == "黑夜降暗程度") return slider;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var found = FindDimmingSliderOrNull(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
            if (found is not null) return found;
        }
        return null;
    }
    private static bool IsAbove(nint upper, nint lower)
    {
        for (var handle = GetWindow(lower, 3); handle != 0; handle = GetWindow(handle, 3))
            if (handle == upper) return true;
        return false;
    }
    [DllImport("user32.dll")] private static extern nint GetWindow(nint handle, uint command);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();

    [Fact]
    public void OpeningDoesNotWriteAndRapidDraggingUsesLastValueOnAllScreens()
    {
        RunSta(() =>
        {
            using var night = new NightModeController(Dispatcher.CurrentDispatcher, preferFullscreenColor: false);
            var service = new FakeBrightness();
            using var window = new BrightnessControlWindow(service, night, new());
            window.Show(); Pump(70);
            Assert.Empty(service.Writes);
            var slider = (Slider)typeof(BrightnessControlWindow).GetField("_brightness", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            slider.Value = 20; slider.Value = 35; slider.Value = 42;
            Pump(300);
            Assert.Equal(2, service.Writes.Count);
            Assert.All(service.Writes, write => Assert.Equal(42, write.Item2));
        });
    }

    [Fact]
    public void TransparentOverlayCoversPhysicalBoundsAndDoesNotActivate()
    {
        RunSta(() =>
        {
            var window = new NightDimWindow { Opacity = 0 };
            try
            {
                var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
                window.SetPhysicalBounds(bounds);
                window.Show(); Pump(70);
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                Assert.True(GetWindowRect(handle, out var rect));
                Assert.Equal(bounds.Width, rect.Right - rect.Left);
                Assert.Equal(bounds.Height, rect.Bottom - rect.Top);
                Assert.False(window.ShowActivated);
                Assert.False(window.IsHitTestVisible);
                Assert.False(window.ShowInTaskbar);
            }
            finally { window.Close(); }
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }

    private sealed class PopupWindowThread : IDisposable
    {
        private readonly System.Windows.Forms.Form _form;
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _ready = new();
        private Exception? _failure;

        public PopupWindowThread()
        {
            _form = new System.Windows.Forms.Form
            {
                TopMost = true,
                ShowInTaskbar = false
            };
            _form.Shown += (_, _) =>
            {
                Handle = _form.Handle;
                _ready.Set();
            };
            _thread = new Thread(Run)
            {
                IsBackground = true
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            if (!_ready.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timed out creating the popup thread.");
            if (_failure is not null)
                throw new Xunit.Sdk.XunitException(_failure.ToString());
        }

        public nint Handle { get; private set; }

        public void Show() => Invoke(_form.Show);

        public void Hide() => Invoke(_form.Hide);

        public void Dispose()
        {
            if (!_thread.IsAlive)
            {
                _ready.Dispose();
                return;
            }

            try
            {
                _form.BeginInvoke(
                    (Action)System.Windows.Forms.Application.ExitThread);
            }
            catch (InvalidOperationException)
            {
            }
            _thread.Join(TimeSpan.FromSeconds(5));
            _ready.Dispose();
        }

        private void Run()
        {
            try
            {
                System.Windows.Forms.Application.Run(_form);
            }
            catch (Exception exception)
            {
                _failure = exception;
                _ready.Set();
            }
            finally
            {
                _form.Dispose();
            }
        }

        private void Invoke(Action action)
        {
            Exception? failure = null;
            using var completed = new ManualResetEventSlim();
            _form.BeginInvoke((Action)(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    completed.Set();
                }
            }));
            if (!completed.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timed out updating the popup thread.");
            if (failure is not null)
                throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint handle, out Rect rect);
    private sealed class FakeBrightness : IBrightnessService
    {
        public List<(string, int)> Writes = [];
        public Task<BrightnessSnapshot>? Snapshot { get; init; }
        public Task<BrightnessSnapshot> GetSnapshotAsync(CancellationToken cancellationToken) => Snapshot?.WaitAsync(cancellationToken)
            ?? Task.FromResult(new BrightnessSnapshot([new("a", "A", 10, null, true), new("b", "B", 80, null, false)]));
        public Task<BrightnessWriteResult> SetPercentAsync(string deviceId, int percent, CancellationToken cancellationToken)
        { Writes.Add((deviceId, percent)); return Task.FromResult(new BrightnessWriteResult(deviceId, percent, null)); }
        public void Dispose() { }
    }
}
