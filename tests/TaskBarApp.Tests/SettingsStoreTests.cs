using TaskBarApp.Settings;

namespace TaskBarApp.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "TaskBarAppTests_" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose()
    {
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    private AppSettings LoadFrom(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);
        return new SettingsStore(FilePath).LoadOrCreate();
    }

    [Fact]
    public void LoadOrCreate_NoFile_CreatesFileWithDefaults()
    {
        var s = new SettingsStore(FilePath).LoadOrCreate();
        Assert.True(File.Exists(FilePath));
        Assert.Empty(s.TargetDevices);
        Assert.Equal(AppSettings.DefaultLowBatteryThreshold, s.LowBatteryThreshold);
        Assert.Equal(AppSettings.DefaultRefreshIntervalSeconds, s.RefreshIntervalSeconds);
        Assert.True(s.EnableGattFallback);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings
        {
            TargetDevices = new List<string> { "00:11:22:AA:BB:CC", "Mouse" },
            LowBatteryThreshold = 33,
            RefreshIntervalSeconds = 120,
            EnableGattFallback = false,
        });
        var s = new SettingsStore(FilePath).LoadOrCreate();
        Assert.Equal(new[] { "00:11:22:AA:BB:CC", "Mouse" }, s.TargetDevices.ToArray());
        Assert.Equal(33, s.LowBatteryThreshold);
        Assert.Equal(120, s.RefreshIntervalSeconds);
        Assert.False(s.EnableGattFallback);
    }

    [Fact]
    public void LoadOrCreate_BrokenJson_ReturnsDefaultsAndLeavesFileUnchanged()
    {
        const string broken = "{ this is not json";
        var s = LoadFrom(broken);
        Assert.Equal(AppSettings.DefaultLowBatteryThreshold, s.LowBatteryThreshold);
        Assert.Empty(s.TargetDevices);
        Assert.Equal(broken, File.ReadAllText(FilePath));
    }

    [Theory]
    [InlineData(150, 100)]
    [InlineData(-5, 0)]
    [InlineData(50, 50)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    public void Threshold_IsClamped(int input, int expected)
    {
        var s = LoadFrom($"{{\"LowBatteryThreshold\": {input}}}");
        Assert.Equal(expected, s.LowBatteryThreshold);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(0, 10)]
    [InlineData(10, 10)]
    [InlineData(300, 300)]
    public void RefreshInterval_HasMinimum(int input, int expected)
    {
        var s = LoadFrom($"{{\"RefreshIntervalSeconds\": {input}}}");
        Assert.Equal(expected, s.RefreshIntervalSeconds);
    }

    [Fact]
    public void TargetDevices_NullAndBlankElementsRemoved()
    {
        var s = LoadFrom("{\"TargetDevices\": [\"A\", null, \"\", \"   \", \"B\"]}");
        Assert.Equal(new[] { "A", "B" }, s.TargetDevices.ToArray());
    }

    [Fact]
    public void TargetDevices_NullBecomesEmptyList()
    {
        var s = LoadFrom("{\"TargetDevices\": null}");
        Assert.NotNull(s.TargetDevices);
        Assert.Empty(s.TargetDevices);
    }

    [Fact]
    public void Normalize_NullTargetDevices_BecomesEmpty()
    {
        var input = new AppSettings { TargetDevices = null! };
        Assert.Empty(SettingsStore.Normalize(input).TargetDevices);
    }

    [Fact]
    public void UnknownProperties_AreIgnored()
    {
        var s = LoadFrom("{\"Unknown\": 1, \"Nested\": {\"x\": [1,2]}, \"LowBatteryThreshold\": 15}");
        Assert.Equal(15, s.LowBatteryThreshold);
    }

    [Fact]
    public void CommentsAndTrailingCommas_AreAllowed()
    {
        var s = LoadFrom("// c\n{\n /* block */ \"LowBatteryThreshold\": 12, // x\n \"TargetDevices\": [\"A\",],\n}");
        Assert.Equal(12, s.LowBatteryThreshold);
        Assert.Equal(new[] { "A" }, s.TargetDevices.ToArray());
    }

    [Theory]
    [InlineData(10_000_000, 86400)]
    [InlineData(86400, 86400)]
    [InlineData(86401, 86400)]
    [InlineData(1, 10)]
    public void Normalize_RefreshInterval_IsClampedToRange(int input, int expected)
    {
        var s = SettingsStore.Normalize(new AppSettings { RefreshIntervalSeconds = input });
        Assert.Equal(expected, s.RefreshIntervalSeconds);
    }

    [Fact]
    public void SaveThenLoad_ShowNoDevices_RoundTrips()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new AppSettings { ShowNoDevices = true });
        Assert.True(new SettingsStore(FilePath).LoadOrCreate().ShowNoDevices);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"TargetDevices\": []}")]
    [InlineData("{\"TargetDevices\": null}")]
    public void Load_MissingOrEmptyKeys_ShowNoDevicesFalse_TargetsEmpty(string json)
    {
        var s = LoadFrom(json);
        Assert.False(s.ShowNoDevices);
        Assert.Empty(s.TargetDevices);
    }

    [Fact]
    public void Normalize_CopiesShowNoDevices()
    {
        Assert.True(SettingsStore.Normalize(new AppSettings { ShowNoDevices = true }).ShowNoDevices);
        Assert.False(SettingsStore.Normalize(new AppSettings { ShowNoDevices = false }).ShowNoDevices);
    }

    [Fact]
    public void Load_MissingNotifyLowBatteryKey_DefaultsToFalse()
    {
        Assert.False(LoadFrom("{\"LowBatteryThreshold\": 15}").NotifyLowBattery);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveThenLoad_NotifyLowBattery_RoundTrips(bool value)
    {
        new SettingsStore(FilePath).Save(new AppSettings { NotifyLowBattery = value });
        Assert.Equal(value, new SettingsStore(FilePath).LoadOrCreate().NotifyLowBattery);
    }

    [Fact]
    public void Normalize_CopiesNotifyLowBattery()
    {
        Assert.False(SettingsStore.Normalize(new AppSettings { NotifyLowBattery = false }).NotifyLowBattery);
        Assert.True(SettingsStore.Normalize(new AppSettings { NotifyLowBattery = true }).NotifyLowBattery);
    }

    [Fact]
    public void Save_WritesShowNoDevicesRightAfterTargetDevices()
    {
        new SettingsStore(FilePath).Save(new AppSettings { ShowNoDevices = true });
        string text = File.ReadAllText(FilePath);
        int t = text.IndexOf("TargetDevices", StringComparison.Ordinal);
        int n = text.IndexOf("ShowNoDevices", StringComparison.Ordinal);
        int l = text.IndexOf("LowBatteryThreshold", StringComparison.Ordinal);
        Assert.True(t >= 0 && t < n && n < l);
    }
}
