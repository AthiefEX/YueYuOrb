using System.Globalization;
using System.Xml.Linq;

namespace FloatDesk.Ui.Tests;

/// <summary>
/// Guards the assistant chrome rebuilt for 1.4.42: borderless icon buttons, circular send/stop,
/// one shared floating surface for menus and popups, and a switch whose knob can never bite into
/// the track.
/// </summary>
public sealed class AssistantChromeVisualTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void SwitchKnobFitsInsideTheTrackWithoutTouchingItsCaps()
    {
        var (track, knob) = SwitchParts();
        Assert.Equal(40, Number(track, "Width"));
        Assert.Equal(22, Number(track, "Height"));
        Assert.Equal(11, Number(track, "CornerRadius"));
        Assert.Equal(18, Number(knob, "Width"));
        Assert.Equal(18, Number(knob, "Height"));
        Assert.Equal("2", (string?)knob.Attribute("Margin"));
        Assert.Equal(Number(track, "Height"), Number(knob, "Height") + 2 * Inset(knob));
    }

    [Fact]
    public void SwitchUsesAWhiteKnobAndStrokeFreeTrack()
    {
        var (track, knob) = SwitchParts();
        Assert.Equal("{DynamicResource SettingsSwitchOffBrush}", (string?)track.Attribute("Background"));
        Assert.Null(track.Attribute("BorderThickness"));
        Assert.Equal("#FFFFFF", (string?)knob.Attribute("Fill"));
        Assert.Null(knob.Attribute("Stroke"));
        Assert.Null(knob.Attribute("StrokeThickness"));
        var shadow = Assert.Single(knob.Descendants(Presentation + "DropShadowEffect"));
        Assert.Equal(5, Number(shadow, "BlurRadius"));
        Assert.Equal(1, Number(shadow, "ShadowDepth"));
        Assert.Equal(0.18, Number(shadow, "Opacity"));
        Assert.Contains(Template("ToggleSwitchTemplate").Descendants(Presentation + "Setter"),
            setter => (string?)setter.Attribute("Value") == "{DynamicResource SettingsSwitchOnBrush}");
    }

    [Fact]
    public void SwitchTravelMatchesTheRemainingTrackWidth()
    {
        var (track, knob) = SwitchParts();
        var travel = Template("ToggleSwitchTemplate").Descendants(Presentation + "DoubleAnimation")
            .Where(element => (string?)element.Attribute("Storyboard.TargetProperty") == "X")
            .ToArray();
        var distance = Number(track, "Width") - Number(knob, "Width") - 2 * Inset(knob);
        Assert.Equal(18, distance);
        Assert.Equal(2, travel.Length);
        Assert.Contains(travel, animation => Number(animation, "To") == distance);
        Assert.Contains(travel, animation => Number(animation, "To") == 0);
        Assert.All(travel, animation => Assert.NotNull(animation.Descendants(Presentation + "CubicEase").FirstOrDefault()));
    }
    [Fact]
    public void AssistantToolbarUsesBorderlessIconsAndCircularActions()
    {
        var source = File.ReadAllText(FindRepoFile("src/FloatDesk.App/Views/AssistantWindow.Workspace.cs"));
        Assert.Contains("ApplyStyle(button, \"IconButtonStyle\")", source, StringComparison.Ordinal);
        Assert.Contains("\"CrystalDiscButtonStyle\"", source, StringComparison.Ordinal);
        Assert.Contains("\"RingIconButtonStyle\"", source, StringComparison.Ordinal);
        // The send button used to borrow the rectangular primary style.
        Assert.DoesNotContain("ApplyStyle(_send, \"PrimaryActionButtonStyle\")", source, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(button, hint)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void MenusTooltipsAndPopupCardsShareOneFloatingSurface()
    {
        var document = XDocument.Load(FindRepoFile("src/FloatDesk.App/Resources/SettingsWindowResources.xaml"));
        var styles = document.Descendants(Presentation + "Style").ToArray();
        foreach (var type in new[] { "ContextMenu", "MenuItem", "ToolTip" })
        {
            Assert.True(
                styles.Any(style => (string?)style.Attribute("TargetType") == $"{{x:Type {type}}}" && style.Attribute(Xaml + "Key") is null),
                "the implicit style for " + type + " is missing");
        }

        var surface = styles.Single(style => (string?)style.Attribute(Xaml + "Key") == "FloatingSurfaceStyle");
        var setters = surface.Descendants(Presentation + "Setter").ToArray();
        Assert.Contains(setters, setter => (string?)setter.Attribute("Property") == "CornerRadius" && (string?)setter.Attribute("Value") == "14");
        Assert.Contains(setters, setter => (string?)setter.Attribute("Property") == "Effect");

        var menu = styles.Single(element => (string?)element.Attribute("TargetType") == "{x:Type ContextMenu}" && element.Attribute(Xaml + "Key") is null);
        Assert.Contains(menu.Descendants(Presentation + "Border"), element => (string?)element.Attribute("Style") == "{StaticResource FloatingSurfaceStyle}");
        var item = styles.Single(element => (string?)element.Attribute("TargetType") == "{x:Type MenuItem}" && element.Attribute(Xaml + "Key") is null);
        Assert.Contains(item.Descendants(Presentation + "Border"), element => (string?)element.Attribute("CornerRadius") == "9");
        var toolTip = styles.Single(element => (string?)element.Attribute("TargetType") == "{x:Type ToolTip}" && element.Attribute(Xaml + "Key") is null);
        Assert.Contains(toolTip.Descendants(Presentation + "Border"), element => (string?)element.Attribute("CornerRadius") == "9");
    }

    [Fact]
    public void AssistantChromeStylesArePresentAndPaintNothingAtRest()
    {
        var xaml = File.ReadAllText(FindRepoFile("src/FloatDesk.App/Resources/SettingsWindowResources.xaml"));
        foreach (var key in new[] { "IconButtonStyle", "CrystalDiscButtonStyle", "RingIconButtonStyle", "ChipButtonStyle", "ComposerTextBoxStyle", "FloatingSurfaceStyle" })
            Assert.Contains($"x:Key=\"{key}\"", xaml, StringComparison.Ordinal);

        var document = XDocument.Parse(xaml);
        var style = document.Descendants(Presentation + "Style")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == "IconButtonStyle");
        var setters = style.Descendants(Presentation + "Setter").ToArray();
        Assert.Contains(setters, setter => (string?)setter.Attribute("Property") == "Background" && (string?)setter.Attribute("Value") == "Transparent");
        Assert.Contains(setters, setter => (string?)setter.Attribute("Property") == "BorderThickness" && (string?)setter.Attribute("Value") == "0");

        var halo = Template("GhostIconButtonTemplate").Descendants(Presentation + "Ellipse")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "IconHalo");
        Assert.Equal("Transparent", (string?)halo.Attribute("Fill"));
    }

    private static (XElement Track, XElement Knob) SwitchParts()
    {
        var template = Template("ToggleSwitchTemplate");
        return (
            template.Descendants(Presentation + "Border").Single(element => (string?)element.Attribute(Xaml + "Name") == "SwitchTrack"),
            template.Descendants(Presentation + "Ellipse").Single(element => (string?)element.Attribute(Xaml + "Name") == "SwitchKnob"));
    }

    private static XElement Template(string key)
    {
        var document = XDocument.Load(FindRepoFile("src/FloatDesk.App/Resources/SettingsWindowResources.xaml"));
        return document.Descendants(Presentation + "ControlTemplate")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == key);
    }

    private static double Number(XElement element, string attribute) =>
        double.Parse((string)element.Attribute(attribute)!, CultureInfo.InvariantCulture);

    private static double Inset(XElement knob)
    {
        var parts = ((string)knob.Attribute("Margin")!)
            .Split(',', StringSplitOptions.TrimEntries)
            .Select(part => double.Parse(part, CultureInfo.InvariantCulture))
            .ToArray();
        return parts[0];
    }

    private static string FindRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not find repository file '{relativePath}'.");
    }
}
