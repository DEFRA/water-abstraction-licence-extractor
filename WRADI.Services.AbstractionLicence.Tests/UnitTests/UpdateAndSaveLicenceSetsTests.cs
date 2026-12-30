using FakeItEasy;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Models;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Helpers;

namespace WRADI.Services.AbstractionLicence.Tests.UnitTests;

public class UpdateAndSaveLicenceSetsTests
{
    private const int ProcessRunId = 2210;

    private readonly IAbstractionLicenceOutputService _outputService = A.Fake<IAbstractionLicenceOutputService>();
    private readonly List<Licence> _savedLicences = [];
    private readonly List<LicenceSet> _savedLicenceSets = [];

    public UpdateAndSaveLicenceSetsTests()
    {
        A.CallTo(() => _outputService.GetLicenceAsync(A<string>._, A<int>._, A<bool>._))
            .Returns((Licence?)null);
        A.CallTo(() => _outputService.GetLicenceAsync(A<Guid>._, A<int>._, A<bool>._))
            .Returns((Licence?)null);

        A.CallTo(() => _outputService.SaveLicenceAsync(A<Licence>._, ProcessRunId))
            .ReturnsLazily((Licence licence, int _) => Save(licence));

        A.CallTo(() => _outputService.SaveLicencesAsync(A<IReadOnlyList<Licence>>._, ProcessRunId))
            .ReturnsLazily((IReadOnlyList<Licence> licences, int _) =>
                (IReadOnlyList<int>)licences.Select(Save).ToList());

        A.CallTo(() => _outputService.SaveLicenceSetsAsync(A<IReadOnlyList<LicenceSet>>._, ProcessRunId))
            .Invokes((IReadOnlyList<LicenceSet> licenceSets, int _) => _savedLicenceSets.AddRange(licenceSets));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EachLicenceAndReferencedSetIsSavedOnce(bool runHasNoSavedLicences)
    {
        var first = CreateLicence("01/001");
        var second = CreateLicence("01/002");
        var both = CreateSet(first, second);
        var single = CreateSet(first);
        var unreferenced = CreateSet(second);

        Reference(first, both, single);
        Reference(second, both);

        await RunAsync([both, single, unreferenced], runHasNoSavedLicences);

        Assert.Equal(["01/001", "01/002"], _savedLicences.Select(l => l.LicenceNumber!.Value).Order());
        Assert.Equal([both, single], _savedLicenceSets);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheScrapedLicenceIsSavedOverItsShellAndBothGetTheId(bool runHasNoSavedLicences)
    {
        var shell = CreateLicence("01/001", ScrapeStatus.NotScraped);
        var scraped = CreateLicence("01/001");

        await RunAsync([CreateSet(shell), CreateSet(scraped)], runHasNoSavedLicences);

        Assert.Same(scraped, Assert.Single(_savedLicences));
        Assert.Equal(1, shell.NoneSchemaData["licenceId"]);
        Assert.Equal(1, scraped.NoneSchemaData["licenceId"]);
    }

    [Fact]
    public async Task ANewRunIsNotCheckedForLicencesItCannotHave()
    {
        await RunAsync([CreateSet(CreateLicence("01/001"))], runHasNoSavedLicences: true);

        A.CallTo(() => _outputService.GetLicenceAsync(A<string>._, A<int>._, A<bool>._)).MustNotHaveHappened();
    }

    [Fact]
    public async Task ALicenceWithoutANumberIsLookedUpByFileOnceThoseWithANumberAreSaved()
    {
        var fileId = Guid.NewGuid();
        var numbered = CreateLicence("01/001", fileId: fileId);
        var unnumbered = CreateLicence(null, fileId: fileId);

        A.CallTo(() => _outputService.GetLicenceAsync(fileId, ProcessRunId, A<bool>._))
            .ReturnsLazily(() => _savedLicences.SingleOrDefault());

        numbered.ProcessRunId = ProcessRunId;

        await RunAsync([CreateSet(unnumbered), CreateSet(numbered)], runHasNoSavedLicences: true);

        Assert.Same(numbered, Assert.Single(_savedLicences));
        Assert.Equal(1, unnumbered.NoneSchemaData["licenceId"]);
    }

    private Task RunAsync(List<LicenceSet> licenceSets, bool runHasNoSavedLicences) =>
        SharedHelper.UpdateAndSaveLicenceSetsAsync(
            [licenceSets],
            licenceSets,
            _outputService,
            ProcessRunId,
            runHasNoSavedLicences);

    private int Save(Licence licence)
    {
        lock (_savedLicences)
        {
            // The id isn't part of the stored licence, and sets need the ids so have to come after
            Assert.False(licence.NoneSchemaData.ContainsKey("licenceId"));
            Assert.Empty(_savedLicenceSets);

            _savedLicences.Add(licence);
            return _savedLicences.Count;
        }
    }

    private static Licence CreateLicence(
        string? licenceNumber,
        ScrapeStatus status = ScrapeStatus.Ok,
        Guid? fileId = null) => new()
    {
        LicenceNumber = licenceNumber == null ? null : new ValueWithConfidence<string> { Value = licenceNumber },
        Status = status,
        DmsFileId = fileId
    };

    private static LicenceSet CreateSet(params Licence[] licences) => new()
    {
        LicenceSetType = LicenceSetType.LicencesGroupedByAbstractionLimits,
        Licences = licences
    };

    private static void Reference(Licence licence, params LicenceSet[] licenceSets) =>
        licence.LicenceSets = licenceSets
            .Select(ls => new LicenceSetReference
            {
                LicenceSetId = ls.LicenceSetId,
                LicenceSetType = ls.LicenceSetType
            })
            .ToArray();
}
