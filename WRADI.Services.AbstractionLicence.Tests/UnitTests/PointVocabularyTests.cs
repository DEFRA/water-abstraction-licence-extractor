using WRADI.DocumentType.AbstractionLicence.Configuration;
using WRADI.DocumentType.AbstractionLicence.Converters;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

/// <summary>
/// Two ways a licence loses a point: the spaced form of a condition number matching ahead of the
/// plain one, which cost NE/027/0024/056 its 2.2, and two points declared under one number, which
/// cost 2/27/24/496/R01 its Point B.
/// </summary>
public class PointVocabularyTests
{
    private static int IndexOf(string text) =>
        AbstractionLicenceLabelConfiguration.GetPointNumberPossibilities()
            .FindIndex(possibility => possibility.Text == text);

    [Fact]
    public void ThePlainConditionNumberIsTriedBeforeTheSpacedOne()
    {
        Assert.InRange(IndexOf("2.2"), 0, IndexOf("2. 2") - 1);
    }

    [Fact]
    public void TheSpacedFormIsStillOffered()
    {
        Assert.True(IndexOf("2. 2") >= 0);
    }

    [Fact]
    public void ASubNumberIsTriedBeforeTheNumberItExtends()
    {
        Assert.InRange(IndexOf("2.1.1"), 0, IndexOf("2.1") - 1);
    }

    [Fact]
    public void TwoPointsNamedRespectivelyUnderOneNumberAreSplit()
    {
        var points = AbstractionLicenceSchemaConverter.PointsNamedRespectively(
            "At National Grid References SE 59709 49917 and SE 59770 49879 respectively marked "
            + "'Abstraction Point A' and 'Abstraction Point B' on the map.");

        Assert.Equal(
            [("Abstraction Point A", "SE 59709 49917"), ("Abstraction Point B", "SE 59770 49879")],
            points);
    }

    [Fact]
    public void ATransferBetweenTwoReferencesIsOnePoint()
    {
        Assert.Empty(AbstractionLicenceSchemaConverter.PointsNamedRespectively(
            "Between National Grid References SE 62738 42330 and SE 61625 42151 marked 'A' and 'B' "
            + "on the map."));
    }

    [Fact]
    public void AnOrdinaryPointIsLeftAlone()
    {
        Assert.Empty(AbstractionLicenceSchemaConverter.PointsNamedRespectively(
            "At National Grid Reference SE 65430 40660 marked 'A' on map 1."));
    }

    [Fact]
    public void NamesWithoutAReferenceEachAreNotSplit()
    {
        Assert.Empty(AbstractionLicenceSchemaConverter.PointsNamedRespectively(
            "At National Grid Reference SE 59709 49917 respectively marked 'A' and 'B' on the map."));
    }
}
