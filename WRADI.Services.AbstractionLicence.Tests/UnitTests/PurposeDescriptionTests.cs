using WRADI.Core.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class PurposeDescriptionTests
{
    [Theory]
    // The page footer, which every clause on the licence also carries.
    [InlineData("Spray irrigation Licence Serial No: AN/032/0011/063", "Spray irrigation")]
    [InlineData("Spray irrigation Page 2 of 5", "Spray irrigation")]
    [InlineData("Agriculteral (other than spray irrigation) E. PERIOD(S) DURING WHICH WATER IS AUTHORISED",
        "Agriculteral (other than spray irrigation)")]
    [InlineData("Throughout the year F. LAND ON WHICH WATER IS AUTHORISED TO BE USED Shown edged red",
        "Throughout the year")]
    [InlineData("From 1 April 2030 Non-evaporative cooling", "Non-evaporative cooling")]
    [InlineData("up to and including 31 March 2031 Spray irrigation", "Spray irrigation")]
    // A point condition belonging to a clause, in each wording the corpus uses.
    [InlineData("For the point of abstraction specified in condition 2.1 Agriculture other than irrigation",
        "Agriculture other than irrigation")]
    [InlineData("From the point of abstraction specified in condition 2.1 Trickle irrigation",
        "Trickle irrigation")]
    [InlineData("From the abstraction points specified in conditions 2.5.1 to 2.5.4 Filling a reservoir",
        "Filling a reservoir")]
    public void ForeignTextIsRemoved(string description, string expected) =>
        Assert.Equal(expected, PurposeDescriptionHelper.WithoutForeignText(description));

    [Theory]
    [InlineData("From the reaches of the river upstream of the weir")]
    [InlineData("Spray irrigation")]
    [InlineData("Filling a lined amenity pond of maximum capacity not exceeding 450 cubic metres")]
    [InlineData("Transfer to storage reservoir for subsequent discharge and re-abstraction")]
    public void APurposesOwnWordingIsLeftAlone(string description) =>
        Assert.Equal(description, PurposeDescriptionHelper.WithoutForeignText(description));

    [Fact]
    public void ADescriptionThatIsNothingButForeignTextIsKept() =>
        Assert.Equal(
            "Licence Serial No: AN/032/0011/063",
            PurposeDescriptionHelper.WithoutForeignText("Licence Serial No: AN/032/0011/063"));
}
