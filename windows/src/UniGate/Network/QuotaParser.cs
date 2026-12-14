using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace UniGate.Network;

public static class QuotaParser
{
    private static readonly Regex SizeRegex = new(@"(\d[\d.,]*)\s*(?:&nbsp;)?\s*(?:<label id=['""]Language\.(\w+)['""][^>]*>[^<]*</label>|(\w+))?", RegexOptions.Compiled);
    private static readonly Regex TdRegex = new(@"<td[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.Compiled);

    public static string ExtractXmlTag(string xml, string tagName)
    {
        if (string.IsNullOrWhiteSpace(xml)) return string.Empty;
        var m = Regex.Match(xml, "<" + tagName + @">\s*(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?\s*</" + tagName + ">", RegexOptions.Singleline);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : string.Empty;
    }

    public static bool ParseQuota(string html, out double quotaMB, out double remainingMB)
    {
        quotaMB = -1;
        remainingMB = -1;

        if (string.IsNullOrWhiteSpace(html)) return false;

        int idx = html.IndexOf("Language.CycleDownloadedData", StringComparison.Ordinal);
        if (idx < 0) return false;

        int endIdx = html.IndexOf("</tr>", idx, StringComparison.Ordinal);
        string rowHtml = endIdx < 0 ? html.Substring(idx) : html.Substring(idx, endIdx - idx);

        var cells = TdRegex.Matches(rowHtml);
        if (cells.Count < 5) return false;

        quotaMB = ParseSize(cells[0].Groups[1].Value);
        remainingMB = ParseSize(cells[4].Groups[1].Value);

        if (double.IsInfinity(remainingMB) && !double.IsInfinity(quotaMB) && cells.Count >= 4)
        {
            double total = ParseSize(cells[3].Groups[1].Value);
            if (!double.IsInfinity(total) && total >= 0)
            {
                remainingMB = Math.Max(0, quotaMB - total);
            }
        }

        return quotaMB >= 0 || double.IsInfinity(quotaMB);
    }

    public static double ParseSize(string cellContent)
    {
        if (string.IsNullOrWhiteSpace(cellContent)) return double.PositiveInfinity;
        if (cellContent.Contains("NAWithDot") || cellContent.Contains("N.A")) return double.PositiveInfinity;

        var m = SizeRegex.Match(cellContent);
        if (!m.Success) return double.PositiveInfinity;

        string numStr = m.Groups[1].Value.Replace(",", "");
        if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
        {
            return double.PositiveInfinity;
        }

        string unit = (m.Groups[2].Value + m.Groups[3].Value).ToUpperInvariant();
        if (unit.StartsWith("GB")) return val * 1024.0;
        if (unit.StartsWith("TB")) return val * 1024.0 * 1024.0;
        if (unit.StartsWith("KB")) return val / 1024.0;
        if (unit.StartsWith("B")) return val / 1048576.0;
        return val;
    }

    public static string FormatSize(double mb)
    {
        if (double.IsInfinity(mb)) return "Unlimited";
        if (mb < 0) return "?";
        return mb >= 1024 ? $"{(mb / 1024.0):0.00} GB" : $"{mb:0} MB";
    }
}
