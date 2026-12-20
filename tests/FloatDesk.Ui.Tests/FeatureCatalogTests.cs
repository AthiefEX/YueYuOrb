using FloatDesk.App.Modules;
using FloatDesk.Core.Models;

namespace FloatDesk.Ui.Tests;

public sealed class FeatureCatalogTests
{
    private static readonly string[] ShutdownOrder = ["consumer", "dependency"];
    [Fact]
    public void DuplicateHotkeyRejectsEntireRegistration()
    {
        var catalog = new FeatureCatalog();
        var calls = 0;
        catalog.Add(new("one") { Hotkeys = new() { [HotkeyAction.Notes] = () => calls++ } });

        Assert.Throws<InvalidOperationException>(() => catalog.Add(new("two")
        {
            Hotkeys = new() { [HotkeyAction.Notes] = () => calls += 10, [HotkeyAction.Assistant] = () => calls += 100 }
        }));

        Assert.True(catalog.TryInvoke(HotkeyAction.Notes));
        Assert.False(catalog.TryInvoke(HotkeyAction.Assistant));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ShutdownReleasesInReverseOrderAndContinuesAfterFailure()
    {
        var catalog = new FeatureCatalog();
        var order = new List<string>();
        catalog.Add(new("dependency") { Stop = () => order.Add("dependency") });
        catalog.Add(new("consumer") { Stop = () => throw new InvalidOperationException() });

        catalog.Stop((id, _) => order.Add(id));
        catalog.Stop((id, _) => order.Add(id));

        Assert.Equal(ShutdownOrder, order);
    }
}
