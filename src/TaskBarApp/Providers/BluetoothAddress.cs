using System.Globalization;
using System.Text.RegularExpressions;

namespace TaskBarApp.Providers;

/// <summary>
/// BT アドレスの正規化ユーティリティ。正規形は「区切りなし大文字 12 桁 hex」（例 "001122AABBCC"）。
/// </summary>
public static class BluetoothAddress
{
    private static readonly Regex GuidPattern = new(@"\{[^}]*\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AddressTokenPattern = new(
        @"(?<![0-9A-Fa-f])[0-9A-Fa-f]{12}(?![0-9A-Fa-f])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// "00:11:22:aa:bb:cc" / "001122AABBCC" / "00-11-22-aa-bb-cc" を "001122AABBCC" に正規化する。
    /// 区切り（':' '-'）を除いて 12 桁 hex でなければ false。
    /// </summary>
    public static bool TryNormalize(string? text, out string address)
    {
        address = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        Span<char> buffer = stackalloc char[12];
        int count = 0;
        foreach (char c in text.Trim())
        {
            if (c == ':' || c == '-')
            {
                continue;
            }

            if (!Uri.IsHexDigit(c) || count >= buffer.Length)
            {
                return false;
            }

            buffer[count++] = char.ToUpperInvariant(c);
        }

        if (count != buffer.Length)
        {
            return false;
        }

        address = new string(buffer);
        return true;
    }

    /// <summary>ulong の BT アドレスを正規形にする。</summary>
    public static string FromUInt64(ulong value) => value.ToString("X12", CultureInfo.InvariantCulture);

    /// <summary>
    /// PnP インスタンス ID から 12 桁 hex トークンを全部抽出する（大文字・重複なし・出現順）。
    /// GUID（{...}）内の 12 桁（例 00805F9B34FB）は誤検出しないよう先に除去する。
    /// </summary>
    public static IReadOnlyList<string> ExtractFromInstanceId(string instanceId)
    {
        if (string.IsNullOrEmpty(instanceId))
        {
            return Array.Empty<string>();
        }

        string stripped = GuidPattern.Replace(instanceId, " ");
        var result = new List<string>();
        foreach (Match match in AddressTokenPattern.Matches(stripped))
        {
            string token = match.Value.ToUpperInvariant();
            if (!result.Contains(token, StringComparer.Ordinal))
            {
                result.Add(token);
            }
        }

        return result;
    }

    /// <summary>インスタンス ID がそのアドレス（区切り有無・大小問わず）を含むか。</summary>
    public static bool InstanceIdContains(string instanceId, string address)
    {
        if (!TryNormalize(address, out string normalized))
        {
            return false;
        }

        return ExtractFromInstanceId(instanceId).Contains(normalized, StringComparer.Ordinal);
    }
}
