using FakeItEasy;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class LicenceSetShellUpgradeTests
{
    private const string LicenceNumber = "NE/027/0024/056";

    private static Licence Scraped() => new()
    {
        LicenceNumber = new ValueWithConfidence<string> { Value = LicenceNumber },
        Status = ScrapeStatus.Ok,
        ProcessRunId = 2210,
        NoneSchemaData = new Dictionary<string, object?> { ["licenceId"] = 1 }
    };

    private static Licence Shell(ScrapeStatus status, int? processRunId) => new()
    {
        LicenceNumber = new ValueWithConfidence<string> { Value = LicenceNumber },
        Status = status,
        ProcessRunId = processRunId,
        NoneSchemaData = new Dictionary<string, object?> { ["licenceId"] = 1 }
    };

    private static async Task<IAbstractionLicenceOutputService> RunAgainst(Licence existing)
    {
        var outputService = A.Fake<IAbstractionLicenceOutputService>();
        A.CallTo(() => outputService.GetLicenceAsync(LicenceNumber, A<int>._)).Returns(existing);

        var licenceSet = new LicenceSet { Licences = [Scraped()] };

        await SharedHelper.UpdateAndSaveLicenceSetsAsync(
            [[licenceSet]],
            [licenceSet],
            outputService,
            new ProcessRun { ProcessRunId = 2210 });

        return outputService;
    }

    [Fact]
    public async Task AMembershipShellIsReplacedByTheScrapedLicence()
    {
        var outputService = await RunAgainst(Shell(ScrapeStatus.NotScraped, processRunId: null));

        A.CallTo(() => outputService.UpdateLicenceAsync(A<Licence>._, A<int>._, A<int>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task ANotFoundRowIsStillReplaced()
    {
        var outputService = await RunAgainst(Shell(ScrapeStatus.NotFound, processRunId: null));

        A.CallTo(() => outputService.UpdateLicenceAsync(A<Licence>._, A<int>._, A<int>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task ACompletedScrapeIsLeftAlone()
    {
        var outputService = await RunAgainst(Shell(ScrapeStatus.Ok, processRunId: 2210));

        A.CallTo(() => outputService.UpdateLicenceAsync(A<Licence>._, A<int>._, A<int>._))
            .MustNotHaveHappened();
    }
}
