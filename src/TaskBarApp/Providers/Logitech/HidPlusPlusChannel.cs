using System.Threading.Channels;

namespace TaskBarApp.Providers.Logitech;

/// <summary>HID++ 要求 1 件の結果。</summary>
internal readonly record struct HidppResult(HidppReplyKind Kind, byte[] Parameters, byte ErrorCode)
{
    public bool IsSuccess => Kind == HidppReplyKind.Match;

    public bool TimedOut => Kind == HidppReplyKind.None;

    public static HidppResult Timeout { get; } = new(HidppReplyKind.None, Array.Empty<byte>(), 0);
}

/// <summary>
/// 1 つの物理 HID インターフェイス（短形式・長形式コレクションの組）での HID++ 送受信。
/// G HUB など他アプリも同じコレクションを使うため、ソフトウェア ID と機能・関数の一致で自分宛ての応答だけを拾う。
/// 要求は同時に 1 件ずつ送る（呼び出し側で直列化する）。
/// </summary>
internal sealed class HidPlusPlusChannel : IDisposable
{
    /// <summary>このアプリが使うソフトウェア ID（1〜15）。</summary>
    public const byte SoftwareId = 0x0B;

    private readonly FileStream? _short;
    private readonly FileStream? _long;
    private readonly int _shortInputLength;
    private readonly int _longInputLength;
    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _pumpCts = new();
    private bool _disposed;

    public HidPlusPlusChannel(FileStream? shortStream, int shortInputLength, FileStream? longStream, int longInputLength)
    {
        if (shortStream is null && longStream is null)
        {
            throw new ArgumentException("短形式・長形式のどちらかのコレクションが必要です。");
        }

        _short = shortStream;
        _long = longStream;
        _shortInputLength = Math.Max(shortInputLength, HidPlusPlus.ShortReportLength);
        _longInputLength = Math.Max(longInputLength, HidPlusPlus.LongReportLength);

        if (_short is not null)
        {
            _ = PumpAsync(_short, _shortInputLength, _pumpCts.Token);
        }

        if (_long is not null)
        {
            _ = PumpAsync(_long, _longInputLength, _pumpCts.Token);
        }
    }

    /// <summary>要求を送り、応答・エラー応答・タイムアウトのいずれかを返す。</summary>
    public async Task<HidppResult> RequestAsync(byte deviceIndex, byte featureIndex, byte function, ReadOnlyMemory<byte> parameters, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // 以前の要求の遅れた応答や他アプリの通信を捨てる。
        while (_incoming.Reader.TryRead(out _))
        {
        }

        bool useShort = _short is not null && parameters.Length <= HidPlusPlus.ShortReportLength - 4;
        FileStream stream = useShort ? _short! : _long!;
        int length = useShort ? HidPlusPlus.ShortReportLength : HidPlusPlus.LongReportLength;
        byte[] request = HidPlusPlus.BuildRequest(length, deviceIndex, featureIndex, function, SoftwareId, parameters.Span);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        try
        {
            await stream.WriteAsync(request, timeoutCts.Token).ConfigureAwait(false);

            while (true)
            {
                byte[] report = await _incoming.Reader.ReadAsync(timeoutCts.Token).ConfigureAwait(false);
                HidppReplyKind kind = HidPlusPlus.ClassifyReply(report, deviceIndex, featureIndex, function, SoftwareId, out byte error);
                switch (kind)
                {
                    case HidppReplyKind.Match:
                        return new HidppResult(kind, HidPlusPlus.GetParameters(report), 0);
                    case HidppReplyKind.Error:
                        return new HidppResult(kind, Array.Empty<byte>(), error);
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HidppResult.Timeout;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pumpCts.Cancel();
        _short?.Dispose();
        _long?.Dispose();
        _incoming.Writer.TryComplete();
        _pumpCts.Dispose();
    }

    private async Task PumpAsync(FileStream stream, int inputLength, CancellationToken token)
    {
        var buffer = new byte[inputLength];
        while (!token.IsCancellationRequested)
        {
            int read;
            try
            {
                read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
            }
            catch
            {
                // 破棄・デバイス取り外し・キャンセル。
                return;
            }

            if (read <= 0)
            {
                return;
            }

            _incoming.Writer.TryWrite(buffer.AsSpan(0, read).ToArray());
        }
    }
}
