using UniGate.Network;
using Xunit;

namespace UniGate.Tests;

public class CaptiveXmlTests
{
    [Fact]
    public void ExtractXmlTag_CDataContent_ExtractsCleanText()
    {
        string xml = "<status><![CDATA[LIVE]]></status>";
        string status = QuotaParser.ExtractXmlTag(xml, "status");
        Assert.Equal("LIVE", status);
    }

    [Fact]
    public void ExtractXmlTag_ErrorMessage_ExtractsProperly()
    {
        string xml = "<status><![CDATA[LOGIN]]></status><message><![CDATA[Your data transfer has been exceeded]]></message>";
        string status = QuotaParser.ExtractXmlTag(xml, "status");
        string message = QuotaParser.ExtractXmlTag(xml, "message");

        Assert.Equal("LOGIN", status);
        Assert.Equal("Your data transfer has been exceeded", message);
    }

    [Fact]
    public void ExtractXmlTag_PlainTag_ExtractsValue()
    {
        string xml = "<ack>ack</ack>";
        string ack = QuotaParser.ExtractXmlTag(xml, "ack");
        Assert.Equal("ack", ack);
    }

    [Fact]
    public void ExtractXmlTag_SessionDropped_ExtractsNack()
    {
        string xml = "<ack><![CDATA[nack]]></ack>";
        string ack = QuotaParser.ExtractXmlTag(xml, "ack");
        Assert.Equal("nack", ack);
    }
}
