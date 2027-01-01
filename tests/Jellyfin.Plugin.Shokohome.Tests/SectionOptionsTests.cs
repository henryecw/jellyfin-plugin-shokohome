using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Tests;

public class SectionOptionsTests
{
    private static readonly SectionOptionDefinition[] Definitions =
    {
        SectionOption.Bool("hideCompleted", "Hide completed", true),
        SectionOption.Number("items", "Items", 5, 1, 20),
        SectionOption.Select("mode", "Mode", "random", new[]
        {
            new SectionOptionChoice("random", "Random"),
            new SectionOptionChoice("top-rated", "Top rated")
        }),
        SectionOption.Text("genre", "Genre", "Action")
    };

    [Fact]
    public void Defaults_AreUsedWhenNothingIsConfigured()
    {
        var options = new SectionOptions(Definitions, null);

        Assert.True(options.GetBool("hideCompleted"));
        Assert.Equal(5, options.GetInt("items"));
        Assert.Equal("random", options.GetString("mode"));
        Assert.Equal("Action", options.GetString("genre"));
    }

    [Fact]
    public void ConfiguredValues_OverrideDefaults_CaseInsensitively()
    {
        var configured = new[]
        {
            new SectionOptionValue { Key = "HIDECOMPLETED", Value = "false" },
            new SectionOptionValue { Key = "items", Value = "12" },
            new SectionOptionValue { Key = "mode", Value = "TOP-RATED" },
            new SectionOptionValue { Key = "genre", Value = "" }
        };

        var options = new SectionOptions(Definitions, configured);

        Assert.False(options.GetBool("hideCompleted"));
        Assert.Equal(12, options.GetInt("items"));
        Assert.Equal("top-rated", options.GetChoice("mode", "random", "random", "top-rated"));
        Assert.Equal(string.Empty, options.GetString("genre"));
    }

    [Fact]
    public void InvalidValues_FallBackSafely()
    {
        var configured = new[]
        {
            new SectionOptionValue { Key = "hideCompleted", Value = "not-a-bool" },
            new SectionOptionValue { Key = "items", Value = "abc" },
            new SectionOptionValue { Key = "mode", Value = "sql-injection" }
        };

        var options = new SectionOptions(Definitions, configured);

        Assert.True(options.GetBool("hideCompleted"));
        Assert.Equal(5, options.GetInt("items"));
        Assert.Equal("random", options.GetChoice("mode", "random", "random", "top-rated"));
    }

    [Fact]
    public void UnknownKeys_ReturnFallbacks()
    {
        var options = new SectionOptions(Definitions, null);

        Assert.Equal("x", options.GetString("missing", "x"));
        Assert.False(options.GetBool("missing"));
        Assert.Equal(7, options.GetInt("missing", 7));
        Assert.Equal("fallback", options.GetChoice("missing", "fallback", "a", "b"));
    }
}
