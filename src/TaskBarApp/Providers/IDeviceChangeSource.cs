using TaskBarApp.Models;

namespace TaskBarApp.Providers;

/// <summary>デバイスの追加・更新・削除を監視する。</summary>
public interface IDeviceChangeSource : IDisposable
{
    /// <summary>スレッドプールから発火する。</summary>
    event EventHandler<DeviceChangedEventArgs>? DeviceChanged;

    void Start();

    void Stop();
}
