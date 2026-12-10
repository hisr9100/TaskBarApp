using System.Text;
using TaskBarApp.Diagnostics;
using TaskBarApp.Models;
using TaskBarApp.Providers;

namespace TaskBarApp.App;

/// <summary>--dump: 各 Provider の取得結果と診断情報をコンソールと dump.txt に出力する。</summary>
internal static class DumpMode
{
    private const string DumpFileName = "dump.txt";
    private static readonly TimeSpan OverallTimeout = TimeSpan.FromSeconds(30);

    /// <returns>成功 0、致命的例外 1。</returns>
    public static int Run()
    {
        bool consoleOk = ConsoleAttach.TryAttachParent();
        AppLog.Info($"--dump を開始しました (ConsoleOutput={consoleOk}).");

        try
        {
            // STA のメインスレッドで WinRT 非同期を同期待ちしないよう、スレッドプールで実行する。
            string text = Task.Run(CollectAsync).GetAwaiter().GetResult();
            string dumpPath = Path.Combine(AppLog.LogDirectory, DumpFileName);

            string? writeError = null;
            try
            {
                Directory.CreateDirectory(AppLog.LogDirectory);
                File.WriteAllText(dumpPath, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            }
            catch (Exception ex)
            {
                writeError = ex.Message;
                AppLog.Warn($"dump.txt の書き込みに失敗しました: {dumpPath}", ex);
            }

            Console.Write(text);
            Console.WriteLine();
            Console.WriteLine(writeError is null
                ? $"dump.txt: {dumpPath}"
                : $"dump.txt の書き込みに失敗しました: {dumpPath} ({writeError})");
            Console.Out.Flush();
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("--dump で致命的なエラーが発生しました。", ex);
            try
            {
                Console.Error.WriteLine($"--dump に失敗しました: {ex}");
                Console.Out.Flush();
            }
            catch
            {
                // 出力先が無い場合は無視する。
            }

            return 1;
        }
    }

    private static async Task<string> CollectAsync()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(OverallTimeout);

        IBatteryProvider[] providers = { new PnpBatteryProvider(), new GattBatteryProvider(), new LogitechBatteryProvider() };
        var results = new List<(string ProviderName, IReadOnlyList<BatteryReading> Readings, IReadOnlyList<string> Diagnostics)>();

        foreach (IBatteryProvider provider in providers)
        {
            IReadOnlyList<BatteryReading> readings = Array.Empty<BatteryReading>();
            var diagnostics = new List<string>();

            try
            {
                readings = await provider.GetBatteryLevelsAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                diagnostics.Add($"ERROR: タイムアウト（全体 {OverallTimeout.TotalSeconds:0} 秒）でキャンセルされました。");
            }
            catch (Exception ex)
            {
                diagnostics.Add($"ERROR: {ex.GetType().Name}: {ex.Message}");
                AppLog.Warn($"--dump: {provider.Name} の取得で例外が発生しました。", ex);
            }

            if (provider is IDiagnosticSource diag)
            {
                try
                {
                    diagnostics.AddRange(diag.GetDiagnosticLines());
                }
                catch (Exception ex)
                {
                    diagnostics.Add($"ERROR: 診断情報の取得に失敗しました: {ex.GetType().Name}: {ex.Message}");
                }
            }

            results.Add((provider.Name, readings, diagnostics));
        }

        return DumpFormatter.Format(results, DateTimeOffset.Now);
    }
}
