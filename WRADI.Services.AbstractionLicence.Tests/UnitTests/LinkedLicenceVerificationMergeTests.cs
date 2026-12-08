using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class LinkedLicenceVerificationMergeTests
{
    private static LicenceSectionVerification Verification(
        string? itemId,
        string type,
        int minutesAfterMidnight,
        string? notes = null) =>
        new()
        {
            LicenceSectionItemId = itemId,
            VerificationType = type,
            Notes = notes,
            CreatedDateTimeUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddMinutes(minutesAfterMidnight)
        };

    private static LinkedLicence Outgoing(string licenceNumber) =>
        new()
        {
            LicenceNumber = licenceNumber,
            ContainedIn =
            [
                new ContainedInInformation
                {
                    Source = InformationSource.Document,
                    Direction = InformationDirection.Outgoing,
                    SectionName = "Purposes"
                }
            ]
        };

    private static LicenceSectionItemSummary? Summary(
        List<LicenceSectionItemSummary> summaries, string itemId) =>
        summaries.FirstOrDefault(s => s.LicenceSectionItemId == itemId);

    [Fact]
    public void TheLatestVerificationWinsWhateverOrderTheyArriveIn()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [Outgoing("2/27/24/479")],
            [
                Verification("2/27/24/479", "Removed", 20),
                Verification("2/27/24/479", "Added", 10)
            ],
            null,
            1);

        Assert.Equal("Removed", Summary(summaries, "2/27/24/479")?.CurrentVerificationType);
    }

    [Fact]
    public void AVerificationWithNoItemIdIsIgnored()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [Outgoing("2/27/24/479")],
            [Verification(null, "Confirmed", 10)],
            null,
            1);

        Assert.Empty(summaries);
    }

    // A Review tag is a flag for a person, not a judgement, so any later manual verification
    // retires it - but an automated one must not.
    [Fact]
    public void AManualVerificationRetiresTheReviewTag()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [Outgoing("2/27/24/479")],
            [
                Verification("Review", "RequestBusinessReview", 10),
                Verification("2/27/24/479", "Confirmed", 20)
            ],
            null,
            1);

        Assert.Null(Summary(summaries, "Review"));
    }

    [Fact]
    public void AnAutomatedVerificationLeavesTheReviewTagStanding()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [Outgoing("2/27/24/479")],
            [
                Verification("Review", "RequestBusinessReview", 10),
                Verification("2/27/24/479", "AutoConfirm", 20)
            ],
            null,
            1);

        Assert.NotNull(Summary(summaries, "Review"));
    }

    // "None Outgoing" asserts the licence links to nothing, so when links exist the newer
    // assertion wins: the links go and the item is flagged for the contradiction.
    [Fact]
    public void NoneOutgoingAgainstExistingLinksStripsThemAndFlagsIt()
    {
        var linkedLicences = new List<LinkedLicence> { Outgoing("2/27/24/479") };

        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            linkedLicences,
            [Verification(LinkedLicenceVerificationMergeHelper.NoneOutgoing, "Confirmed", 10)],
            null,
            1);

        Assert.DoesNotContain(
            linkedLicences[0].ContainedIn ?? [],
            c => c.Direction == InformationDirection.Outgoing);
        Assert.True(Summary(summaries, LinkedLicenceVerificationMergeHelper.NoneOutgoing)?.IsFlagged);
    }

    [Fact]
    public void NoneOutgoingWithNoLinksToContradictIsNotFlagged()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [],
            [Verification(LinkedLicenceVerificationMergeHelper.NoneOutgoing, "Confirmed", 10)],
            null,
            1);

        var summary = Summary(summaries, LinkedLicenceVerificationMergeHelper.NoneOutgoing);
        Assert.NotNull(summary);
        Assert.False(summary.IsFlagged);
    }

    // The history is a list, and a type repeated later moves to the end rather than being
    // recorded twice - so the order of VerificationTypes is itself the record of what happened.
    [Fact]
    public void ARepeatedTypeMovesToTheEndInsteadOfAppearingTwice()
    {
        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            [Outgoing("2/27/24/479")],
            [
                Verification("2/27/24/479", "Added", 10),
                Verification("2/27/24/479", "Removed", 20),
                Verification("2/27/24/479", "Added", 30)
            ],
            null,
            1);

        Assert.Equal(["Removed", "Added"], Summary(summaries, "2/27/24/479")?.VerificationTypes);
    }

    [Fact]
    public void AManualVerificationClearsAFlagRaisedBeforeIt()
    {
        var linkedLicences = new List<LinkedLicence> { Outgoing("2/27/24/479") };

        var summaries = LinkedLicenceVerificationMergeHelper.MergeOutgoing(
            linkedLicences,
            [
                Verification(LinkedLicenceVerificationMergeHelper.NoneOutgoing, "Confirmed", 10),
                Verification(LinkedLicenceVerificationMergeHelper.NoneOutgoing, "Removed", 20)
            ],
            null,
            1);

        var summary = Summary(summaries, LinkedLicenceVerificationMergeHelper.NoneOutgoing);
        Assert.NotNull(summary);
        Assert.False(summary.IsFlagged);
    }
}
