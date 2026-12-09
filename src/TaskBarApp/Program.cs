using TaskBarApp.App;
using TaskBarApp.Diagnostics;

namespace TaskBarApp;

internal static class Program
{
    private const string MutexName = "Local\\TaskBarApp-6F1B2C4E-8A3D-4E57-9C21-3B7D5A0E9F14";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--dump", StringComparison.OrdinalIgnoreCase)))
        {
            return DumpMode.Run();
        }

        if (!SingleInstance.TryAcquire(MutexName, out SingleInstance? instance) || instance is null)
        {
            // 既に常駐中。
            return 0;
        }

        using (instance)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            ApplicationConfiguration.Initialize();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

            try
            {
                Application.Run(new TrayApplicationContext());
            }
            catch (Exception ex)
            {
                AppLog.Error("起動または実行中に致命的なエラーが発生しました。", ex);
                return 1;
            }
        }

        return 0;
    }

    private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
    {
        AppLog.Error("UI スレッドで未処理例外が発生しました。終了します。", e.Exception);
        Application.Exit();
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        AppLog.Error($"未処理例外が発生しました (IsTerminating={e.IsTerminating})。", e.ExceptionObject as Exception);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        AppLog.Warn("未監視のタスク例外が発生しました。", e.Exception);
        e.SetObserved();
    }
}
