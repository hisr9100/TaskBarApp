namespace TaskBarApp.Models;

/// <summary>デバイス変化の種類。</summary>
public enum DeviceChangeKind
{
    Added,
    Updated,
    Removed,
}

/// <summary>デバイスの追加・更新・削除を通知するイベント引数。</summary>
public sealed class DeviceChangedEventArgs : EventArgs
{
    public DeviceChangedEventArgs(string deviceId, string? name, ConnectionState connection, DeviceChangeKind kind)
    {
        DeviceId = deviceId;
        Name = name;
        Connection = connection;
        Kind = kind;
    }

    /// <summary>正規化済み BT アドレス。</summary>
    public string DeviceId { get; }

    /// <summary>表示名（不明なら null）。</summary>
    public string? Name { get; }

    public ConnectionState Connection { get; }

    public DeviceChangeKind Kind { get; }
}

/// <summary>表示対象デバイス群の状態変化を通知するイベント引数。</summary>
public sealed class DeviceStatesChangedEventArgs : EventArgs
{
    public DeviceStatesChangedEventArgs(IReadOnlyList<DeviceState> states)
    {
        States = states;
    }

    /// <summary>表示対象（フィルタ済み）の全デバイス。表示順。</summary>
    public IReadOnlyList<DeviceState> States { get; }
}
