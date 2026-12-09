using System.Globalization;
using System.Text;
using TaskBarApp.Models;

namespace TaskBarApp.App;

/// <summary>--dump の出力テキストを組み立てる。</summary>
public static class DumpFormatter
{
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss zzz";
    private const string Separator = "  ";
    private const string DiagnosticIndent = "    ";

    public static string Format(
        IReadOnlyList<(string ProviderName, IReadOnlyList<BatteryReading> Readings, IReadOnlyList<string> Diagnostics)> results,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(results);

        CultureInfo inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("TaskBarApp --dump  取得時刻: ").AppendLine(now.ToString(TimestampFormat, inv));
        sb.Append("列: DeviceId").Append(Separator).Append("Name").Append(Separator).Append("Battery%")
            .Append(Separator).Append("Connection").Append(Separator).Append("Source").Append(Separator).AppendLine("SourceTimestamp");

        if (results.Count == 0)
        {
            sb.AppendLine();
            sb.AppendLine("(Provider なし)");
            return sb.ToString();
        }

        foreach (var (providerName, readings, diagnostics) in results)
        {
            sb.AppendLine();
            sb.Append("== ").Append(providerName).AppendLine(" ==");

            if (readings is null || readings.Count == 0)
            {
                sb.AppendLine("(デバイスなし)");
            }
            else
            {
                foreach (BatteryReading r in readings)
                {
                    string battery = r.BatteryPercent is int p ? p.ToString(inv) + "%" : "--";
                    string ts = r.SourceTimestamp is DateTimeOffset t ? t.ToString(TimestampFormat, inv) : "-";
                    sb.Append(r.DeviceId).Append(Separator)
                        .Append(r.Name).Append(Separator)
                        .Append(battery).Append(Separator)
                        .Append(r.Connection.ToString()).Append(Separator)
                        .Append(r.Source).Append(Separator)
                        .AppendLine(ts);
                }
            }

            if (diagnostics is not null && diagnostics.Count > 0)
            {
                sb.AppendLine("  診断:");
                foreach (string line in diagnostics)
                {
                    sb.Append(DiagnosticIndent).AppendLine(line);
                }
            }
        }

        return sb.ToString();
    }
}
