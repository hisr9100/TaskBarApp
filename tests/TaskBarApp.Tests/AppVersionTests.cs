namespace TaskBarApp.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("0.1.0+abc123", "0.1.0")]
    [InlineData("1.2.3-beta.1+sha.deadbeef", "1.2.3-beta.1")]
    public void Normalize_RemovesBuildMetadata(string input, string expected)
    {
        Assert.Equal(expected, AppVersion.Normalize(input));
    }

    [Fact]
    public void Display_MatchesDirectoryBuildPropsVersion()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", AppVersion.Display);
    }
}
