using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TaskBarApp.App;

/// <summary>WinExe から親プロセスのコンソールへ出力するための補助。</summary>
internal static class ConsoleAttach
{
    private const uint ATTACH_PARENT_PROCESS = unchecked((uint)-1);
    private const int STD_OUTPUT_HANDLE = -11;
    private const uint FILE_TYPE_DISK = 0x0001;
    private const uint FILE_TYPE_PIPE = 0x0003;
    private const uint CP_UTF8 = 65001;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern uint GetConsoleOutputCP();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll")]
    private static extern uint GetFileType(IntPtr hFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    /// <summary>
    /// 標準出力がリダイレクト（パイプ / ファイル）されていればそのまま使う。
    /// されていなければ親のコンソールへアタッチし、Console.Out / Console.Error をそのコンソールへ向ける。
    /// </summary>
    /// <returns>Console への出力が届く見込みがあれば true。</returns>
    public static bool TryAttachParent()
    {
        try
        {
            // Console.IsOutputRedirected は「文字デバイス以外」を一律リダイレクト扱いにするため、
            // 継承されていない無効なハンドル（dotnet run から WinExe を起動した場合など。GetFileType=UNKNOWN）でも true になる。
            // そのため実際にパイプかファイルかで判定する。
            if (IsStdOutPipeOrFile())
            {
                UseParentConsoleEncodingForRedirectedOutput();
                return true;
            }

            if (!AttachConsole(ATTACH_PARENT_PROCESS))
            {
                return false;
            }

            // WinExe の標準ハンドルは AttachConsole 後も更新されないことがあるため、CONOUT$ を直接開く。
            SafeFileHandle conout = CreateFileW("CONOUT$", GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (conout.IsInvalid)
            {
                conout.Dispose();
                return false;
            }

            Encoding encoding = GetConsoleOutputCP() == CP_UTF8
                ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                : Console.OutputEncoding;
            var writer = new StreamWriter(new FileStream(conout, FileAccess.Write), encoding) { AutoFlush = true };
            Console.SetOut(writer);
            Console.SetError(writer);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsStdOutPipeOrFile()
    {
        IntPtr h = GetStdHandle(STD_OUTPUT_HANDLE);
        if (h == IntPtr.Zero || h == new IntPtr(-1))
        {
            return false;
        }

        uint type = GetFileType(h);
        return type == FILE_TYPE_DISK || type == FILE_TYPE_PIPE;
    }

    /// <summary>
    /// WinExe はコンソールを持たないため、リダイレクト時の Console.Out は ANSI コードページ（日本語環境では 932）で書く。
    /// 親のコンソールが UTF-8（chcp 65001 等）だと PowerShell 側で文字化けするので、親のコンソールのコードページを
    /// 一時的なアタッチで調べ、UTF-8 なら UTF-8（BOM なし）で書き直す。標準出力のハンドル（パイプ）はそのまま使う。
    /// </summary>
    private static void UseParentConsoleEncodingForRedirectedOutput()
    {
        uint cp = 0;
        if (AttachConsole(ATTACH_PARENT_PROCESS))
        {
            cp = GetConsoleOutputCP();
            FreeConsole();
        }

        if (cp == CP_UTF8)
        {
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true });
        }
    }
}
