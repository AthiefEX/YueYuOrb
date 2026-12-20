using FloatDesk.Core.Assistant;

namespace FloatDesk.Infrastructure.Tests;

public sealed class AssistantProfileTests
{
    [Fact]
    public void SelectedProfileOverridesLegacyAndDisablingItDoesNotFallBack()
    {
        var profile = new AssistantApiProfile(Guid.NewGuid(), "second key", "https://second.test/v1", "chosen", true);
        var settings = new AssistantSettings { Endpoint = "https://old.test/v1", Model = "old", Profiles = [profile], ActiveProfileId = profile.Id };
        var resolved = AssistantConnections.Chat(settings);
        Assert.Equal(profile.Endpoint, resolved.Endpoint); Assert.Equal(profile.Model, resolved.Model);
        Assert.Throws<InvalidOperationException>(() => AssistantConnections.Chat(settings with { Profiles = [profile with { Enabled = false }] }));
        Assert.Equal("old", AssistantConnections.Chat(new() { Endpoint = "https://old.test/v1", Model = "old" }).Model);
    }

    [Fact]
    public void SearchInheritsGlobalUnlessAnExplicitProfileIsConfigured()
    {
        var settings = new AssistantSettings { SearchEnabled = true, Endpoint = "https://global.test/v1", Model = "global" };
        var inherited = AssistantConnections.Search(settings);
        Assert.Equal(settings.Endpoint, inherited.Endpoint);
        Assert.Equal(settings.Model, inherited.Model);

        var profile = new AssistantApiProfile(Guid.NewGuid(), "search", "https://search.test/v1", "search-model", true);
        var overridden = settings with { Profiles = [profile], SearchProfileId = profile.Id };
        Assert.Equal(profile.Model, AssistantConnections.Search(overridden).Model);
        Assert.Throws<InvalidOperationException>(() => AssistantConnections.Search(overridden with
        {
            Profiles = [profile with { Enabled = false }]
        }));
    }

    [Fact]
    public void AssistantNamesAreValidated()
    {
        Assert.NotEmpty(AssistantSettingsValidator.Validate(new() { DisplayName = "bad\nname" }));
        Assert.NotEmpty(AssistantSettingsValidator.Validate(new() { WindowTitle = "" }));
    }
}
