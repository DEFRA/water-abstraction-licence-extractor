using Meziantou.Xunit;
using WALE.ProcessFile.Core.Helpers;

namespace WALE.ProcessFile.Services.Tests.IntegrationTests;

[EnableParallelization]
public class FormattingHelperTests
{
    [Fact]
    public void WhenX_Y_ThenX()
    {
        var actual = FormattingHelper.FormatLicenceNumber("1/22/03/131/1", 3);
        Assert.Equal("1/22/03/131/1", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX2()
    {
        var actual = FormattingHelper.FormatLicenceNumber("12100073R01", 3);
        Assert.Equal("1/21/00/073/R01", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX3()
    {
        var actual = FormattingHelper.FormatLicenceNumber("22632295A", 3);
        Assert.Equal("2/26/32/295A", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX4()
    {
        var actual = FormattingHelper.FormatLicenceNumber("NE0220000001R01", 3);
        Assert.Equal("NE/022/0000/001/R01", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX5()
    {
        var actual = FormattingHelper.FormatLicenceNumber("NE0240005014", 3);
        Assert.Equal("NE/024/0005/014", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX6()
    {
        var actual = FormattingHelper.FormatLicenceNumber("22708119", 3);
        Assert.Equal("2/27/08/119", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX7()
    {
        var actual = FormattingHelper.FormatLicenceNumber("2/27/09/25", 3);
        Assert.Equal("2/27/09/025", actual);
    }
    
    [Fact]
    public void WhenX_Y_ThenX8()
    {
        var actual = FormattingHelper.FormatLicenceNumber("1/22/2/87", 3);
        Assert.Equal("1/22/02/087", actual);
    }

    /// Every case is a real NALD licence number, so formatting one must return it unchanged.
    /// The last three are the shapes that never broke, kept as controls.
    [Theory]
    [InlineData("13/43/021/G/018", 13)]
    [InlineData("15/47/008/G/042", 5)]
    [InlineData("18/54/22/0179/1/R01", 2)]
    [InlineData("08/37/54/0061/R01", 8)]
    [InlineData("9/40/04/0496/CA", 6)]
    [InlineData("03/28/08/0214", 2)]
    [InlineData("2/27/22/265", 3)]
    [InlineData("NE/027/0022/043", 3)]
    public void FormatLicenceNumber_LeavesARealNaldNumberUnchanged(string licenceNumber, int regionCode)
    {
        var actual = FormattingHelper.FormatLicenceNumber(licenceNumber, regionCode);

        Assert.Equal(licenceNumber, actual);
    }

    /// Known gap, not desired behaviour: 24/67/7/0236/R01 is in NALD and the padded form is not.
    /// Deciding whether to pad needs the NALD index, which this helper deliberately cannot reach.
    [Fact]
    public void FormatLicenceNumber_StillPadsAThirdSegmentIntoANumberNaldDoesNotHold()
    {
        var actual = FormattingHelper.FormatLicenceNumber("24/67/7/0236/R01", 8);

        Assert.Equal("24/67/07/0236/R01", actual);
    }

    /// Known gap, not desired behaviour: re-segmenting an unseparated number still assumes a
    /// single-digit region, so every two-digit region comes out wrong. 2839070049 is 28/39/07/0049.
    [Fact]
    public void NoneSeperatedToNaldLicenceNumber_StillMisSegmentsATwoDigitRegion()
    {
        var actual = FormattingHelper.NoneSeperatedToNaldLicenceNumber("2839070049", 28);

        Assert.Equal("2/83/90/700/49", actual);
    }
}
