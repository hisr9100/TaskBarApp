using TaskBarApp.Models;
using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class TooltipFormatterTests
{
    private static DeviceState S(string name, int? pct, ConnectionState c = ConnectionState.Connected, DateTimeOffset? t = null) =>
        new("001122AABBCC", name, pct, c, t, "PnP");

    [Fact]
    public void Normal_WithTime_ConvertedToTimeZone()
    {
        var t = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(9));
        Assert.Equal("Buds\n80% (18:04 更新)", TooltipFormatter.Format(S("Buds", 80, t: t), TimeZoneInfo.Utc));
    }

    [Fact]
    public void Normal_NoTime() =>
        Assert.Equal("Buds\n80%", TooltipFormatter.Format(S("Buds", 80), TimeZoneInfo.Utc));

    [Fact]
    public void NullBattery() =>
        Assert.Equal("Buds\n取得不可", TooltipFormatter.Format(S("Buds", null), TimeZoneInfo.Utc));

    [Fact]
    public void NullState_Throws() =>
        Assert.Throws<ArgumentNullException>(() => TooltipFormatter.Format(null!));

    [Fact]
    public void NoDevicesText_FitsMaxLength() =>
        Assert.True(TooltipFormatter.NoDevicesText.Length <= TooltipFormatter.MaxLength);

    [Fact]
    public void IconErrorText_FitsMaxLength() =>
        Assert.True(TooltipFormatter.IconErrorText.Length <= TooltipFormatter.MaxLength);

    [Fact]
    public void HiddenByUserText_FitsMaxLength_AndDiffersFromNoDevicesText()
    {
        Assert.True(TooltipFormatter.HiddenByUserText.Length <= TooltipFormatter.MaxLength);
        Assert.True(TooltipFormatter.HiddenByUserText.Length <= 63);
        Assert.NotEqual(TooltipFormatter.NoDevicesText, TooltipFormatter.HiddenByUserText);
    }

    [Fact]
    public void Exactly63_NotTruncated()
    {
        string suffix = "\n80%";
        string name = new string('a', 63 - suffix.Length);
        string r = TooltipFormatter.Format(S(name, 80), TimeZoneInfo.Utc);
        Assert.Equal(63, r.Length);
        Assert.Equal(name + suffix, r);
        Assert.DoesNotContain("…", r);
    }

    [Fact]
    public void Over63_Truncated()
    {
        string name = new string('a', 100);
        string r = TooltipFormatter.Format(S(name, 80), TimeZoneInfo.Utc);
        Assert.True(r.Length <= 63);
        Assert.Contains("…", r);
        Assert.EndsWith("\n80%", r);
    }

    [Fact]
    public void Over63_JustOne_Truncated()
    {
        string name = new string('a', 63 - "\n80%".Length + 1);
        string r = TooltipFormatter.Format(S(name, 80), TimeZoneInfo.Utc);
        Assert.True(r.Length <= 63);
        Assert.Contains("…", r);
        Assert.EndsWith("\n80%", r);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Surrogates_NoLoneSurrogate(int prefix)
    {
        string name = new string('a', prefix) + string.Concat(Enumerable.Repeat("😀", 60));
        var t = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        string r = TooltipFormatter.Format(S(name, 80, t: t), TimeZoneInfo.Utc);
        Assert.True(r.Length <= 63);
        Assert.Contains("…", r);
        Assert.EndsWith("\n80% (03:04 更新)", r);
        for (int i = 0; i < r.Length; i++)
        {
            if (char.IsHighSurrogate(r[i]))
            {
                Assert.True(i + 1 < r.Length && char.IsLowSurrogate(r[i + 1]));
                i++;
            }
            else
            {
                Assert.False(char.IsLowSurrogate(r[i]));
            }
        }
    }
}
