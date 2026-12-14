using UniGate.Network;
using Xunit;

namespace UniGate.Tests;

public class QuotaParserTests
{
    private const string StandardRow =
        "<label id='Language.CycleDownloadedData'></label>&nbsp; </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 9000&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5722.15&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5.86&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 5728.01&nbsp;<label id='Language.MB'></label> </td>" +
        " <td class=\"tabletext\" width=\"15%\"> 3271.99&nbsp;<label id='Language.MB'></label> </td> </tr>";

    [Fact]
    public void ParseQuota_StandardRow_ParsesCorrectly()
    {
        bool success = QuotaParser.ParseQuota(StandardRow, out double quota, out double rem);

        Assert.True(success);
        Assert.Equal(9000, quota);
        Assert.Equal(3271.99, rem);
    }

    [Fact]
    public void ParseQuota_GbUnit_ConvertsToMb()
    {
        string gbRow = StandardRow.Replace("3271.99&nbsp;<label id='Language.MB'>", "2.5&nbsp;<label id='Language.GB'>");
        bool success = QuotaParser.ParseQuota(gbRow, out double quota, out double rem);

        Assert.True(success);
        Assert.Equal(2.5 * 1024.0, rem);
    }

    [Fact]
    public void ParseQuota_UnlimitedIndicator_ReturnsPositiveInfinity()
    {
        string unlimitedRow = StandardRow.Replace("9000&nbsp;<label id='Language.MB'>", "<label id='Language.NAWithDot'></label>");
        bool success = QuotaParser.ParseQuota(unlimitedRow, out double quota, out double rem);

        Assert.True(success);
        Assert.True(double.IsPositiveInfinity(quota));
    }

    [Fact]
    public void ParseQuota_InvalidHtml_ReturnsFalse()
    {
        bool success = QuotaParser.ParseQuota("<html><body>Login Page</body></html>", out double quota, out double rem);

        Assert.False(success);
        Assert.Equal(-1, quota);
        Assert.Equal(-1, rem);
    }

    [Theory]
    [InlineData("100 MB", 100.0)]
    [InlineData("1 GB", 1024.0)]
    [InlineData("1024 KB", 1.0)]
    [InlineData("1048576 B", 1.0)]
    public void ParseSize_VariousUnits_CalculatesCorrectMb(string input, double expectedMb)
    {
        double actual = QuotaParser.ParseSize(input);
        Assert.Equal(expectedMb, actual, 2);
    }
}
