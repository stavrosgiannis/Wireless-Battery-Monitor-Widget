using Wireless_Battery_Monitor_Widget.Services.Updates;

namespace Wireless_Battery_Monitor_Widget.Tests.Services;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("v1.2.3", 1, 2, 3)]
    [InlineData("V10.20.30", 10, 20, 30)]
    [InlineData("1.2.3-dev.4", 1, 2, 3)]
    [InlineData("1.2.3+abcdef0", 1, 2, 3)]
    [InlineData(" v0.0.1 ", 0, 0, 1)]
    public void Parses_tags_and_app_versions(string text, int major, int minor, int patch)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version));
        Assert.Equal(new ReleaseVersion(major, minor, patch), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("v1.2.x")]
    [InlineData("release-1.2.3")]
    [InlineData("-1.2.3")]
    [InlineData("99999999999.0.0")]
    public void Rejects_anything_else(string? text) =>
        Assert.False(ReleaseVersion.TryParse(text, out _));

    [Theory]
    [InlineData("1.1.3", "1.1.2", 1)]
    [InlineData("1.2.0", "1.1.9", 1)]
    [InlineData("2.0.0", "1.99.99", 1)]
    [InlineData("1.10.0", "1.9.0", 1)] // numbers, not text
    [InlineData("1.1.2", "1.1.2", 0)]
    [InlineData("1.1.2", "1.1.2-dev.7", 0)] // a dev build counts as the tag it was built after
    [InlineData("1.1.1", "1.1.2", -1)]
    public void Compares_the_three_numbers(string a, string b, int expected)
    {
        Assert.True(ReleaseVersion.TryParse(a, out var left));
        Assert.True(ReleaseVersion.TryParse(b, out var right));
        Assert.Equal(expected, Math.Sign(left.CompareTo(right)));
        Assert.Equal(expected > 0, left > right);
        Assert.Equal(expected < 0, left < right);
    }

    [Fact]
    public void A_build_without_tag_is_unknown()
    {
        Assert.True(ReleaseVersion.TryParse("0.0.0-dev", out var version));
        Assert.True(version.IsUnknown);
        Assert.False(new ReleaseVersion(0, 0, 1).IsUnknown);
    }

    [Fact]
    public void Prints_without_v() => Assert.Equal("1.2.3", new ReleaseVersion(1, 2, 3).ToString());
}
