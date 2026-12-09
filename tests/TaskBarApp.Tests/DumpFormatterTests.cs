using TaskBarApp.App;
using TaskBarApp.Models;

namespace TaskBarApp.Tests;

public class DumpFormatterTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(9));

    private static BatteryReading R(string name, int? pct, DateTimeOffset? ts = null,
        ConnectionState c = ConnectionState.Connected) =>
        new("001122AABBCC", name, pct, c, Now, "PnP", ts);

    private static string Run(params (string, IReadOnlyList<BatteryReading>, IReadOnlyList<string>)[] items) =>
        DumpFormatter.Format(items, Now);

    private static string[] Lines(string s) => s.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

    [Fact]
    public void BatteryPercent_Null_IsDashes_And_Value_HasPercent()
    {
        string s = Run(("P", new[] { R("Null", null), R("Sixty", 60) }, Array.Empty<string>()));
        Assert.Contains("001122AABBCC  Null  --  Connected  PnP  -", s);
        Assert.Contains("001122AABBCC  Sixty  60%  Connected  PnP  -", s);
    }

    [Fact]
    public void BatteryPercent_Boundaries_0_And_100()
    {
        string s = Run(("P", new[] { R("Z", 0), R("F", 100) }, Array.Empty<string>()));
        Assert.Contains("  Z  0%  ", s);
        Assert.Contains("  F  100%  ", s);
    }

    [Fact]
    public void SourceTimestamp_Null_IsDash_And_Value_IsFormatted()
    {
        var ts = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(9));
        string s = Run(("P", new[] { R("A", 50, ts), R("B", 50) }, Array.Empty<string>()));
        Assert.Contains("A  50%  Connected  PnP  2026-03-04 05:06:07 +09:00", s);
        Assert.EndsWith("B  50%  Connected  PnP  -", Lines(s).First(l => l.Contains("  B  ")));
    }

    [Fact]
    public void Diagnostics_AreIndented()
    {
        string s = Run(("P", new[] { R("A", 1) }, new[] { "msg1", "msg2" }));
        string[] lines = Lines(s);
        int i = Array.IndexOf(lines, "  診断:");
        Assert.True(i >= 0);
        Assert.Equal("    msg1", lines[i + 1]);
        Assert.Equal("    msg2", lines[i + 2]);
    }

    [Fact]
    public void NoDiagnostics_NoDiagnosticHeader()
    {
        string s = Run(("P", new[] { R("A", 1) }, Array.Empty<string>()));
        Assert.DoesNotContain("診断", s);
    }

    [Fact]
    public void EmptyReadings_ShowsHeadingAndNoDevice()
    {
        string s = Run(("Empty", Array.Empty<BatteryReading>(), Array.Empty<string>()));
        string[] lines = Lines(s);
        int i = Array.IndexOf(lines, "== Empty ==");
        Assert.True(i >= 0);
        Assert.Equal("(デバイスなし)", lines[i + 1]);
    }

    [Fact]
    public void EmptyReadings_WithDiagnostics_ShowsBoth()
    {
        string s = Run(("Empty", Array.Empty<BatteryReading>(), new[] { "oops" }));
        Assert.Contains("(デバイスなし)", s);
        Assert.Contains("    oops", s);
    }

    [Fact]
    public void MultipleProviders_HeadingsInOrder()
    {
        string s = Run(
            ("One", new[] { R("A", 1) }, Array.Empty<string>()),
            ("Two", Array.Empty<BatteryReading>(), Array.Empty<string>()));
        Assert.True(s.IndexOf("== One ==", StringComparison.Ordinal) < s.IndexOf("== Two ==", StringComparison.Ordinal));
    }

    [Fact]
    public void EmptyResults_NoException_ShowsNoProviderAndHeaderTime()
    {
        string s = DumpFormatter.Format(
            Array.Empty<(string, IReadOnlyList<BatteryReading>, IReadOnlyList<string>)>(), Now);
        Assert.Contains("(Provider なし)", s);
        Assert.Contains("2026-01-02 03:04:05 +09:00", s);
    }

    [Fact]
    public void NullResults_Throws() =>
        Assert.Throws<ArgumentNullException>(() => DumpFormatter.Format(null!, Now));
}
