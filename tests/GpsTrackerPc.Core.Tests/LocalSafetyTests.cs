using GpsTrackerPc.Core.Util;
using Xunit;

namespace GpsTrackerPc.Core.Tests;

public class LocalSafetyTests
{
    [Theory]
    [InlineData("https://gpstracker.local/index.html", true)]
    [InlineData("https://GPSTRACKER.local/activity.html?track=1", true)]
    [InlineData("blob:https://gpstracker.local/6f1c2d", true)]
    [InlineData("http://gpstracker.local/index.html", false)]
    [InlineData("https://gpstracker.local.evil.com/", false)]
    [InlineData("https://evil.com/?gpstracker.local", false)]
    [InlineData("blob:https://evil.com/6f1c2d", false)]
    [InlineData("file:///C:/Users/a/social.json", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyOwnHttpsHostsAreLocalPages(string? uri, bool expected)
    {
        Assert.Equal(expected, LocalSafety.IsLocalPage(uri, "gpstracker.local", "gpstracker-data.local"));
    }

    [Theory]
    [InlineData("https://www.openstreetmap.org/copyright", true)]
    [InlineData("http://example.com", true)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:privacy", false)]
    [InlineData("javascript:alert(1)", false)]
    public void OnlyHttpLinksOpenInSystemBrowser(string uri, bool expected)
    {
        Assert.Equal(expected, LocalSafety.IsExternalWebLink(uri));
    }

    [Fact]
    public void DataDirectoryMustNotExposeSettingsOrDriveRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "GpsTrackerPcTests", Guid.NewGuid().ToString("N"));
        var settings = Path.Combine(root, "LocalAppData", "GpsTrackerPc");

        Assert.Null(LocalSafety.CheckDataDirectory(Path.Combine(settings, "data"), settings));
        Assert.Null(LocalSafety.CheckDataDirectory(Path.Combine(root, "MyRecords"), settings));
        Assert.Null(LocalSafety.CheckDataDirectory(settings + "-records", settings));

        Assert.NotNull(LocalSafety.CheckDataDirectory(settings, settings));
        Assert.NotNull(LocalSafety.CheckDataDirectory(settings + Path.DirectorySeparatorChar, settings));
        Assert.NotNull(LocalSafety.CheckDataDirectory(Path.Combine(root, "LocalAppData"), settings));
        Assert.NotNull(LocalSafety.CheckDataDirectory(root, settings));
        Assert.NotNull(LocalSafety.CheckDataDirectory(Path.GetPathRoot(root)!, settings));
    }
}
