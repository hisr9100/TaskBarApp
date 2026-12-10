using System.Windows.Forms;
using TaskBarApp.UI;

namespace TaskBarApp.Tests;

public class TrayMenuTests
{
    [Fact]
    public void CreateMenu_HasTitleSettingsExitOnly()
    {
        using ContextMenuStrip menu = TrayIconManager.CreateMenu(() => { }, () => { });

        var items = menu.Items.Cast<ToolStripItem>().Where(i => i is not ToolStripSeparator).ToList();

        Assert.Equal(new[] { $"TaskBarApp v{AppVersion.Display}", "設定", "終了" }, items.Select(i => i.Text));
        Assert.False(items[0].Enabled);
        Assert.True(items[1].Enabled);
        Assert.True(items[2].Enabled);
        Assert.DoesNotContain(menu.Items.Cast<ToolStripItem>(), i => i.Text == "今すぐ更新");
    }

    [Fact]
    public void CreateMenu_ClicksInvokeCallbacks()
    {
        int settings = 0, exit = 0;
        using ContextMenuStrip menu = TrayIconManager.CreateMenu(() => settings++, () => exit++);

        menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "設定").PerformClick();
        menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "終了").PerformClick();

        Assert.Equal(1, settings);
        Assert.Equal(1, exit);
    }

    [Theory]
    [InlineData(MouseButtons.Left, true)]
    [InlineData(MouseButtons.Right, false)]
    [InlineData(MouseButtons.Middle, false)]
    public void LeftClickOnly_OpensSettings(MouseButtons button, bool expected)
    {
        Assert.Equal(expected, TrayIconManager.ShouldOpenSettingsOnClick(button));
    }
}
