using DayNew.Services;
using Xunit;

namespace DayNew.SyncTests;

public sealed class AppUpdateServiceTests
{
    [Theory]
    [InlineData("v1.2.0", "1.1.2", 1)]
    [InlineData("1.2.0", "v1.2.0", 0)]
    [InlineData("v1.1.9", "v1.2.0", -1)]
    [InlineData("v1.2.0-beta.1", "1.2.0", 0)]
    [InlineData("v1.10.0", "v1.2.0", 1)]
    public void CompareVersions_HandlesPrefixAndMultiDigitSegments(string a, string b, int expectedSign)
    {
        var cmp = Math.Sign(AppUpdateService.CompareVersions(a, b));
        Assert.Equal(expectedSign, cmp);
    }

    [Fact]
    public void ApplyMirror_OnlyRewritesGithubDownloadHosts()
    {
        const string assetUrl = "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew.App-win-Setup.exe";
        const string cdnUrl = "https://objects.githubusercontent.com/github-production-release-asset/123/setup.exe";
        const string apiUrl = "https://api.github.com/repos/Purestblues/DayNew/releases/latest";

        Assert.Equal(assetUrl, AppUpdateService.ApplyMirror(assetUrl, ""));
        Assert.Equal(assetUrl, AppUpdateService.ApplyMirror(assetUrl, "   "));
        Assert.Equal("https://gh-proxy.com/" + assetUrl, AppUpdateService.ApplyMirror(assetUrl, "https://gh-proxy.com"));
        Assert.Equal("https://gh-proxy.com/" + cdnUrl, AppUpdateService.ApplyMirror(cdnUrl, "https://gh-proxy.com/"));
        Assert.Equal(apiUrl, AppUpdateService.ApplyMirror(apiUrl, "https://gh-proxy.com/"));
    }

    [Fact]
    public void TryParseLatestRelease_ExtractsVersionNotesAndWindowsSetupAsset()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "body": "更新说明",
          "assets": [
            {
              "name": "DayNew-Android-v1.2.0.apk",
              "browser_download_url": "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew-Android-v1.2.0.apk"
            },
            {
              "name": "DayNew.App-win-Setup.exe",
              "browser_download_url": "https://github.com/Purestblues/DayNew/releases/download/v1.2.0/DayNew.App-win-Setup.exe"
            }
          ]
        }
        """;

        var ok = AppUpdateService.TryParseLatestRelease(json, out var info);
        Assert.True(ok);
        Assert.NotNull(info);
        Assert.Equal("1.2.0", info!.Version);
        Assert.Equal("更新说明", info.Notes);
        var setup = info.FindWindowsSetupAsset();
        Assert.NotNull(setup);
        Assert.Equal("DayNew.App-win-Setup.exe", setup!.Name);
    }
}
