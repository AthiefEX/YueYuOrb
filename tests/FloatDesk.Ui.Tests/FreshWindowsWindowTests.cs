using System.Runtime.InteropServices;
using System.Windows.Interop;
using FloatDesk.App;
using FloatDesk.App.Views;

namespace FloatDesk.Ui.Tests;

[Collection("WPF")]
public sealed class FreshWindowsWindowTests
{
    [Fact]
    public void ExplicitBrowserOpenRestoresMouseInputWhileStartupKeepsWatching()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            AiBrowserWindow? window=null;
            try
            {
                window=new AiBrowserWindow(new AppDataPaths(Path.Combine(Path.GetTempPath(),"YueYu-Browser-"+Guid.NewGuid().ToString("N"))),_=>Task.CompletedTask);
                var handle=new WindowInteropHelper(window).EnsureHandle();
                window.PrepareForOpen(false);
                Assert.True(window.IsClickThrough);Assert.NotEqual(0,GetWindowLong(handle,-20)&0x20);
                window.PrepareForOpen(true);
                Assert.False(window.IsClickThrough);Assert.Equal(0,GetWindowLong(handle,-20)&0x20);Assert.Equal(0,GetWindowLong(handle,-20)&0x08000000);
                window.ToggleInteraction();Assert.True(window.IsClickThrough);
            }
            catch(Exception error){failure=error;}
            finally {window?.Dispose();window?.Close();}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        if(failure is not null)throw new Xunit.Sdk.XunitException(failure.ToString());
    }
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]private static extern int GetWindowLong(nint handle,int index);
}
