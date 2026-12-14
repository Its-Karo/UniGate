package ir.urmia.unigate.network

import java.util.Locale
import java.util.regex.Pattern

object QuotaParser {
    private val SIZE_PATTERN = Pattern.compile(
        "([\\d.,]+)\\s*(?:&nbsp;)?\\s*(?:<label id=['\"]Language\\.(\\w+)['\"][^>]*>[^<]*</label>|(\\w+))?"
    )

    private val TD_PATTERN = Pattern.compile(
        "<td[^>]*>(.*?)</td>",
        Pattern.DOTALL
    )

    fun extractXmlTag(xml: String, tagName: String): String {
        if (xml.isBlank()) return ""
        val pattern = Pattern.compile(
            "<$tagName>\\s*(?:<!\\[CDATA\\[)?(.*?)(?:\\]\\]>)?\\s*</$tagName>",
            Pattern.DOTALL
        )
        val matcher = pattern.matcher(xml)
        return if (matcher.find()) {
            matcher.group(1)?.trim().orEmpty()
        } else {
            ""
        }
    }

    fun parseQuota(html: String): Pair<Double, Double>? {
        if (html.isBlank()) return null

        val idx = html.indexOf("Language.CycleDownloadedData")
        if (idx < 0) return null

        val endIdx = html.indexOf("</tr>", idx)
        val rowHtml = if (endIdx < 0) html.substring(idx) else html.substring(idx, endIdx)

        val matcher = TD_PATTERN.matcher(rowHtml)
        val cells = mutableListOf<String>()
        while (matcher.find()) {
            cells.add(matcher.group(1)?.trim().orEmpty())
        }

        if (cells.size < 5) return null

        val quota = parseSize(cells[0])
        var rem = parseSize(cells[4])

        if (rem.isInfinite() && !quota.isInfinite() && cells.size >= 4) {
            val total = parseSize(cells[3])
            if (!total.isInfinite() && total >= 0) {
                rem = (quota - total).coerceAtLeast(0.0)
            }
        }

        return if (quota >= 0 || quota.isInfinite()) Pair(quota, rem) else null
    }

    fun parseSize(cellContent: String): Double {
        if (cellContent.isBlank()) return Double.POSITIVE_INFINITY
        if (cellContent.contains("NAWithDot") || cellContent.contains("N.A")) return Double.POSITIVE_INFINITY

        val matcher = SIZE_PATTERN.matcher(cellContent)
        if (!matcher.find()) return Double.POSITIVE_INFINITY

        val numStr = (matcher.group(1) ?: return Double.POSITIVE_INFINITY).replace(",", "")
        val value = numStr.toDoubleOrNull() ?: return Double.POSITIVE_INFINITY

        val g2 = matcher.group(2).orEmpty()
        val g3 = matcher.group(3).orEmpty()
        val unit = (g2 + g3).uppercase(Locale.US)

        return when {
            unit.startsWith("GB") -> value * 1024.0
            unit.startsWith("TB") -> value * 1024.0 * 1024.0
            unit.startsWith("KB") -> value / 1024.0
            unit.startsWith("B") -> value / 1048576.0
            else -> value
        }
    }

    fun formatSize(mb: Double): String {
        return when {
            mb.isInfinite() -> "Unlimited"
            mb < 0 -> "?"
            mb >= 1024.0 -> String.format(Locale.US, "%.2f GB", mb / 1024.0)
            else -> String.format(Locale.US, "%.0f MB", mb)
        }
    }
}
