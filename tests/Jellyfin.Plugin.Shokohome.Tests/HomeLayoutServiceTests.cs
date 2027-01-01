using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class HomeLayoutServiceTests
{
    private static readonly SectionOptionDefinition[] SampleOptions =
    {
        SectionOption.Bool("flag", "Flag", true)
    };

    private static HomeLayoutService CreateService(out FakeSectionProvider alpha, out FakeSectionProvider beta, out FakeSectionProvider optional)
    {
        alpha = new FakeSectionProvider("alpha", defaultTitle: "Alpha", defaultLimit: 10, options: SampleOptions);
        beta = new FakeSectionProvider("beta", defaultTitle: "Beta", defaultDisplayMode: DisplayModes.Poster, defaultLimit: 16);
        optional = new FakeSectionProvider("optional", enabledByDefault: false, defaultTitle: "Optional", defaultLimit: 8);
        var registry = new SectionRegistry(new ISectionProvider[] { alpha, beta, optional });
        return new HomeLayoutService(registry);
    }

    [Fact]
    public void Resolve_EmptyConfig_ReturnsRegistryOrderWithProviderDefaults()
    {
        var layout = CreateService(out _, out _, out _);

        var resolved = layout.Resolve(new PluginConfiguration());

        Assert.Equal(new[] { "alpha", "beta", "optional" }, resolved.Select(s => s.Provider.Id).ToArray());
        Assert.True(resolved[0].Enabled);
        Assert.Equal("Alpha", resolved[0].Title);
        Assert.Equal(10, resolved[0].Limit);
        Assert.Equal(DisplayModes.Landscape, resolved[0].DisplayMode);
        Assert.Equal(DisplayModes.Poster, resolved[1].DisplayMode);
        Assert.False(resolved[2].Enabled);
    }

    [Fact]
    public void Resolve_AppliesConfiguredOrderAndOverrides()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "beta", Enabled = true, Title = "Custom Beta", Limit = 5, DisplayMode = "landscape" },
                new() { Id = "alpha", Enabled = false }
            }
        };

        var resolved = layout.Resolve(config);

        // Configured order first (beta, alpha), missing providers appended afterwards (optional).
        Assert.Equal(new[] { "beta", "alpha", "optional" }, resolved.Select(s => s.Provider.Id).ToArray());
        Assert.Equal("Custom Beta", resolved[0].Title);
        Assert.Equal(5, resolved[0].Limit);
        Assert.Equal(DisplayModes.Landscape, resolved[0].DisplayMode);
        Assert.False(resolved[1].Enabled);
        Assert.Equal("Alpha", resolved[1].Title);
        Assert.Equal("Optional", resolved[2].Title);
    }

    [Fact]
    public void Resolve_IgnoresUnknownAndDuplicateConfiguredIds()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "beta" },
                new() { Id = "unknown-provider" },
                new() { Id = "BETA", Enabled = false },
                new() { Id = "alpha" }
            }
        };

        var resolved = layout.Resolve(config);

        Assert.Equal(new[] { "beta", "alpha", "optional" }, resolved.Select(s => s.Provider.Id).ToArray());
        Assert.True(resolved[0].Enabled); // the first beta entry wins
    }

    [Theory]
    [InlineData(999, 50)]
    [InlineData(1, 1)]
    [InlineData(0, 10)] // 0 means provider default
    [InlineData(-3, 10)]
    public void Resolve_ClampsLimitOrUsesProviderDefault(int configured, int expected)
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig> { new() { Id = "alpha", Limit = configured } }
        };

        var resolved = layout.Resolve(config);

        Assert.Equal(expected, resolved[0].Limit);
    }

    [Fact]
    public void Resolve_InvalidDisplayModeFallsBackToProviderDefault()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig> { new() { Id = "beta", DisplayMode = "masonry" } }
        };

        var resolved = layout.Resolve(config);

        Assert.Equal(DisplayModes.Poster, resolved[0].DisplayMode);
    }

    [Fact]
    public void Resolve_MergesOptionDefaultsWithConfiguredValues()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new()
                {
                    Id = "alpha",
                    Options = new List<SectionOptionValue> { new() { Key = "flag", Value = "false" } }
                }
            }
        };

        var resolved = layout.Resolve(config);
        var unconfigured = layout.Resolve(new PluginConfiguration());

        Assert.False(resolved[0].Options.GetBool("flag"));
        Assert.True(unconfigured[0].Options.GetBool("flag"));
    }

    [Fact]
    public void ResolveEnabled_FiltersOutDisabledSections()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig>
            {
                new() { Id = "alpha", Enabled = true },
                new() { Id = "beta", Enabled = false }
            }
        };

        var enabled = layout.ResolveEnabled(config);

        Assert.Equal(new[] { "alpha" }, enabled.Select(s => s.Provider.Id).ToArray());
        Assert.DoesNotContain(enabled, s => s.Provider.Id == "optional");
    }

    [Fact]
    public void CreateDefaultConfiguration_ContainsEveryProviderInOrderWithDefaults()
    {
        var layout = CreateService(out _, out _, out _);

        var defaults = layout.CreateDefaultConfiguration();

        Assert.Equal(new[] { "alpha", "beta", "optional" }, defaults.Sections.Select(s => s.Id).ToArray());
        Assert.True(defaults.Sections[0].Enabled);
        Assert.False(defaults.Sections[2].Enabled);
        Assert.All(defaults.Sections, s => Assert.Equal(0, s.Limit));
        Assert.All(defaults.Sections, s => Assert.Empty(s.Options));
        Assert.True(defaults.HomepageEnabled);
        Assert.True(defaults.HeroEnabled);
    }

    [Fact]
    public void Find_IsCaseInsensitive_AndReturnsDisabledSections()
    {
        var layout = CreateService(out _, out _, out _);
        var config = new PluginConfiguration
        {
            Sections = new List<SectionConfig> { new() { Id = "alpha", Enabled = false } }
        };

        var found = layout.Find(config, " ALPHA ");
        var missing = layout.Find(config, "nope");

        Assert.NotNull(found);
        Assert.Equal("alpha", found!.Provider.Id);
        Assert.False(found.Enabled);
        Assert.Null(missing);
    }

    [Fact]
    public void Registry_RejectsDuplicateProviderIds()
    {
        var providers = new ISectionProvider[]
        {
            new FakeSectionProvider("dup"),
            new FakeSectionProvider("dup")
        };

        Assert.Throws<InvalidOperationException>(() => new SectionRegistry(providers));
    }
}
