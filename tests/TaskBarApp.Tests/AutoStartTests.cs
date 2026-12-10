using System.Runtime.ExceptionServices;
using TaskBarApp.App;
using TaskBarApp.Models;
using TaskBarApp.Settings;
using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class AutoStartTests
{
    private const string Exe = @"C:\Program Files\TaskBarApp\TaskBarApp.exe";

    private sealed class FakeRunKey : IRunKeyStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int Writes { get; private set; }

        public string? Get(string name) => Values.TryGetValue(name, out string? v) ? v : null;

        public void Set(string name, string value)
        {
            Values[name] = value;
            Writes++;
        }

        public void Delete(string name)
        {
            Values.Remove(name);
            Writes++;
        }
    }

    [Fact]
    public void BuildCommand_QuotesPath()
    {
        Assert.Equal("\"" + Exe + "\"", AutoStart.BuildCommand(Exe));
        Assert.Equal("\"" + Exe + "\"", AutoStart.BuildCommand("\"" + Exe + "\""));
    }

    [Fact]
    public void Sync_Enabled_RegistersCurrentExe()
    {
        var key = new FakeRunKey();
        Assert.True(AutoStart.Sync(true, Exe, key));
        Assert.Equal("\"" + Exe + "\"", key.Get(AutoStart.ValueName));
    }

    [Fact]
    public void Sync_Enabled_SameValue_DoesNotWrite()
    {
        var key = new FakeRunKey();
        key.Values[AutoStart.ValueName] = "\"" + Exe + "\"";
        Assert.False(AutoStart.Sync(true, Exe, key));
        Assert.Equal(0, key.Writes);
    }

    [Fact]
    public void Sync_Enabled_OtherPath_IsReplaced()
    {
        var key = new FakeRunKey();
        key.Values[AutoStart.ValueName] = "\"C:\\old\\TaskBarApp.exe\"";
        Assert.True(AutoStart.Sync(true, Exe, key));
        Assert.Equal("\"" + Exe + "\"", key.Get(AutoStart.ValueName));
    }

    [Fact]
    public void Sync_Disabled_RemovesValue()
    {
        var key = new FakeRunKey();
        key.Values[AutoStart.ValueName] = "\"" + Exe + "\"";
        Assert.True(AutoStart.Sync(false, Exe, key));
        Assert.Null(key.Get(AutoStart.ValueName));
    }

    [Fact]
    public void Sync_Disabled_NothingRegistered_DoesNotWrite()
    {
        var key = new FakeRunKey();
        Assert.False(AutoStart.Sync(false, Exe, key));
        Assert.Equal(0, key.Writes);
    }

    [Fact]
    public void Sync_Enabled_NoExePath_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => AutoStart.Sync(true, null, new FakeRunKey()));
    }

    [Theory]
    [InlineData(@"C:\Apps\TaskBarApp.exe", true)]
    [InlineData("\"C:\\Apps\\taskbarapp.EXE\"", true)]
    [InlineData(@"C:\x\testhost.exe", false)]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void IsAppExecutable_OnlyTaskBarAppExe(string? path, bool expected)
    {
        Assert.Equal(expected, AutoStart.IsAppExecutable(path));
    }

    [Fact]
    public void Settings_DefaultIsEnabled_AndNormalizeCopies()
    {
        Assert.True(new AppSettings().StartWithWindows);
        Assert.False(SettingsStore.Normalize(new AppSettings { StartWithWindows = false }).StartWithWindows);
        Assert.True(SettingsStore.Normalize(new AppSettings { StartWithWindows = true }).StartWithWindows);
    }

    [Fact]
    public void Settings_MissingInJson_DefaultsToEnabled()
    {
        string path = Path.Combine(Path.GetTempPath(), "TaskBarAppTests", Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            File.WriteAllText(path, "{\"LowBatteryThreshold\": 15}");
            Assert.True(new SettingsStore(path).LoadOrCreate().StartWithWindows);

            File.WriteAllText(path, "{\"StartWithWindows\": false}");
            Assert.False(new SettingsStore(path).LoadOrCreate().StartWithWindows);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SettingsForm_Checkbox_ReflectsAndWritesSetting(bool initial)
    {
        RunSta(() =>
        {
            using var form = new SettingsForm(new AppSettings { StartWithWindows = initial }, new List<DeviceState>(), _ => true);
            Assert.Equal(initial, form.StartWithWindowsCheck.Checked);
            Assert.Equal(initial, form.BuildResult().StartWithWindows);

            form.StartWithWindowsCheck.Checked = !initial;
            Assert.Equal(!initial, form.BuildResult().StartWithWindows);
        });
    }

    private static void RunSta(Action action)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }
}
