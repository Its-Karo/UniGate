package ir.urmia.unigate

import ir.urmia.unigate.network.QuotaParser
import org.junit.Assert.assertEquals
import org.junit.Test

class CaptiveXmlTest {

    @Test
    fun testExtractXmlTagCData() {
        val xml = "<status><![CDATA[LIVE]]></status>"
        val status = QuotaParser.extractXmlTag(xml, "status")
        assertEquals("LIVE", status)
    }

    @Test
    fun testExtractErrorMessage() {
        val xml = "<status><![CDATA[LOGIN]]></status><message><![CDATA[Your data transfer has been exceeded]]></message>"
        val status = QuotaParser.extractXmlTag(xml, "status")
        val message = QuotaParser.extractXmlTag(xml, "message")
        assertEquals("LOGIN", status)
        assertEquals("Your data transfer has been exceeded", message)
    }

    @Test
    fun testExtractHeartbeatAck() {
        val xml = "<ack>ack</ack>"
        val ack = QuotaParser.extractXmlTag(xml, "ack")
        assertEquals("ack", ack)
    }

    @Test
    fun testExtractHeartbeatNack() {
        val xml = "<ack><![CDATA[nack]]></ack>"
        val ack = QuotaParser.extractXmlTag(xml, "ack")
        assertEquals("nack", ack)
    }
}
