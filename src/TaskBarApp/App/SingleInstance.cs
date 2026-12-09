namespace TaskBarApp.App;

/// <summary>名前付き Mutex による多重起動防止。</summary>
internal sealed class SingleInstance : IDisposable
{
    private Mutex? _mutex;
    private bool _owned;

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
        _owned = true;
    }

    /// <summary>Mutex を取得できれば instance を返す。他インスタンスが保持中なら false。</summary>
    public static bool TryAcquire(string name, out SingleInstance? instance)
    {
        instance = null;
        var mutex = new Mutex(initiallyOwned: true, name, out bool createdNew);
        if (createdNew)
        {
            instance = new SingleInstance(mutex);
            return true;
        }

        try
        {
            if (mutex.WaitOne(0))
            {
                instance = new SingleInstance(mutex);
                return true;
            }
        }
        catch (AbandonedMutexException)
        {
            // 前のインスタンスが異常終了した。所有権はこちらに移っているので取得成功扱い。
            instance = new SingleInstance(mutex);
            return true;
        }

        mutex.Dispose();
        return false;
    }

    public void Dispose()
    {
        Mutex? mutex = _mutex;
        _mutex = null;
        if (mutex is null)
        {
            return;
        }

        if (_owned)
        {
            _owned = false;
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // 所有していないスレッドからの解放。無視する。
            }
        }

        mutex.Dispose();
    }
}
