using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class PointBindingTests
{
    private static PointOfAbstraction Document(string id, string? name) =>
        new() { Id = id, Name = name };

    private static Point Bound(string id) => new() { Id = id, IsImplicit = false };

    private static readonly PointOfAbstraction[] ThreePoints =
        [Document("2.1", "A"), Document("2.2", "B"), Document("2.3", null)];

    // 2/27/28/047 cites both ways in one clause.
    [Fact]
    public void APointCitedByNumberIsNotBoundAgainByItsName() =>
        Assert.True(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("2.1"), Bound("2.2")], ThreePoints, Document("2.1", "A")));

    [Fact]
    public void APointCitedByNameIsNotBoundAgainByItsNumber() =>
        Assert.True(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("A")], ThreePoints, Document("2.1", "A")));

    [Fact]
    public void APointTheClauseHasNotCitedIsNotBound() =>
        Assert.False(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("2.1")], ThreePoints, Document("2.2", "B")));

    [Fact]
    public void NothingBoundYetBindsAnything() =>
        Assert.False(LimitQualifierHelper.AlreadyBoundToClause(
            [], ThreePoints, Document("2.1", "A")));

    // 8/37/24/*S/0043 numbers four of its points 2.5.
    [Fact]
    public void WhereSeveralPointsShareANumberOnlyTheNameSettlesIt()
    {
        PointOfAbstraction[] sharingANumber =
            [Document("2.5", "E"), Document("2.5", "F"), Document("2.5", "G")];

        Assert.False(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("2.5")], sharingANumber, Document("2.5", "F")));

        Assert.True(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("F")], sharingANumber, Document("2.5", "F")));
    }

    [Fact]
    public void APointWithNoNameIsStillMatchedByItsNumber() =>
        Assert.True(LimitQualifierHelper.AlreadyBoundToClause(
            [Bound("2.3")], ThreePoints, Document("2.3", null)));
}
