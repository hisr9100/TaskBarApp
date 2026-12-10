using TaskBarApp.Core;
using TaskBarApp.Models;
using TaskBarApp.Settings;

namespace TaskBarApp.Tests;

public class TargetSelectionTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const string A = "001122AABBCC";
    private const string B = "112233445566";
    private const string C = "223344556677";

    private static DeviceState D(string id, string name, ConnectionState c = ConnectionState.Connected)
        => new(id, name, 50, c, T, "PnP");

    private static readonly IReadOnlyList<DeviceState> Known = new[] { D(A, "Mouse"), D(B, "Kbd"), D(C, "Pad") };

    private static string[] Ids(params string[] ids) => ids;

    [Fact]
    public void Compute_ShowAll_ReturnsEmptyAndFalse()
    {
        var r = TargetSelection.Compute(new List<string> { "Mouse" }, Known, Ids(A), showAll: true);
        Assert.Empty(r.TargetDevices);
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_NothingChecked_ReturnsNoDevices()
    {
        var r = TargetSelection.Compute(new List<string>(), Known, Ids(), showAll: false);
        Assert.Empty(r.TargetDevices);
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_AllUncheckedWithExistingKnownTargets_ReturnsNoDevices()
    {
        var r = TargetSelection.Compute(new List<string> { "Mouse", A }, Known, Ids(), showAll: false);
        Assert.Empty(r.TargetDevices);
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_TargetNotInList_IsKeptEvenIfAllUnchecked()
    {
        var r = TargetSelection.Compute(new List<string> { "FF:FF:FF:FF:FF:FF" }, Known, Ids(), showAll: false);
        Assert.Equal(new[] { "FF:FF:FF:FF:FF:FF" }, r.TargetDevices.ToArray());
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_AllUnchecked_MixedUnmatchedAndKnown_KeepsOnlyUnmatched()
    {
        var r = TargetSelection.Compute(new List<string> { "Mouse", "Ghost", A }, Known, Ids(), showAll: false);
        Assert.Equal(new[] { "Ghost" }, r.TargetDevices.ToArray());
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_NoKnownDevices_WithUnmatched_KeepsAndShowsNoDevices()
    {
        var r = TargetSelection.Compute(new List<string> { "Ghost" }, new List<DeviceState>(), Ids(), showAll: false);
        Assert.Equal(new[] { "Ghost" }, r.TargetDevices.ToArray());
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_NoKnownDevices_NoTargets_ReturnsEmptyAndNoDevices()
    {
        var r = TargetSelection.Compute(null, new List<DeviceState>(), Ids(), showAll: false);
        Assert.Empty(r.TargetDevices);
        Assert.True(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_FromShowNoDevicesWithUnmatched_CheckOne_AppendsAfterUnmatched()
    {
        var s = new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Ghost" } };
        var r = TargetSelection.Compute(s.TargetDevices, Known, Ids(B), showAll: false);
        Assert.Equal(new[] { "Ghost", "11:22:33:44:55:66" }, r.TargetDevices.ToArray());
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void ShowNoDevicesWithUnmatched_IsNotShowAll_AndNothingInitiallyChecked()
    {
        var s = new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Ghost" } };
        Assert.False(TargetSelection.IsShowAll(s));
        Assert.All(Known, d => Assert.False(TargetSelection.IsInitiallyChecked(d, s)));
    }

    [Fact]
    public void Compute_AtLeastOneChecked_ResultNonEmptyAndShowNoDevicesFalse()
    {
        var r = TargetSelection.Compute(new List<string>(), Known, Ids(B), showAll: false);
        Assert.NotEmpty(r.TargetDevices);
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_NameTargetChecked_StaysAsName()
    {
        var r = TargetSelection.Compute(new List<string> { "Mouse" }, Known, Ids(A), showAll: false);
        Assert.Equal(new[] { "Mouse" }, r.TargetDevices.ToArray());
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_SameNameTwoDevices_UncheckOne_DropsNameAndAddsRemainingAsAddress()
    {
        var known = new[] { D(A, "Dup"), D(B, "Dup") };
        var r = TargetSelection.Compute(new List<string> { "Dup" }, known, Ids(B), showAll: false);
        Assert.Equal(new[] { "11:22:33:44:55:66" }, r.TargetDevices.ToArray());
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_NewlyChecked_AppendedAsColonAddress()
    {
        var r = TargetSelection.Compute(new List<string> { "Mouse" }, Known, Ids(A, C), showAll: false);
        Assert.Equal(new[] { "Mouse", "22:33:44:55:66:77" }, r.TargetDevices.ToArray());
    }

    [Fact]
    public void Compute_Duplicates_Whitespace_AndTrim_Normalized()
    {
        var r = TargetSelection.Compute(new List<string> { " Mouse ", "mouse", "", "   ", "MOUSE" }, Known, Ids(A), showAll: false);
        Assert.Equal(new[] { "Mouse" }, r.TargetDevices.ToArray());
    }

    [Fact]
    public void Compute_CheckedIds_CaseInsensitive()
    {
        var r = TargetSelection.Compute(null, Known, Ids("001122aabbcc"), showAll: false);
        Assert.Equal(new[] { "00:11:22:AA:BB:CC" }, r.TargetDevices.ToArray());
        Assert.False(r.ShowNoDevices);
    }

    [Fact]
    public void Compute_AddedInKnownOrder()
    {
        var r = TargetSelection.Compute(null, Known, Ids(C, A), showAll: false);
        Assert.Equal(new[] { "00:11:22:AA:BB:CC", "22:33:44:55:66:77" }, r.TargetDevices.ToArray());
    }

    [Fact]
    public void IsShowAll_ThreeStates()
    {
        Assert.True(TargetSelection.IsShowAll(new AppSettings()));
        Assert.True(TargetSelection.IsShowAll(new AppSettings { TargetDevices = null! }));
        Assert.True(TargetSelection.IsShowAll(new AppSettings { TargetDevices = new List<string> { "", "  " } }));
        Assert.False(TargetSelection.IsShowAll(new AppSettings { TargetDevices = new List<string> { "Mouse" } }));
        Assert.False(TargetSelection.IsShowAll(new AppSettings { ShowNoDevices = true }));
        Assert.False(TargetSelection.IsShowAll(new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Mouse" } }));
    }

    [Fact]
    public void IsInitiallyChecked_ShowAll_True()
    {
        Assert.All(Known, d => Assert.True(TargetSelection.IsInitiallyChecked(d, new AppSettings())));
        Assert.True(TargetSelection.IsInitiallyChecked(Known[0], new AppSettings { TargetDevices = new List<string> { " " } }));
    }

    [Fact]
    public void IsInitiallyChecked_Specified_OnlyMatches()
    {
        var s = new AppSettings { TargetDevices = new List<string> { "mouse", "22-33-44-55-66-77" } };
        Assert.True(TargetSelection.IsInitiallyChecked(Known[0], s));
        Assert.False(TargetSelection.IsInitiallyChecked(Known[1], s));
        Assert.True(TargetSelection.IsInitiallyChecked(Known[2], s));
    }

    [Fact]
    public void IsInitiallyChecked_ShowNoDevices_False()
    {
        var s = new AppSettings { ShowNoDevices = true, TargetDevices = new List<string> { "Mouse" } };
        Assert.All(Known, d => Assert.False(TargetSelection.IsInitiallyChecked(d, s)));
    }

    [Fact]
    public void GetUnmatchedTargets_ReturnsOnlyUnlisted_TrimmedInOrder()
    {
        var r = TargetSelection.GetUnmatchedTargets(new List<string> { "Mouse", " Ghost ", "", "FF:FF:FF:FF:FF:FF", B }, Known);
        Assert.Equal(new[] { "Ghost", "FF:FF:FF:FF:FF:FF" }, r.ToArray());
    }

    [Fact]
    public void GetUnmatchedTargets_Null_ReturnsEmpty()
        => Assert.Empty(TargetSelection.GetUnmatchedTargets(null, Known));

    [Theory]
    [InlineData("001122AABBCC", "00:11:22:AA:BB:CC")]
    [InlineData("001122aabbcc", "00:11:22:AA:BB:CC")]
    [InlineData("00-11-22-aa-bb-cc", "00:11:22:AA:BB:CC")]
    [InlineData("not-an-address", "not-an-address")]
    [InlineData("0011", "0011")]
    public void FormatAddress_Cases(string input, string expected)
        => Assert.Equal(expected, TargetSelection.FormatAddress(input));
}
