package ir.urmia.unigate

import ir.urmia.unigate.network.QuotaParser
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class QuotaParserTest {

    private val standardRow =
        "<label id='Language.CycleDownloadedData'></label>&nbsp; </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 9000&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5722.15&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5.86&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5728.01&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 3271.99&nbsp;<label id='Language.MB'></label> </td> </tr>"

    @Test
    fun testParseQuotaStandardRow() {
        val result = QuotaParser.parseQuota(standardRow)
        assertNotNull(result)
        assertEquals(9000.0, result!!.first, 0.001)
        assertEquals(3271.99, result.second, 0.001)
    }

    @Test
    fun testParseQuotaGbUnit() {
        val gbRow = standardRow.replace("3271.99&nbsp;<label id='Language.MB'>", "1.5&nbsp;<label id='Language.GB'>")
        val result = QuotaParser.parseQuota(gbRow)
        assertNotNull(result)
        assertEquals(1536.0, result!!.second, 0.001)
    }

    @Test
    fun testParseQuotaUnlimited() {
        val unlimitedRow = standardRow.replace("9000&nbsp;<label id='Language.MB'>", "<label id='Language.NAWithDot'></label>")
        val result = QuotaParser.parseQuota(unlimitedRow)
        assertNotNull(result)
        assertTrue(result!!.first.isInfinite())
    }

    @Test
    fun testParseInvalidHtml() {
        val result = QuotaParser.parseQuota("<html>Login Page</html>")
        assertNull(result)
    }

    @Test
    fun testParseSizeUnits() {
        assertEquals(1024.0, QuotaParser.parseSize("1 GB"), 0.01)
        assertEquals(1.0, QuotaParser.parseSize("1024 KB"), 0.01)
        assertEquals(1.0, QuotaParser.parseSize("1048576 B"), 0.01)
        assertEquals(500.0, QuotaParser.parseSize("500 MB"), 0.01)
        assertTrue(QuotaParser.parseSize("<label id='Language.NAWithDot'></label>").isInfinite())
    }

    @Test
    fun testFormatSize() {
        assertEquals("Unlimited", QuotaParser.formatSize(Double.POSITIVE_INFINITY))
        assertEquals("2.00 GB", QuotaParser.formatSize(2048.0))
        assertEquals("500 MB", QuotaParser.formatSize(500.0))
    }
}
