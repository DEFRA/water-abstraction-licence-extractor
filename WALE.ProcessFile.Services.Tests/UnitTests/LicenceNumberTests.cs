using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Formats;

namespace WALE.ProcessFile.Services.Tests.UnitTests;

public class LicenceNumberTests
{
    [Fact]
    public void Constructor_ShouldThrowArgumentNullException_WhenDatabaseReadServiceIsNull()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => new AbstractionLicenceNumber(null!, []));
    }

    [Theory]
    [InlineData("12/34/56/78", "12345678")]
    [InlineData("AA/12/34/56", "AA123456")]
    [InlineData("01/23/45/67", "1234567")] // 0 is removed
    [InlineData("1/2/3.1/4", "12314")]
    [InlineData("1.2.3.4", "1234")]
    [InlineData("A-B_C/123", "ABC123")]
    public void NormalizeLicenceNumber_ShouldRemoveNonAlphanumericExceptZero(string input, string expected)
    {
        // Act
        var result = AbstractionLicenceNumber.NormalizeLicenceNumber(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("12/34/56/78", new[] { "12", "34", "56", "78" })]
    [InlineData("AA/12/34/56", new[] { "AA", "12", "34", "56" })]
    [InlineData("01/002/003/00", new[] { "1", "2", "3", "" })]
    [InlineData("1/2/3.1/4", new[] { "1", "2", "31", "4" })] // Has / and . -> split on / only
    [InlineData("1.2.3.4", new[] { "1", "2", "3", "4" })] // Has only . -> split on .
    [InlineData("ABC-123.DEF", new[] { "ABC", "123DEF" })] // Has - and . -> split on - only
    [InlineData("A B.C", new[] { "A", "BC" })] // Has space and . -> split on space only
    public void ExtractSegments_ShouldSplitCorrectly(string input, string[] expected)
    {
        // Act
        var result = AbstractionLicenceNumber.ExtractSegments(input);

        // Assert
        Assert.Equal(expected, result);
    }
    
    [Theory]
    [InlineData(new[] { "123", "456", "789", "101" }, new[] { "123004560789000101" }, true)]
    [InlineData(new[] { "1", "2", "3" }, new[] { "1", "2", "3" }, true)]
    [InlineData(new[] { "1", "2", "3" }, new[] { "1", "2" }, false)]
    [InlineData(new[] { "1", "2" }, new[] { "12" }, true)]
    [InlineData(new[] { "12" }, new[] { "1", "2" }, true)]
    [InlineData(new[] { "1", "2" }, new[] { "1", "3" }, false)]
    [InlineData(new[] { "123", "456" }, new[] { "1230456" }, true)]
    [InlineData(new[] { "123", "456" }, new[] { "1234560" }, false)]
    [InlineData(new[] { "123", "456" }, new[] { "12345","60" }, false)]
    [InlineData(new[] { "123", "456" }, new[] { "12","3456" }, true)]
    [InlineData(new[] { "123", "456" }, new[] { "12","300456" }, true)]
    [InlineData(new[] { "12003", "456" }, new[] { "12","300456" }, true)]
    public void SegmentsMatch_ShouldMatchCorrectly(string[] segments1, string[] segments2, bool expected)
    {
        // Act
        var result = AbstractionLicenceNumber.SegmentsMatch(segments1.ToList(), segments2.ToList());

        // Assert
        Assert.Equal(expected, result);
    }

    // Every candidate here normalises to the same index key as the NALD number, so each one
    // reaches AllChecksMatch rather than being dropped by the index lookup first.
    [Theory]
    [InlineData("NE/027/0022/043", true)]
    [InlineData("NE/0270022/043", true)]
    [InlineData("NE/0270022043", true)]
    [InlineData("NE/02700022/043", false)]
    [InlineData("NE/0/27/0022/043", false)]
    [InlineData("NE/02700/22/043", false)]
    public void GetNaldLicences_MatchesADroppedSeparatorButNotALooserNearMiss(
        string candidate,
        bool expectedToMatch)
    {
        // Arrange
        var service = ServiceFor("NE/027/0022/043");

        // Act
        var result = service.GetNaldLicences(candidate);

        // Assert
        Assert.Equal(expectedToMatch, result.Count == 1);
    }

    [Theory]
    [InlineData("12/34/56", true)]
    [InlineData("1234/56", true)]
    [InlineData("123456", true)]
    [InlineData("123/456", false)]
    [InlineData("1/2/34/56", false)]
    public void GetNaldLicences_RejectsSectionsThatStraddleANaldBoundary(
        string candidate,
        bool expectedToMatch)
    {
        // Arrange
        var service = ServiceFor("12/34/56");

        // Act
        var result = service.GetNaldLicences(candidate);

        // Assert
        Assert.Equal(expectedToMatch, result.Count == 1);
    }

    private static AbstractionLicenceNumber ServiceFor(string naldLicenceNumber)
        => new(
            [
                new NaldLicence
                {
                    Id = 1,
                    Type = LicenceType.Abstraction,
                    LicenceNumber = naldLicenceNumber,
                    RegionCode = 3,
                },
            ],
            []);
}
