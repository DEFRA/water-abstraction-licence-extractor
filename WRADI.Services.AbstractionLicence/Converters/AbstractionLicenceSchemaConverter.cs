using System.Text.RegularExpressions;
using WRADI.Services.ProcessFile.RuleEngine.AbstractionLicence.Services;
using WALE.ProcessFile.Core.Configuration;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Exceptions;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.Nald;
using WRADI.Core.AbstractionLicence.Constants;
using WRADI.Core.AbstractionLicence.Enums;
using WRADI.Core.AbstractionLicence.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Enums;
using WRADI.DocumentType.AbstractionLicence.Formats;
using WRADI.DocumentType.AbstractionLicence.Helpers;
using WRADI.DocumentType.AbstractionLicence.Interfaces;
using WRADI.DocumentType.AbstractionLicence.Models;
using WRADI.DocumentType.AbstractionLicence.Services;
using Date = WALE.ProcessFile.Services.Formats.Date;
using JsonHelper = WALE.ProcessFile.Core.Helpers.JsonHelper;
using LicenceType = WRADI.Core.AbstractionLicence.Enums.LicenceType;
using LinkedLicence = WRADI.Core.AbstractionLicence.Models.LinkedLicence;

namespace WRADI.DocumentType.AbstractionLicence.Converters;

public static class AbstractionLicenceSchemaConverter
{
    private static async Task<Licence> ToLicenceAsync(
        MatchesResult matchesResult,
        DmsFileData? dmsFileData,
        string? naldLicenceNumber,
        NaldLinkedLicenceHelper? naldLinkedLicenceHelper,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService,
        int processRunId)
    {
        var dmsFileIdInfo = await RecordFileIdAsync(
            dmsFileData,
            lookupConfiguration,
            processRunId);

        var matches = matchesResult.Matches;
        var regionCode = matchesResult.RegionCode;

        if (SkippedFileHelper.WasSkipped(matchesResult))
        {
            return await SkippedFileHelper.ToLicenceAsync(
                matchesResult.Filename,
                dmsFileData!,
                naldLicenceNumber,
                lookupConfiguration.RegionId,
                matchesResult.MatchesResultId,
                processRunId,
                naldDataLookupService);
        }

        if (matches == null)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(AbstractionLicenceSchemaConverter)} - No match object exists to " +
                $"convert, {dmsFileData?.FileId} {naldLicenceNumber}");

            return new Licence
            {
                Filename = matchesResult.Filename,
                ProcessRunId = processRunId,
                DmsFileId = dmsFileData!.FileId,
                Status = ScrapeStatus.Error,
                LicenceNumber = new ValueWithConfidence<string>
                {
                    Value = naldLicenceNumber,
                    Confidence = null,
                    OcrConfidence = null
                }
            };
        }

        var noneSchemaData = new Dictionary<string, object?>();

        if (matchesResult.AdditionalInformation != null)
        {
            foreach (var kvp in matchesResult.AdditionalInformation)
            {
                noneSchemaData.Add(kvp.Key, kvp.Value);
            }
        }

        var hasMultipleScheduleOfConditions = matches
            .Any(result => result.LabelGroupName == "ScheduleOfConditionsB");

        noneSchemaData.TryAdd(TemplateFeatures.MultipleScheduleOfConditions, hasMultipleScheduleOfConditions);

        var (licenceNumber, scrapedLicenceNumber, confidence, ocrConfidence, _) =
            GetLicenceNumber(matchesResult, naldLicenceNumber, noneSchemaData);

        var licenceNumberWithConfidence = !string.IsNullOrEmpty(licenceNumber)
            ? new ValueWithConfidence<string>(
                licenceNumber,
                ocrConfidence,
                confidence)
            : null;

        var naldAbstractionDataLine = await naldDataLookupService.GetNaldAbstractionDataLineAsync(
            licenceNumber,
            regionCode);

        var (licenceVersion, predecessorLinkedLicences) = await GetLicenceVersionAsync(
            matches,
            naldAbstractionDataLine,
            noneSchemaData,
            dmsFileIdInfo,
            lookupConfiguration,
            naldDataLookupService);

        var means = GetMeansOfAbstraction(
            matches,
            ref noneSchemaData);

        var sourceOfSupply = GetPoints(
            "SourceOfSupply",
            matches,
            naldAbstractionDataLine,
            ref noneSchemaData);

        var points = GetPoints(
            "Points",
            matches,
            naldAbstractionDataLine,
            ref noneSchemaData);

        if (points.Length == 0 && sourceOfSupply.Length != 0)
        {
            // Use source of supply as points (some older documents do this)
            points = sourceOfSupply;
        }

        var purposes = await GetPurposesAsync(
            licenceNumber!,
            lookupConfiguration,
            matches,
            naldAbstractionDataLine,
            naldDataLookupService,
            noneSchemaData);

        var periods = LimitPeriodHelper.GetPeriods(
            matches,
            naldAbstractionDataLine,
            ref noneSchemaData);

        var (aggregates, individual, aggregateLinkedLicences) =
            await GetAbstractionLimitsAsync(
                matches,
                licenceNumber,
                licenceVersion.LicenceVersionId,
                points,
                purposes,
                naldAbstractionDataLine,
                matchesResult.RegionCode,
                noneSchemaData,
                lookupConfiguration,
                naldDataLookupService,
                licenceVersion.IssueDate,
                licenceVersion.EffectiveDate);

        var companyNameMatch = matchesResult.Matches!
            .FirstOrDefault(result => result.LabelGroupName == "Company");

        if (companyNameMatch != null)
        {
            var companyNameMatchType = companyNameMatch.MatchedPosition;
            noneSchemaData.Add("issuedToMatchType", companyNameMatchType.ToString());

            var issuedTo = companyNameMatch
                .Text?
                .FirstOrDefault()?
                .Text;

            if (!string.IsNullOrEmpty(issuedTo))
            {
                noneSchemaData.Add("issuedTo", issuedTo);
            }

            noneSchemaData.Add("issuedToConfidence", companyNameMatch.Confidence);

            var issuedToMatchedLabelText = companyNameMatch.MatchedLabelTextFirstLine ?? string.Empty;
            noneSchemaData.Add("issuedToMatchedLabelText", issuedToMatchedLabelText);

            var issuedToMatchLabelPosition = companyNameMatch.MatchedLabelPosition.ToString() ?? "--";
            noneSchemaData.Add("issuedToMatchLabelPosition", issuedToMatchLabelPosition);

            var issuedToCertainty = (int)companyNameMatchType / 100;
            noneSchemaData.Add("issuedToCertainty", issuedToCertainty);
        }

        var ocr = matchesResult.ScannedFile ? "OCR" : "NoOCR";
        noneSchemaData.Add("ocr", ocr);

        noneSchemaData.Add("servicesUsed", matchesResult.ServicesUsed.ToArray());

        if (matchesResult.ServicesFailed.Count > 0)
        {
            noneSchemaData.Add("servicesFailed", matchesResult.ServicesFailed
                .Select(failure => $"{failure.ServiceName} P{failure.PageNumber} I{failure.ImageNumber} " +
                                   $"{(failure.IsTransient ? "transient" : "permanent")} {failure.ErrorType}")
                .ToArray());
        }

        var (naldStatus, licenceType) = NaldHelper.GetLicenceStatusAndType(naldAbstractionDataLine);

        var sectionDataDict = new Dictionary<
            string,
            (
            List<LinkedLicence> LinkedLicences,
            List<AbstractionLimitGroup> AbstractionLimits,
            List<Aggregate> Aggregates
            )>();

        var sectionsToLookAt = new List<string>
        {
            DocumentSectionNames.OtherConditions,
            DocumentSectionNames.Records,
            DocumentSectionNames.FurtherConditions,
            DocumentSectionNames.FurtherProvisions,
            DocumentSectionNames.Additional,
            DocumentSectionNames.ReasonsForConditions
        };

        foreach (var sectionToLookAt in sectionsToLookAt)
        {
            var sectionData = await GetSectionDataAsync(
                sectionToLookAt,
                matches,
                matchesResult.RegionCode,
                licenceNumber,
                licenceVersion.LicenceVersionId,
                points,
                purposes,
                naldAbstractionDataLine,
                noneSchemaData,
                lookupConfiguration,
                naldDataLookupService,
                individual,
                licenceVersion.IssueDate,
                licenceVersion.EffectiveDate);

            sectionDataDict.Add(sectionToLookAt, sectionData);
        }

        var linkedLicences = new List<LinkedLicence>();

        if (naldLinkedLicenceHelper != null)
        {
            var naldLinkedLicences =
                naldLinkedLicenceHelper.GetLinkedLicences(licenceNumber, true);

            foreach (var naldLinkedLicence in naldLinkedLicences)
            {
                var thisDmsFileData = await lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                    naldLinkedLicence.NaldLicence.LicenceNumber,
                    lookupConfiguration.CacheService);

                var outputLicenceType = LicenceType.Unknown;

                if (naldLinkedLicence.NaldLicence.Type == LicenceType.Impoundment)
                {
                    outputLicenceType = LicenceType.Impoundment;
                }
                else if (naldLinkedLicence.NaldLicence.Type == LicenceType.SurfaceWaterAbstraction)
                {
                    outputLicenceType = LicenceType.SurfaceWaterAbstraction;
                }
                else if (naldLinkedLicence.NaldLicence.Type == LicenceType.GroundWaterAbstraction)
                {
                    outputLicenceType = LicenceType.GroundWaterAbstraction;
                }
                else if (naldLinkedLicence.NaldLicence.Type == LicenceType.Abstraction)
                {
                    outputLicenceType = LicenceType.Abstraction;
                }

                var sourceFields = naldLinkedLicence.SourceFields?
                    .Where(sf => sf.Value != null)
                    .ToDictionary();

                linkedLicences.Add(new LinkedLicence
                {
                    LicenceNumber = naldLinkedLicence.NaldLicence.LicenceNumber,
                    RegionId = naldLinkedLicence.NaldLicence.RegionCode,
                    DmsPermitNumber = thisDmsFileData?.PermitNumber,
                    DmsPath = thisDmsFileData?.DmsPath,
                    LicenceType = outputLicenceType,
                    ContainedIn =
                    [
                        new ContainedInInformation
                        {
                            Source = InformationSource.Nald,
                            Direction = naldLinkedLicence.LinkType == NaldLinkedLicenceType.Incoming
                                ? InformationDirection.Incoming
                                : InformationDirection.Outgoing,
                            LinkReason = LinkReasonHelper.GetLinkReason(
                                naldLinkedLicence.SourceFields![naldLinkedLicence.FromField],
                                naldLinkedLicence.LinkType == NaldLinkedLicenceType.Incoming
                                    ? licenceNumber
                                    : naldLinkedLicence.NaldLicence.LicenceNumber),
                            SectionName = naldLinkedLicence.FromField,
                            AcinCode = naldLinkedLicence.AcinCode,
                            SourceFields = sourceFields
                        }
                    ]
                });
            }
        }

        linkedLicences.AddRange(aggregateLinkedLicences);
        linkedLicences.AddRange(predecessorLinkedLicences);

        linkedLicences.AddRange(await GetPurposesLinkedLicencesAsync(
            matches,
            matchesResult.RegionCode,
            noneSchemaData,
            lookupConfiguration!,
            cacheService,
            naldDataLookupService));

        linkedLicences.AddRange(await GetPointsLinkedLicencesAsync(
            matches,
            matchesResult.RegionCode,
            noneSchemaData,
            lookupConfiguration,
            cacheService,
            naldDataLookupService));

        foreach (var (_, (list, _, _)) in sectionDataDict)
        {
            linkedLicences.AddRange(list);
        }

        var licenceHistorySection = matches
            .FirstOrDefault(result => result.LabelGroupName == "LicenceHistory");

        var licenceHistoryLinkedLicences =
            await GetLicenceHistoryLinkedLicencesAsync(
                licenceHistorySection,
                matchesResult.RegionCode,
                noneSchemaData,
                lookupConfiguration,
                naldDataLookupService);

        linkedLicences.AddRange(licenceHistoryLinkedLicences);

        linkedLicences = await ConsolidateLinkedLicencesAsync(
            linkedLicences,
            licenceNumber!,
            lookupConfiguration,
            naldDataLookupService);

        var anywhereInDocumentLinkedLicences = await GetAnywhereInDocumentLinkedLicencesAsync(
            matches,
            matchesResult.RegionCode,
            noneSchemaData,
            lookupConfiguration,
            naldDataLookupService);

        var additionalLinkedLicenceCount = 1;

        var licenceHistoryStartPageAndLineCalc = (licenceHistorySection?.LabelStartPageNumber * 100)
                                                 + licenceHistorySection?.LabelStartLineNumber;
        var licenceHistoryEndPageAndLineCalc = (licenceHistorySection?.Text?.LastOrDefault()?.PageNumber * 100)
                                               + licenceHistorySection?.Text?.LastOrDefault()?.LineNumber;

        foreach (var anywhereInDocumentLinkedLicence in anywhereInDocumentLinkedLicences)
        {
            var paddedAllDocumentLinkedLicenceNumber =
                FormattingHelper.FormatLicenceNumber(anywhereInDocumentLinkedLicence.LicenceNumber, regionCode);

            if (LicenceHelper.ContainsOther(licenceNumber, paddedAllDocumentLinkedLicenceNumber, regionCode))
            {
                continue;
            }

            var found = linkedLicences
                .Any(linkedLicence => LicenceHelper.ContainsOther(
                    paddedAllDocumentLinkedLicenceNumber,
                    linkedLicence.LicenceNumber,
                    regionCode));

            if (!found && !string.IsNullOrEmpty(licenceNumber))
            {
                found = anywhereInDocumentLinkedLicence.LicenceNumber == licenceNumber;
            }

            if (!found && licenceHistoryLinkedLicences.Count > 0)
            {
                found = licenceHistoryLinkedLicences
                    .Any(lhLinkedLicence =>
                    {
                        var paddedLinkedLicenceNumber =
                            FormattingHelper.FormatLicenceNumber(lhLinkedLicence.LicenceNumber, regionCode);

                        var onlyInLicenceHistory = anywhereInDocumentLinkedLicence.ContainedIn?
                            .All(aci =>
                                {
                                    var aciPageAndLineCalc = (aci.PageNumber * 100) + aci.LineNumber;

                                    return licenceHistoryStartPageAndLineCalc <= aciPageAndLineCalc
                                           && licenceHistoryEndPageAndLineCalc >= aciPageAndLineCalc;
                                }
                            ) == true;

                        return onlyInLicenceHistory && LicenceHelper.ContainsOther(
                            paddedAllDocumentLinkedLicenceNumber,
                            paddedLinkedLicenceNumber,
                            regionCode);
                    });
            }

            var stripedLinkedLicenceNumber = FormattingHelper.StripForComparison(
                anywhereInDocumentLinkedLicence.LicenceNumber,
                regionCode)!;

            if (stripedLinkedLicenceNumber.Length < 4)
            {
                found = true;
            }

            var licenceContainsOther = linkedLicences
                .Where(linkedLicence2 => LicenceHelper.ContainsOther(
                    linkedLicence2.LicenceNumber,
                    anywhereInDocumentLinkedLicence.LicenceNumber,
                    regionCode))
                .ToList();

            if (licenceContainsOther.Count >= 1)
            {
                foreach (var l in licenceContainsOther)
                {
                    var licenceHistoryLicence = licenceHistoryLinkedLicences
                        .FirstOrDefault(lhll => lhll.LicenceNumber == l.LicenceNumber);

                    if (licenceHistoryLicence == null)
                    {
                        continue;
                    }

                    if (l.ContainedIn?.Any(ci =>
                        ContainedInHelper.AreContainedInFundamentallyEqual(ci, licenceHistoryLicence.ContainedIn![0])) == true)
                    {
                        continue;
                    }

                    var newContainedIn = new List<ContainedInInformation>();
                    newContainedIn.AddRange(l.ContainedIn!);
                    newContainedIn.Add(licenceHistoryLicence.ContainedIn![0]);

                    l.ContainedIn = newContainedIn.ToArray();
                }

                found = true;
            }

            if (!found)
            {
                linkedLicences.Add(anywhereInDocumentLinkedLicence); // search this line

                noneSchemaData.Add(
                    $"AdditionalLinkedLicence:{additionalLinkedLicenceCount++}",
                    anywhereInDocumentLinkedLicence);
            }
        }

        // Limit to valid ones
        linkedLicences = linkedLicences
            .Where(linkedLicence =>
                FormattingHelper.IsValidLicenceNumber(linkedLicence.LicenceNumber!, regionCode) != false)
            .Where(linkedLicence =>
            {
                if (string.IsNullOrEmpty(linkedLicence.RawScrapedLicenceNumber)
                    || string.IsNullOrEmpty(linkedLicence.LicenceNumber))
                {
                    return true;
                }

                var parts1 = linkedLicence.RawScrapedLicenceNumber.Replace("//", "/").Split('/');
                var parts2 = linkedLicence.LicenceNumber.Replace("//", "/").Split('/');

                return parts1.Length == 1 || parts2.Length == 1 || parts1.Length == parts2.Length;
            })
            .ToList();

        var linkedLicencesWithAddedFollowOns = new List<LinkedLicence>();

        // The superseded numbers are kept deliberately: lineage licence sets group on them.
        foreach (var linkedLicence in linkedLicences)
        {
            var (hasSuccessor, history) =
                lookupConfiguration.LicenceNumberService.AnyNewerLicenceNumber(linkedLicence.LicenceNumber);

            linkedLicencesWithAddedFollowOns.Add(linkedLicence);

            if (!hasSuccessor)
            {
                continue;
            }

            var extendedHistory = ExtendedHistory(linkedLicence, history);

            foreach (var containedIn in linkedLicence.ContainedIn!)
            {
                containedIn.History = extendedHistory;
            }

            foreach (var followOnLicenceNumber in extendedHistory.Last().FollowOnLicenceNumbers)
            {
                if (followOnLicenceNumber == licenceNumber)
                {
                    continue;
                }

                var existing = linkedLicences.FirstOrDefault(ll => ll.LicenceNumber == followOnLicenceNumber)
                               ?? linkedLicencesWithAddedFollowOns.FirstOrDefault(ll =>
                                   ll.LicenceNumber == followOnLicenceNumber);

                // Add to an existing ones history
                if (existing != null)
                {
                    ContainedInHelper.AddFollowOnContainedIns(linkedLicence, existing);
                    continue;
                }

                var clonedLinkedLicence = await FollowOnStringToLinkedLicenceAsync(
                    linkedLicence,
                    followOnLicenceNumber,
                    lookupConfiguration,
                    regionCode,
                    naldDataLookupService,
                    extendedHistory);

                linkedLicencesWithAddedFollowOns.Add(clonedLinkedLicence);
            }
        }

        linkedLicences = linkedLicencesWithAddedFollowOns;

        var combinedAggregates = new List<Aggregate>(aggregates);

        foreach (var (_, (_, _, list)) in sectionDataDict)
        {
            combinedAggregates.AddRange(list);
        }

        aggregates = combinedAggregates.ToArray();

        var combinedIndividual = new List<AbstractionLimitGroup>(individual);

        foreach (var (_, (_, list, _)) in sectionDataDict)
        {
            combinedIndividual.AddRange(list);
        }

        individual = combinedIndividual.ToArray();

        // TODO - add NALD aggregates

        individual = AbstractionLimitHelper.AddNaldLimits(naldAbstractionDataLine, individual, aggregates);

        (individual, aggregates) = AggregateHelper.PromoteAnyIndividualLimitsThatShouldBeAggregates(
            individual,
            aggregates,
            points,
            purposes,
            licenceNumber,
            licenceVersion.LicenceVersionId,
            naldAbstractionDataLine);

        AbstractionLimitHelper.HoistContainedInSections(individual, aggregates);

        AbstractionLimitHelper.RemoveDuplicateLimitsPerGroup(individual);
        AbstractionLimitHelper.RemoveDuplicateLimitsPerGroup(aggregates
            .Select(AbstractionLimitGroup (agg) => agg)
            .ToArray());

        if (aggregates.Length == 0)
        {
            aggregates = null;
        }

        if (individual.Length == 0)
        {
            individual = null;
        }

        var limits = new AbstractionLimits
        {
            Aggregates = aggregates?
                .OrderBy(agg => agg.DocumentIdentifier)
                .ToArray(),
            Individual = individual
        };

        if (!string.IsNullOrEmpty(naldAbstractionDataLine?.ArepEiucCode))
        {
            noneSchemaData.Add("ArepEuicCode", naldAbstractionDataLine.ArepEiucCode);
        }

        var naldHasAggCondition = naldAbstractionDataLine?.HasAggCondition ?? false;

        var template = TemplateTypeIdentifierServices
            .ForRegionCode(naldAbstractionDataLine?.FgacRegionCode ?? regionCode)
            .IdentifyTemplateType(matchesResult);

        return new Licence
        {
            Filename = matchesResult.Filename,
            TemplateType = template?.TemplateType,
            Template = template?.Template,
            MatchesResultId = matchesResult.MatchesResultId,
            DmsPath = dmsFileData?.DmsPath,
            LicenceNumber = licenceNumberWithConfidence,
            DmsPermitNumber = dmsFileData?.PermitNumber,
            DmsFileId = dmsFileData?.FileId,
            LicenceVersion = licenceVersion,
            MeansOfAbstraction = means,
            Points = points,
            Purposes = purposes,
            PeriodsOfAbstraction = periods,
            DefinitionOfYear = LimitPeriodHelper.GetDefinitionOfYear(matches),
            AbstractionLimits = limits,
            LinkedLicences = linkedLicences.ToArray(),
            NoneSchemaData = noneSchemaData,
            NaldStatus = naldStatus,
            NaldHasAggregateCondition = naldHasAggCondition,
            LicenceType = licenceType,
            RegionId = naldAbstractionDataLine?.FgacRegionCode ?? regionCode,
            ProcessRunId = processRunId,
            Status = matchesResult.Status
        };
    }

    private static async Task<LinkedLicence> FollowOnStringToLinkedLicenceAsync(
        LinkedLicence linkedLicence,
        string followOnLicenceNumber,
        LookupConfiguration lookupConfiguration,
        int regionCode,
        INaldDataLookupService naldDataLookupService,
        List<NaldLicenceNumberHistoryOutput> extendedHistory)
    {
        var followOnDmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
            followOnLicenceNumber,
            lookupConfiguration.CacheService);

        var (_, _, followOnLicenceType, followOnLicenceStatus) = await GetNaldLicenceDataAsync(
            followOnLicenceNumber,
            followOnLicenceNumber,
            linkedLicence.LicenceType.ToString(),
            regionCode,
            naldDataLookupService);

        var followOnDmsFileData = await followOnDmsFileDataTask;

        var clonedLinkedLicence = linkedLicence.Clone();

        clonedLinkedLicence.LicenceNumber = followOnLicenceNumber;
        clonedLinkedLicence.LicenceType = followOnLicenceType;
        clonedLinkedLicence.NaldStatus = followOnLicenceStatus;
        clonedLinkedLicence.DmsFileId = followOnDmsFileData?.FileId;
        clonedLinkedLicence.DmsPath = followOnDmsFileData?.DmsPath;
        clonedLinkedLicence.DmsPermitNumber = followOnDmsFileData?.PermitNumber;

        foreach (var containedIn in clonedLinkedLicence.ContainedIn!)
        {
            containedIn.History = extendedHistory;
        }
        
        return clonedLinkedLicence;
    }

    private static List<NaldLicenceNumberHistoryOutput> ExtendedHistory(
        LinkedLicence linkedLicence,
        List<NaldLicenceNumberHistory> history)
    {
        var returnList = new List<NaldLicenceNumberHistoryOutput>();
        var first = true;

        var scraped = linkedLicence.ContainedIn?
            .Any(ci => ci.Source is InformationSource.Document
                or InformationSource.OtherDocument) == true;
        var fromNald = linkedLicence.ContainedIn?
            .Any(ci => ci.Source == InformationSource.Nald) == true;

        string ogStatus;

        if (scraped && fromNald)
        {
            const string asScrapedAndLinkedFromSourceLinkedLicenceInNald =
                "AsScrapedAndLinkedFromSourceLinkedLicenceInNald";

            ogStatus = asScrapedAndLinkedFromSourceLinkedLicenceInNald;
        }
        else if (fromNald)
        {
            const string asLinkedFromSourceLinkedLicenceInNald =
                "AsLinkedFromSourceLinkedLicenceInNald";

            ogStatus = asLinkedFromSourceLinkedLicenceInNald;
        }
        else
        {
            const string asScraped = "AsScraped";
            ogStatus = asScraped;
        }

        const string furtherUpdate = "FurtherUpdate";

        foreach (var item in history)
        {
            returnList.Add(new NaldLicenceNumberHistoryOutput
            {
                FollowOnLicenceNumbers = item.FollowOnLicenceNumbers,
                PrecedingLicenceNumbers = item.PrecedingLicenceNumbers,
                LicenceNumber = item.LicenceNumber,
                Status = first ? ogStatus : furtherUpdate,
                Source = item.Source
            });

            first = false;
        }

        return returnList;
    }

    private static bool IsEitherPredecessorOrSuccessor(string? licenceNumber, LicenceVersion licenceVersion)
    {
        if (string.IsNullOrEmpty(licenceNumber) || licenceVersion.History == null)
        {
            return false;
        }

        foreach (var item in licenceVersion.History)
        {
            if (item.LicenceNumber == licenceNumber
                || item.PrecedingLicenceNumbers.FirstOrDefault() == licenceNumber
                || item.FollowOnLicenceNumbers.FirstOrDefault() == licenceNumber)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<List<LinkedLicence>> ConsolidateLinkedLicencesAsync(
        List<LinkedLicence> linkedLicences,
        string? licenceNumber,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        var groupedLinkedLicences = linkedLicences
            .GroupBy(linkedLicence =>
            {
                var regionId = GetRegionIdOrDefault(
                    linkedLicence.RegionId,
                    $"{licenceNumber} {linkedLicence.LicenceNumber}");

                return (
                    FormattingHelper.StripForComparison(linkedLicence.LicenceNumber, regionId),
                    regionId);
            });

        var uniqueLinkedLicences = new List<(LinkedLicence linkedLicence, int regionId)>();

        foreach (var linkedLicencesGroup in groupedLinkedLicences)
        {
            var containedIn = new List<ContainedInInformation>();

            foreach (var linkedLicence in linkedLicencesGroup)
            {
                if (linkedLicence.ContainedIn == null)
                {
                    continue;
                }

                var sectionItems = linkedLicence.ContainedIn;

                foreach (var sectionItem in sectionItems)
                {
                    if (LinkedLicenceDecisions.IsAlreadyRepresented(containedIn, sectionItem))
                    {
                        continue;
                    }

                    containedIn.Add(sectionItem);
                }
            }

            var licenceNumberStr = linkedLicencesGroup
                .FirstOrDefault(ll => !string.IsNullOrEmpty(ll.LicenceNumber))?
                .LicenceNumber;

            var regionId = linkedLicencesGroup.Key.Item2;

            var linkedLicenceNumber = FormattingHelper.FormatLicenceNumber(
                licenceNumberStr,
                regionId);

            uniqueLinkedLicences.Add((await ToLinkedLicenceAsync(
                linkedLicenceNumber,
                linkedLicencesGroup
                    .FirstOrDefault(ll => !string.IsNullOrEmpty(ll.RawScrapedLicenceNumber))?
                    .RawScrapedLicenceNumber,
                linkedLicencesGroup
                    .FirstOrDefault(ll => !string.IsNullOrEmpty(ll.DmsPermitNumber))?
                    .DmsPermitNumber,
                linkedLicencesGroup
                    .FirstOrDefault(ll => !string.IsNullOrEmpty(ll.Filename))?
                    .Filename,
                linkedLicencesGroup
                    .FirstOrDefault(ll => ll.Condition != null)?
                    .Condition,
                containedIn.ToArray(),
                linkedLicencesGroup
                    .FirstOrDefault(ll => ll.LicenceVersion.DmsFileIdStatus != null)?
                    .LicenceVersion.Clone() ?? new LicenceVersion(),
                regionId,
                lookupConfiguration.CacheService,
                naldDataLookupService,
                lookupConfiguration.DmsLookupService,
                linkedLicencesGroup
                    .OrderByDescending(ll => ll.IsBecauseOfAggregate)
                    .FirstOrDefault()?
                    .IsBecauseOfAggregate,
                linkedLicencesGroup.First().LicenceType.ToString()), regionId));
        }

        uniqueLinkedLicences = uniqueLinkedLicences
            .Where(linkedLicence =>
                !LicenceHelper.ContainsOther(
                    licenceNumber,
                    linkedLicence.linkedLicence.LicenceNumber,
                    linkedLicence.regionId))
            .ToList();

        var newLinkedLicences = new List<LinkedLicence>();

        foreach (var linkedLicence in uniqueLinkedLicences)
        {
            if (newLinkedLicences.Any(newLinkedLicence =>
                    LicenceHelper.ContainsOther(
                        newLinkedLicence.LicenceNumber,
                        linkedLicence.linkedLicence.LicenceNumber,
                        linkedLicence.linkedLicence.RegionId ?? 0)))
            {
                continue;
            }

            newLinkedLicences.Add(linkedLicence.Item1);
        }

        return newLinkedLicences;
    }

    private static string? GetDateFormatConsistent(
        List<LabelGroupResult> matches,
        string labelName,
        bool setConfidence,
        Dictionary<string, object?>? noneSchemaData = null)
    {
        var text = DataHelper.GetTextFromFirstMatchByLabelGroup(matches, labelName, out var labelGroupResult);

        if (setConfidence && labelGroupResult?.Confidence != null)
        {
            noneSchemaData?.Add($"Confidence:{labelName}", labelGroupResult?.Confidence);
        }

        return Date.DateFormatConsistent(text);
    }

    private static async Task<(LicenceVersion LicenceVersion, List<LinkedLicence> LinkedLicences)>
        GetLicenceVersionAsync(
            List<LabelGroupResult> matches,
            NaldAbstractionData? naldDataLine,
            Dictionary<string, object?> noneSchemaData,
            DmsFileIdInformation? dmsFileIdInformation,
            LookupConfiguration lookupConfiguration,
            INaldDataLookupService naldDataLookupService)
    {
        List<NaldLicenceNumberHistoryOutput>? extendedHistory = null;
        var linkedLicences = new List<LinkedLicence>();

        if (naldDataLine?.LicenceNumber != null)
        {
            var (_, history) =
                lookupConfiguration.LicenceNumberService.AnyOlderLicenceNumber(naldDataLine.LicenceNumber);
            var (_, future) =
                lookupConfiguration.LicenceNumberService.AnyNewerLicenceNumber(naldDataLine.LicenceNumber);

            var combinedHistory = history.ToList();
            combinedHistory.AddRange(future);

            extendedHistory = ExtendedHistory(
                new LinkedLicence
                {
                    ContainedIn =
                    [
                        new ContainedInInformation
                        {
                            Source = InformationSource.Nald
                        }
                    ]
                },
                combinedHistory);

            if (extendedHistory.Count == 0)
            {
                extendedHistory = null;
            }
            else
            {
                foreach (var extendedHistoryItem in extendedHistory)
                {
                    var isForwardLink = extendedHistoryItem.FollowOnLicenceNumbers.Count > 0;
                    var relevantLicenceNumber = isForwardLink
                        ? extendedHistoryItem.LicenceNumber
                        : extendedHistoryItem.PrecedingLicenceNumbers[0];

                    var sourceFields = new Dictionary<string, string?>
                    {
                        { extendedHistoryItem.Source!, relevantLicenceNumber }
                    };

                    var dmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                        relevantLicenceNumber,
                        lookupConfiguration.CacheService);

                    var (regionId, licenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
                        relevantLicenceNumber,
                        relevantLicenceNumber,
                        nameof(LicenceType.Abstraction),
                        lookupConfiguration.RegionId,
                        naldDataLookupService);

                    var dmsFileData = await dmsFileDataTask;

                    var linkedLicence = new LinkedLicence
                    {
                        LicenceNumber = relevantLicenceNumber,
                        ContainedIn =
                        [
                            new ContainedInInformation
                            {
                                Source = InformationSource.Nald,
                                SourceFields = sourceFields,
                                LinkReason = isForwardLink ? LinkReason.Successor : LinkReason.Predecessor
                            }
                        ],
                        RegionId = regionId,
                        LicenceType = licenceType,
                        NaldStatus = licenceStatus,
                        DmsFileId = dmsFileData?.FileId,
                        DmsPath = dmsFileData?.DmsPath,
                        DmsPermitNumber = dmsFileData?.PermitNumber,
                        Filename = dmsFileData?.DestinationFileName
                    };

                    linkedLicences.Add(linkedLicence);
                }
            }
        }

        var licenceVersion = new LicenceVersion
        {
            DmsFileIdStatus = dmsFileIdInformation?.Status,
            DmsFileIdStatusDateUtc = dmsFileIdInformation?.StatusDateUtc,
            NaldIssueNumber = naldDataLine?.IssueNo,
            NaldIncrementNumber = naldDataLine?.IncrNo,
            NaldUpdateReason = naldDataLine?.AabvType,
            NaldStatus = naldDataLine?.Status,
            NaldRevocationDate = naldDataLine?.RevocationDate,
            NaldOrigEffectiveDate = naldDataLine?.OrigEffDate,
            NaldOrigSignatureDate = naldDataLine?.OrigSigDate,
            NaldSignatureDate = naldDataLine?.LicSigDate,
            NaldEffectiveStartDate = naldDataLine?.EffStDate,
            NaldEffectiveEndDate = naldDataLine?.EffEndDate,
            EffectiveDate = Date.GetDateOrNull(
                GetDateFormatConsistent(matches,
                    "DateEffective",
                    true,
                    noneSchemaData)),
            ExpiryDate = Date.GetDateOrNull(
                GetDateFormatConsistent(matches,
                    "DateOfExpiry",
                    true,
                    noneSchemaData)),
            NaldExpiryDate = naldDataLine?.ExpiryDate,
            IssueDate = Date.GetDateOrNull(
                GetDateFormatConsistent(matches,
                    "DateOfIssue",
                    true,
                    noneSchemaData)),
            Issuer = GetTextAndSetConfidence(matches,
                "Issuer", noneSchemaData),
            OriginalIssueDate = Date.GetDateOrNull(
                GetDateFormatConsistent(matches,
                    "DateOfOriginalIssue",
                    true,
                    noneSchemaData)),
            History = extendedHistory
        };

        return (licenceVersion, linkedLicences);
    }

    private static string? GetTextAndSetConfidence(
        List<LabelGroupResult> matches,
        string labelName,
        Dictionary<string, object?> noneSchemaData)
    {
        var text = DataHelper.GetTextFromFirstMatchByLabelGroup(matches, labelName, out var labelGroupResult);

        if (labelGroupResult?.Confidence != null)
        {
            noneSchemaData.Add($"Confidence:{labelName}", labelGroupResult?.Confidence);
        }

        return text;
    }

    private static async Task<LinkedLicence> ToLinkedLicenceAsync(
        string? linkedLicenceNumber,
        string? scrapedLinkedLicenceNumber,
        string? linkedLicencePermitNumber,
        string? filename,
        Condition? condition,
        ContainedInInformation[] containedIn,
        LicenceVersion licenceVersion,
        int? regionId,
        ICacheService cacheService,
        INaldDataLookupService naldDataLookupService,
        IDmsLookupService dmsLookupService,
        bool? isBecauseOfAggregate,
        string naldLicenceType)
    {
        var licenceOrPermitNumber = linkedLicenceNumber;
        if (string.IsNullOrWhiteSpace(linkedLicenceNumber))
        {
            licenceOrPermitNumber = linkedLicencePermitNumber;
        }

        if (regionId == null)
        {
            throw new Exception("regionId is null");
        }

        var dmsFileDataTask = dmsLookupService.GetDmsFileDataAsync(
            linkedLicenceNumber,
            cacheService);

        var (regionCode, licenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
            licenceOrPermitNumber,
            licenceOrPermitNumber,
            naldLicenceType,
            regionId.Value,
            naldDataLookupService);

        var dmsFileData = await dmsFileDataTask;

        return new LinkedLicence
        {
            LicenceNumber = licenceNumber,
            RegionId = regionCode,
            RawScrapedLicenceNumber = scrapedLinkedLicenceNumber,
            DmsPermitNumber = dmsFileData?.PermitNumber,
            DmsFileId = dmsFileData?.FileId,
            DmsPath = dmsFileData?.DmsPath,
            Filename = filename,
            Condition = condition,
            ContainedIn = containedIn,
            NaldStatus = licenceStatus,
            LicenceType = licenceType,
            LicenceVersion = licenceVersion,
            IsBecauseOfAggregate = isBecauseOfAggregate
        };
    }

    public static async Task<List<LicenceSet>> ToLicenceSetsAsync(
        MatchesResult matchesResult,
        IPdfDataExtractorService pdfDataExtractorService,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService,
        DmsFileData? dmsDataForFile = null,
        string? naldLicenceNumber = null)
    {
        var returnLicenceSets = new List<LicenceSet>();

        var primaryLicence = await ToLicenceAsync(
            matchesResult,
            dmsDataForFile,
            naldLicenceNumber,
            (NaldLinkedLicenceHelper?)lookupConfiguration.NaldLinkedLicenceHelper,
            lookupConfiguration,
            cacheService,
            naldDataLookupService,
            processRunId);

        var previouslyParsedPaths = new List<string> { matchesResult.Filename! };

        var linkedLicences = await GetLinkedLicencesAsync(
            primaryLicence,
            pdfDataExtractorService,
            previouslyParsedPaths,
            processRunId,
            lookupConfiguration,
            cacheService,
            naldDataLookupService);

        var isPlural = linkedLicences.Count != 1;
        var licenceOrLicences = isPlural ? "licences" : "licence";
        
        ConsoleHelper.WriteLine(
            $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - Got {linkedLicences.Count} linked " +
            $"{licenceOrLicences} at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        var allLicences = new List<Licence>(linkedLicences);
        allLicences.Insert(0, primaryLicence);

        // Add any that were linked from a linked licence (or a deeper level)
        allLicences.AddRange(
            await GetLicenceLinkedFromLinkedLicenceAsync(
                primaryLicence,
                allLicences,
                pdfDataExtractorService,
                previouslyParsedPaths,
                processRunId,
                lookupConfiguration,
                cacheService,
                naldDataLookupService));

        foreach (var licence in allLicences)
        {
            var singleLicenceOnlySet = new LicenceSet
            {
                LicenceSetType = LicenceSetType.SingleLicenceOnly,
                Licences = [licence],
                AggregateSets = AggregateHelper.GetAggregates(
                    [licence],
                    true)
            };

            var hasInLicenceAggregate = licence.AbstractionLimits.Aggregates?.Any(agg =>
                agg.LinkedLicences == null || agg.LinkedLicences.Length == 0) == true;

            var hasNoAggregates = licence.AbstractionLimits.Aggregates == null
                || licence.AbstractionLimits.Aggregates.Length == 0;

            if (hasInLicenceAggregate
                || (hasNoAggregates && licence.LicenceNumber?.Value == primaryLicence.LicenceNumber?.Value))
            {
                returnLicenceSets.Add(singleLicenceOnlySet);
            }
        }
        
        foreach (var licence in allLicences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            var issuedAggregatesWithLinkedLicences = licence.AbstractionLimits.Aggregates!
                .Where(agg => agg.IsAsIssued == true)
                .Where(agg => agg.LinkedLicences?.Length >= 1)
                .ToArray();
            
            var aggregatesWithLinkedLicences = licence.AbstractionLimits.Aggregates!
                .Where(agg => agg.LinkedLicences?.Length >= 1)
                .ToList();

            foreach (var aggregate in aggregatesWithLinkedLicences)
            {
                var licenceSet = LicenceSetHelper.CreateLicenceSet(
                    [aggregate],
                    licence,
                    LicenceSetType.LicencesGroupedByAbstractionLimits,
                    true,
                    allLicences);

                if (licenceSet == null)
                {
                    continue;
                }

                var allViews = AggregateHelper.ExtractExistingViews(aggregate);
                
                allViews.AddRange(issuedAggregatesWithLinkedLicences
                    .Select(agg =>
                    {
                        if (!AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            aggregate,
                            agg,
                            aggregate.ContainsLegalText ?? false,
                            ReasonPerspective.Aggregate,
                            out var likeness,
                            out var reasons))
                        {
                            return (null, null);
                        }

                        // They are identical, so set the parent to have the IsAsIssued property set
                        if (likeness == 100 && reasons.Length == 0)
                        {
                            aggregate.IsAsIssued = true;
                            return (null, null);
                        }
                        
                        aggregate.IsAsIssued = false;
                        agg.IsAsIssued = true;

                        var detailWithLegalText = AggregateDifferenceDetailLine.Create(aggregate.ContainsLegalText == true
                            ? "This is the aggregate as they were written in the issued licence, without follow-" +
                              "on linked licences where appropriate (contains legal text allowing this)"
                            : "This is the aggregate as they were written in the issued licence, with follow-" +
                              "on linked licences (as does not contain legal text allowing this)");
                        
                        var reasonsExpanded = new List<AggregateDifference>
                        {
                            new()
                            {
                                Name = AggregateDifferenceName.AsIssued,
                                Details = [detailWithLegalText]
                            }
                        };
                        reasonsExpanded.AddRange(reasons);

                        var view = AggregateView.FromAggregate(
                            agg,
                            AggregateDifference.InOrderOfImportance(reasonsExpanded),
                            likeness);
                        
                        return (view, AggregateViewHelper.GetViewKey(agg, licence));
                    })
                    .Where(agg => agg.view != null));
                
                AggregateViewHelper.SetViewProperties(aggregate, allViews);
                
                var returnLimitsLicenceSets = returnLicenceSets
                    .Where(ls => ls.LicenceSetType == LicenceSetType.LicencesGroupedByAbstractionLimits)
                    .ToList();
                
                if (returnLimitsLicenceSets.Any(ls => LicenceSetHelper.AreLicenceSetsSimilarEnoughToGroup(
                        licenceSet,
                        ls,
                        aggregate.ContainsLegalText ?? false,
                        out _,
                        out _)))
                {
                    var matchingLicenceSet = returnLimitsLicenceSets.First(ls => 
                        LicenceSetHelper.AreLicenceSetsSimilarEnoughToGroup(
                            licenceSet,
                            ls,
                            aggregate.ContainsLegalText ?? false,
                            out _,
                            out _));
                    
                    if (matchingLicenceSet.AggregateSets == null)
                    {
                        continue;
                    }
                    
                    if (matchingLicenceSet.AggregateSets.Any(
                        agg => AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                            aggregate,
                            agg,
                            aggregate.ContainsLegalText ?? false,
                            ReasonPerspective.Aggregate,
                            out _,
                            out _)))
                    {
                        var percentageLikeness = (int?)null;
                        AggregateDifference[] differenceReasons = [];
                        
                        var primary = matchingLicenceSet.AggregateSets.First(agg =>
                            AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                                aggregate,
                                agg,
                                aggregate.ContainsLegalText ?? false,
                                ReasonPerspective.Aggregate,
                                out percentageLikeness,
                                out differenceReasons));

                        var aggregateNeedsUpdating = false;
                        var isIdentical = percentageLikeness == 100 && differenceReasons.Length == 0;
                        
                        if (!isIdentical)
                        {
                            var sourceIsNewer = differenceReasons
                                .Any(r => r.Name is AggregateDifferenceName.IsNewer
                                    or AggregateDifferenceName.IsNewerButOtherwiseIdentical);

                            var issueDatesSame = primary.IssueDate == aggregate.IssueDate;
                            
                            var hasAdditionalLinkedLicences = differenceReasons
                                .Any(r => r.Name == AggregateDifferenceName.AdditionalLinkedLicences);

                            aggregateNeedsUpdating = sourceIsNewer
                                || (issueDatesSame && hasAdditionalLinkedLicences);
                        }
                        
                        allViews = AggregateHelper.ExtractExistingViews(primary);
                        
                        if (aggregateNeedsUpdating)
                        {
                            var updateLicences = percentageLikeness != 100;
                            
                            var view2 = AggregateView.FromAggregate(
                                primary,
                                differenceReasons,
                                percentageLikeness);

                            allViews.Add((view2, AggregateViewHelper.GetViewKey(primary, licence)));
                            
                            // Fix up all views
                            foreach (var view in allViews)
                            {
                                AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                                    aggregate,
                                    view.Item1!,
                                    aggregate.ContainsLegalText ?? false,
                                    ReasonPerspective.View,
                                    out percentageLikeness,
                                    out differenceReasons);

                                view.Item1!.Differences = differenceReasons;
                                view.Item1!.PercentageSimilarity = percentageLikeness;
                            }
                            // Fix up all views
                            
                            // Use new set as it's a superset
                            var previouslyMatched = primary;
                            primary = AggregateViewHelper.MergeIntoNewAggregate(
                                previouslyMatched,
                                aggregate,
                                licence,
                                matchingLicenceSet,
                                allViews,
                                allLicences,
                                updateLicences);
                        }
                        else
                        {
                            AggregateHelper.AreAggregatesSimilarEnoughToGroup(
                                primary,
                                aggregate,
                                primary.ContainsLegalText ?? false,
                                ReasonPerspective.View,
                                out percentageLikeness,
                                out differenceReasons);
                            
                            var view = AggregateView.FromAggregate(
                                aggregate,
                                differenceReasons,
                                percentageLikeness);

                            allViews.Add((view, AggregateViewHelper.GetViewKey(primary, licence)));
                        }

                        AggregateViewHelper.SetViewProperties(primary, allViews);
                        LicenceSetHelper.AddMissingLicencesReferencedInLicenceSetAggregates(
                            matchingLicenceSet,
                            allLicences);
                        
                        continue;
                    }

                    var existingAggregateSets = matchingLicenceSet.AggregateSets!.ToList();
                    existingAggregateSets.Add(aggregate);

                    matchingLicenceSet.AggregateSets = existingAggregateSets.ToArray();
                    continue;
                }

                returnLicenceSets.Add(licenceSet);
            }
        }

        ConsoleHelper.WriteLine(
            $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - Starting aggregating sets / adding incoming " +
            $"links for {allLicences.Count} licences at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        
        var allAggregateSets = returnLicenceSets
            .SelectMany(licenceSet => licenceSet.AggregateSets ?? [])
            .ToList();

        var allAggregateSetAlts = new List<Aggregate>();
        
        foreach (var aggregateSet in allAggregateSets)
        {
            if (aggregateSet.IssuedDocumentView != null)
            {
                allAggregateSetAlts.Add(aggregateSet.IssuedDocumentView);
            }

            if (aggregateSet.OtherLicenceViews != null)
            {
                allAggregateSetAlts.AddRange(aggregateSet.OtherLicenceViews);
            }
        }

        allAggregateSetAlts = allAggregateSetAlts
            .GroupBy(aggregateSet => aggregateSet.Id)
            .Select(grp => grp.First())
            .ToList();
        
        var licencesNotInAnySetList = allLicences
            .Where(licence =>
            {
                var containedInALicenceSet = returnLicenceSets.Any(licenceSet =>
                    licenceSet.Licences.Any(licenceSetLicence =>
                        licence.LicenceNumber?.Value == licenceSetLicence.LicenceNumber?.Value));
                
                var containedInAnAggregate = allAggregateSetAlts.Any(aggregateSet =>
                    aggregateSet.SourceLicenceNumber == licence.LicenceNumber?.Value
                    || aggregateSet.LinkedLicences.Contains(licence.LicenceNumber?.Value));

                return !containedInALicenceSet && !containedInAnAggregate;
            })
            .ToList();

        var licencesNotInAnySetDict = new Dictionary<Licence, List<Licence>>();

        foreach (var licenceNotInAnySet in licencesNotInAnySetList)
        {
            var licencesReferencing = allLicences
                .Where(l => l.LinkedLicences.Any(ll => ll.LicenceNumber == licenceNotInAnySet.LicenceNumber?.Value))
                .ToList();

            foreach (var licenceReferencing in licencesReferencing)
            {
                if (!licencesNotInAnySetDict.ContainsKey(licenceReferencing))
                {
                    licencesNotInAnySetDict.Add(licenceReferencing, []);
                }

                licencesNotInAnySetDict[licenceReferencing].Add(licenceNotInAnySet);
            }
        }

        foreach (var licenceNotInAnySetGroup in licencesNotInAnySetDict)
        {
            var otherLicences = new List<Licence> { licenceNotInAnySetGroup.Key };
            otherLicences.AddRange(licenceNotInAnySetGroup.Value
                .Where(l =>
                {
                    var primaryLicenceLinkedLicenceMatch = primaryLicence.LinkedLicences
                        .Where(ll => ll.LicenceNumber == l.LicenceNumber?.Value)
                        .SelectMany(ll => ll.ContainedIn ?? [])
                        .ToList();

                    var containedInIsLineageRelated =
                        primaryLicenceLinkedLicenceMatch.Any(ll => LinkReason.IsLineageRelated(ll.LinkReason));

                    return !containedInIsLineageRelated
                           && !IsEitherPredecessorOrSuccessor(
                               l.LicenceNumber?.Value,
                               licenceNotInAnySetGroup.Key.LicenceVersion);
                }));

            // De-dupe, preferring full scrapes
            otherLicences = otherLicences
                .GroupBy(l => l.LicenceNumber?.Value)
                .Select(grp => grp.OrderBy(l => l.Status == ScrapeStatus.Ok ? 0 : 1).First())
                .ToList();

            if (otherLicences.Count >= 2)
            {
                LinkedLicenceAssertions.AssertNoDuplicateLicences(otherLicences);

                returnLicenceSets.Add(
                    new LicenceSet
                    {
                        LicenceSetType = LicenceSetType.LicencesGroupedByOtherThenLimitsAndLineage,
                        Licences = otherLicences.ToArray()
                    });
            }

            var historyLicences = new List<Licence> { licenceNotInAnySetGroup.Key };
            historyLicences.AddRange(licenceNotInAnySetGroup.Value
                .Where(l =>
                {
                    var primaryLicenceLinkedLicenceMatch = primaryLicence.LinkedLicences
                        .Where(ll => ll.LicenceNumber == l.LicenceNumber?.Value)
                        .SelectMany(ll => ll.ContainedIn ?? [])
                        .ToList();

                    var containedInIsLineageRelated =
                        primaryLicenceLinkedLicenceMatch.Any(ll => LinkReason.IsLineageRelated(ll.LinkReason));

                    return containedInIsLineageRelated
                           || IsEitherPredecessorOrSuccessor(
                               l.LicenceNumber?.Value,
                               licenceNotInAnySetGroup.Key.LicenceVersion);
                }));

            // De-dupe, preferring full scrapes
            historyLicences = historyLicences
                .GroupBy(l => l.LicenceNumber?.Value)
                .Select(grp => grp.OrderBy(l => l.Status == ScrapeStatus.Ok ? 0 : 1).First())
                .ToList();

            if (historyLicences.Count >= 2)
            {
                LinkedLicenceAssertions.AssertNoDuplicateLicences(historyLicences);

                var licenceSet = new LicenceSet
                {
                    LicenceSetType = LicenceSetType.LicencesGroupedByLineage,
                    Licences = historyLicences.ToArray()
                };
                
                returnLicenceSets.Add(licenceSet);
            }
        }
        
        var tStart = DateTime.Now;
        await AddIncomingLinksAndLicenceSetReferencesAsync(
            [returnLicenceSets],
            lookupConfiguration,
            naldDataLookupService);

        var duration = (DateTime.Now - tStart).TotalMilliseconds;

        if (duration > 100)
        {
            ConsoleHelper.WriteLine(
                $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - AddIncomingLinksAsync took {duration}ms");
        }

        AggregateAssertions.AssertNoSharedAggregateInstances(allLicences);
        
        returnLicenceSets = EnrichAndGroupLicenceSets(returnLicenceSets);
        AggregateHelper.UpdateLicenceAggregatesFromLicenceSets(returnLicenceSets, allLicences);

        AggregateViewHelper.SquashTwoLevelViews(allLicences);
        AggregateViewHelper.SquashTwoLevelViews(returnLicenceSets);
        
        AggregateAssertions.AssertNoMultipleLevelViews(returnLicenceSets);
        AggregateAssertions.AssertNoMultipleLevelViews(allLicences);
        
        AggregateViewHelper.SquashTwoLevelViews(allLicences);
        AggregateViewHelper.UpdateLicenceAggregatesToBestAndAddViews(allLicences);
        
        AggregateAssertions.AssertNoMultipleLevelViews(returnLicenceSets);
        AggregateAssertions.AssertNoMultipleLevelViews(allLicences);
        
        var licencesGroupedByAbstractionLimitsLicenceSets = returnLicenceSets
            .Where(ls =>
                ls.LicenceSetType == LicenceSetType.LicencesGroupedByAbstractionLimits)
            .ToList();

        AbstractionLimitHelper.AddLicencesReferencedInLimitsToLicenceSets(
            returnLicenceSets,
            primaryLicence,
            allLicences,
            licencesGroupedByAbstractionLimitsLicenceSets);

        AggregateAssertions.AssertNoMultipleLevelViews(returnLicenceSets);
        AggregateAssertions.AssertNoMultipleLevelViews(allLicences);
        
        // Populate licence.LicenceSets collection
        foreach (var licence in allLicences)
        {
            tStart = DateTime.Now;

            if (licence.AbstractionLimits.Aggregates != null)
            {
                duration = (DateTime.Now - tStart).TotalMilliseconds;

                if (duration > 100)
                {
                    ConsoleHelper.WriteLine(
                        $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - PopulateAggregateSetIds took {duration}ms");
                }
            }

            var newLicenceSetIds = returnLicenceSets
                .Where(ls => ls.Licences.Any(l => l.LicenceNumber?.Value == licence.LicenceNumber?.Value))
                .Select(ls => new LicenceSetReference
                {
                    LicenceSetId = ls.LicenceSetId,
                    LicenceSetType = ls.LicenceSetType
                })
                .ToList();

            // Add LicenceSetIds to licence
            licence.LicenceSets = newLicenceSetIds.ToArray();
        }

        // Remove aggregateset licence set ids
        foreach (var licenceSet in returnLicenceSets)
        {
            if (licenceSet.AggregateSets == null)
            {
                continue;
            }

            var newAggregateSets = new List<Aggregate>();

            foreach (var aggregateSet in licenceSet.AggregateSets)
            {
                var clonedAggregateSet = aggregateSet.Clone();
                clonedAggregateSet.LicenceSetId = null;

                newAggregateSets.Add(clonedAggregateSet);
            }

            licenceSet.AggregateSets = newAggregateSets.ToArray();
        }

        ConsoleHelper.WriteLine(
            $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - Finished aggregating sets / adding incoming links at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        // Check for dupes
        foreach (var returnLicenceSet in returnLicenceSets)
        {
            LinkedLicenceAssertions.AssertNoDuplicateLicences(returnLicenceSet.Licences);
        }

        LinkedLicenceAssertions.FixNoLicenceSetWithoutLicenceHavingLinkedLicence(allLicences);

        LinkedLicenceAssertions.AssertNoLicenceSetWithoutLinkedLicence(allLicences);
        LinkedLicenceAssertions.AssertOrFixNoLicenceIsLinkedToItself(allLicences, true);
        LinkedLicenceAssertions.AssertNoLicenceSetWithoutLinkedLicence(allLicences);

        AggregateViewHelper.RemoveDuplicateViews(allLicences);

        AggregateHelper.DeDuplicateAggregates(allLicences);
        AggregateAssertions.AssertNoDuplicateAggregates(allLicences);

        returnLicenceSets = LicenceSetHelper.RemoveSingleLicenceSetsWhenOtherLicenceSetsArePresent(
            returnLicenceSets,
            true,
            true,
            primaryLicence.LicenceNumber?.Value);

        AggregateHelper.SetDiscrepancyInfo(returnLicenceSets, allLicences);
        
        AggregateHelper.SortAggregatesAlphabetically(returnLicenceSets, allLicences);
        returnLicenceSets = AggregateHelper.SortLicenceSetsAlphabetically(returnLicenceSets);
        AggregateHelper.SortLicencesInLicenceSetsAlphabetically(returnLicenceSets);
        LicenceHelper.SortLinkedLicencesInLicencesAlphabetically(allLicences);
        
        return returnLicenceSets;
    }

    private static async Task<List<Licence>> GetLicenceLinkedFromLinkedLicenceAsync(
        Licence primaryLicence,
        List<Licence> allLicences,
        IPdfDataExtractorService pdfDataExtractorService,
        List<string> previouslyParsedPaths,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService abstractionLicenceCacheService,
        INaldDataLookupService naldDataLookupService)
    {
        var returnList = new List<Licence>();

        foreach (var licence in allLicences)
        {
            foreach (var linkedLicence in licence.LinkedLicences)
            {
                var alreadyHave = allLicences.Any(l => l.LicenceNumber?.Value == linkedLicence.LicenceNumber);

                if (!alreadyHave)
                {
                    var newLicence = await GetLinkedLicenceAsync(
                        primaryLicence,
                        linkedLicence,
                        pdfDataExtractorService,
                        previouslyParsedPaths,
                        processRunId,
                        lookupConfiguration,
                        abstractionLicenceCacheService,
                        naldDataLookupService,
                        allLicences);

                    if (newLicence == null)
                    {
                        continue;
                    }

                    foreach (var linkedLicenceLevel2 in newLicence.LinkedLicences)
                    {
                        alreadyHave = allLicences.Any(l => l.LicenceNumber?.Value == linkedLicenceLevel2.LicenceNumber);

                        if (!alreadyHave)
                        {
                            var dmsFileData = await lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                                linkedLicenceLevel2.LicenceNumber,
                                lookupConfiguration.CacheService);

                            var newLicenceLevel2 = new Licence
                            {
                                // The same status as a direct link gives it, as another file can link to it directly
                                Status = LinkedLicenceDecisions.MissingDocumentStatus(dmsFileData)
                                    ?? ScrapeStatus.NotScraped,
                                LicenceNumber = new ValueWithConfidence<string>
                                {
                                    Value = linkedLicenceLevel2.LicenceNumber
                                },
                                DmsFileId = linkedLicenceLevel2.DmsFileId,
                                DmsPermitNumber = linkedLicenceLevel2.DmsPermitNumber,
                                DmsPath = linkedLicenceLevel2.DmsPath,
                                NaldStatus = linkedLicenceLevel2.NaldStatus,
                                RegionId = linkedLicenceLevel2.RegionId,
                                LicenceType = linkedLicenceLevel2.LicenceType,
                                LicenceVersion = linkedLicenceLevel2.LicenceVersion
                            };

                            returnList.Add(newLicenceLevel2);
                        }
                    }

                    returnList.Add(newLicence);
                }
            }
        }

        return returnList;
    }

    private static List<LicenceSet> EnrichAndGroupLicenceSets(List<LicenceSet> licenceSets)
    {
        var returnList = new List<LicenceSet>();

        var orderedLicenceSets = licenceSets
            .OrderByDescending(aggregateSet => aggregateSet.Licences.Length)
            .ToList();

        foreach (var licenceSet in orderedLicenceSets)
        {
            if (licenceSet.Licences.Length == 1)
            {
                returnList.Add(licenceSet);
                continue;
            }

            var otherLicenceSets = licenceSets
                .Where(x => x != licenceSet)
                .Where(x => x.Licences.Length > 1)
                .ToList();

            if (otherLicenceSets.Count == 0)
            {
                returnList.Add(licenceSet);
                continue;
            }
            
            var supersets = AggregateHelper.GetSupersets(licenceSet, otherLicenceSets);

            if (supersets.Count > 0)
            {
                foreach (var superset in supersets)
                {
                    // TODO something to do with views
                }

                continue;
            }

            returnList.Add(licenceSet);
        }

        returnList = returnList
            .OrderBy(aggregateSet => aggregateSet.Licences.Length)
            .ToList();

        return returnList;
    }

    private static async Task<DmsFileIdInformation?> RecordFileIdAsync(
        DmsFileData? dmsDataForFile,
        LookupConfiguration? lookupConfig,
        int processRunId)
    {
        if (dmsDataForFile == null
            || dmsDataForFile.FileId == Guid.Empty
            || lookupConfig == null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(dmsDataForFile.DmsPath))
        {
            throw new Exception("DMS file path is null - shouldn't happen");
        }

        var beforeRecordList = await lookupConfig.CacheService.GetDmsFileIdInformationAsync(dmsDataForFile.FileId);

        var outputDmsFileIdInformation = new DmsFileIdInformation
        {
            FileId = dmsDataForFile.FileId,
            DmsFilePath = dmsDataForFile.DmsPath,
            ProcessRunId = processRunId,
            StatusDateUtc = DateTime.UtcNow
        };

        if (beforeRecordList.Count == 0)
        {
            outputDmsFileIdInformation.Status = "FirstSeen";
            await lookupConfig.CacheService.AddDmsFileIdInformationAsync(outputDmsFileIdInformation);
        }
        else
        {
            var lastRecord = beforeRecordList
                .OrderByDescending(r => r.StatusDateUtc)
                .First();

            var noChange = lastRecord.DmsFilePath == dmsDataForFile.DmsPath;

            if (noChange)
            {
                return lastRecord;
            }

            var lastRecordFilenameOnly = lastRecord.DmsFilePath![(lastRecord.DmsFilePath!.LastIndexOf('/') + 1)..];
            var filenameOnly = dmsDataForFile.DmsPath![(dmsDataForFile.DmsPath.LastIndexOf('/') + 1)..];

            var isFilenameSame = lastRecordFilenameOnly == filenameOnly;
            outputDmsFileIdInformation.Status = isFilenameSame ? "Moved" : "Renamed";

            await lookupConfig.CacheService.AddDmsFileIdInformationAsync(outputDmsFileIdInformation);
        }

        return outputDmsFileIdInformation;
    }

    private static async Task<List<LicenceSet>> AddIncomingLinksAndLicenceSetReferencesAsync(
        IReadOnlyList<IReadOnlyList<LicenceSet>> licenceSetGroups,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        var returnList = new List<LicenceSet>();

        var allInstancesOfAllLicences = licenceSetGroups
            .SelectMany(ls => ls)
            .SelectMany(ls => ls.Licences)
            .ToList();

        var allLicencesInSets = allInstancesOfAllLicences
            .GroupBy(l => l.LicenceNumber?.Value)
            .Select(lg => lg.First())
            .ToList();

        ConsoleHelper.WriteLine(
            $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - {nameof(AddIncomingLinksAndLicenceSetReferencesAsync)} " +
            $"started for {licenceSetGroups.Count} licence set groups at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        var idx = 0;
        
        foreach (var licenceSetGroup in licenceSetGroups)
        {
            var logId = string.Join(',', licenceSetGroup.Select(lsg => lsg.LicenceSetId));
            if (logId.Length > 150)
            {
                logId = logId[..150];
            }

            ConsoleHelper.WriteLine(
                $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - {nameof(AddIncomingLinksAndLicenceSetReferencesAsync)} {++idx} " +
                $"of {licenceSetGroups.Count} started - {licenceSetGroup.Count} sets in batch - {logId}");

            foreach (var licenceSet in licenceSetGroup)
            {
                foreach (var licence in licenceSet.Licences)
                {
                    var allInstancesOfLicence = allInstancesOfAllLicences
                        .Where(l => l.LicenceNumber?.Value == licence.LicenceNumber?.Value)
                        .ToList();

                    var allLicenceSetsFromAllInstances = allInstancesOfLicence
                        .SelectMany(lic => lic.LicenceSets)
                        .GroupBy(ls => ls.LicenceSetId + ls.LicenceSetType)
                        .Select(grp => grp.First())
                        .ToList();

                    var missingLicenceSetsFromThisInstance = allLicenceSetsFromAllInstances
                        .Where(ls => licence.LicenceSets.All(ls2 => ls2.LicenceSetId != ls.LicenceSetId))
                        .ToList();

                    if (missingLicenceSetsFromThisInstance.Count > 0)
                    {
                        var newLicenceSetsList = new List<LicenceSetReference>();
                        newLicenceSetsList.AddRange(licence.LicenceSets);
                        newLicenceSetsList.AddRange(missingLicenceSetsFromThisInstance);

                        licence.LicenceSets = newLicenceSetsList.ToArray();
                    }

                    var allAggregatesFromAllInstances = allInstancesOfLicence
                        .SelectMany(lic => lic.AbstractionLimits.Aggregates ?? [])
                        .GroupBy(agg => agg.Id)
                        .Select(grp => grp.First())
                        .ToList();

                    var missingAggregatesFromThisInstance = allAggregatesFromAllInstances
                        .Where(agg => (licence.AbstractionLimits.Aggregates ?? []).All(agg2 =>
                        {
                            var matchesId = agg2.Id == agg.Id;
                            var containedInViews = agg2.OtherLicenceViews?.Any(v => v.Id == agg.Id) == true;
                            var isIssuedView = agg2.IssuedDocumentView?.Id == agg.Id;

                            return !matchesId && !containedInViews && !isIssuedView;
                        }))
                        .ToList();

                    if (missingAggregatesFromThisInstance.Count > 0)
                    {
                        var newAggregatesList = new List<Aggregate>();
                        newAggregatesList.AddRange(licence.AbstractionLimits.Aggregates ?? []);
                        newAggregatesList.AddRange(missingAggregatesFromThisInstance);

                        licence.AbstractionLimits.Aggregates = newAggregatesList.ToArray();
                    }

                    if (licence.Status != ScrapeStatus.Ok)
                    {
                        continue;
                    }

                    var incomingLinks = GetLicencesReferencingLicenceInDocument(
                        allLicencesInSets,
                        licence.LicenceNumber?.Value!);

                    foreach (var incomingLink in incomingLinks)
                    {
                        // If already output, don't add again
                        if (licence.LinkedLicences.Any(ll =>
                            ll.LicenceNumber == incomingLink.LicenceNumber &&
                            ll.ContainedIn?.Any(ci => ci.Direction == InformationDirection.Incoming) == true)
                            || LinkedLicenceDecisions.AlreadyLinksIn(licence, incomingLink.LicenceNumber))
                        {
                            continue;
                        }

                        var newSections = incomingLink.Sections
                            .Select(section => new ContainedInInformation
                            {
                                Source = InformationSource.OtherDocument,
                                Direction = InformationDirection.Incoming,
                                SectionName = section.SectionName,
                                LinkReason = section.LinkReason,
                                LineNumber = section.LineNumber,
                                PageNumber = section.PageNumber
                            })
                            .ToArray();

                        var incomingLicence = allLicencesInSets
                            .FirstOrDefault(l => l.LicenceNumber?.Value == incomingLink.LicenceNumber);

                        var incomingLinkedLicence = await ToLinkedLicenceAsync(
                            incomingLink.LicenceNumber,
                            incomingLink.ScrapedLicenceNumber,
                            null,
                            incomingLink.Filename,
                            null,
                            newSections,
                            incomingLicence?.LicenceVersion.Clone() ?? new LicenceVersion(),
                            licence.RegionId,
                            lookupConfiguration.CacheService,
                            naldDataLookupService,
                            lookupConfiguration.DmsLookupService,
                            null,
                            "Abstraction");

                        licence.LinkedLicences = new List<LinkedLicence>(licence.LinkedLicences)
                        {
                            incomingLinkedLicence
                        }.ToArray();
                    }

                    licence.LinkedLicences = (await ConsolidateLinkedLicencesAsync(
                        licence.LinkedLicences.ToList(),
                        licence.LicenceNumber?.Value,
                        lookupConfiguration,
                        naldDataLookupService)).ToArray();
                }
            }
        }

        returnList = returnList
            .GroupBy(i => i.LicenceSetId)
            .Select(g => g.First())
            .ToList();

        return returnList;
    }

    private static List<(
            string LicenceNumber,
            string ScrapedLicenceNumber,
            string? Filename,
            List<ContainedInInformation> Sections)>
        GetLicencesReferencingLicenceInDocument(IEnumerable<Licence> licences, string licenceNumber)
    {
        var returnList = new List<(string, string, string?, List<ContainedInInformation>)>();

        foreach (var licence in licences)
        {
            if (licence.LicenceNumber?.Value == licenceNumber)
            {
                continue;
            }

            var outgoingLinkedLicences = licence.LinkedLicences
                .Where(lll => lll.LicenceNumber == licenceNumber
                              && lll.ContainedIn!.Any(ci => ci is
                              {
                                  Source: InformationSource.Document,
                                  Direction: InformationDirection.Outgoing
                              })
                )
                .ToList();

            if (!outgoingLinkedLicences.Any())
            {
                continue;
            }

            var sections = outgoingLinkedLicences
                .Where(oll => oll.ContainedIn != null)
                .SelectMany(oll => oll.ContainedIn!)
                .Where(ci => ci is
                {
                    Source: InformationSource.Document,
                    Direction: InformationDirection.Outgoing
                })
                .ToList();

            returnList.Add((
                licence.LicenceNumber!.Value!,
                licence.LicenceNumber!.Value!,
                licence.Filename,
                sections));
        }

        return returnList;
    }

    private static async Task<List<Licence>> GetLinkedLicencesAsync(
        Licence primaryLicence,
        IPdfDataExtractorService pdfDataExtractorService,
        List<string> previouslyParsedFiles,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService)
    {
        var returnLicences = new List<Licence>();

        foreach (var linkedLicence in primaryLicence.LinkedLicences)
        {
            var licence = await GetLinkedLicenceAsync(
                primaryLicence,
                linkedLicence,
                pdfDataExtractorService,
                previouslyParsedFiles,
                processRunId,
                lookupConfiguration,
                cacheService,
                naldDataLookupService,
                returnLicences);

            if (licence == null)
            {
                continue;
            }

            returnLicences.Add(licence);
        }

        var allLicences = new List<Licence>
        {
            primaryLicence
        };

        allLicences.AddRange(returnLicences);

        foreach (var licence in allLicences)
        {
            foreach (var linkedLicence in licence.LinkedLicences)
            {
                var linkedLicenceFull = allLicences
                    .FirstOrDefault(l => l.LicenceNumber?.Value == linkedLicence.LicenceNumber);

                if (linkedLicenceFull != null)
                {
                    linkedLicence.LicenceVersion = linkedLicenceFull.LicenceVersion.Clone();
                }

                linkedLicence.DmsFileId = linkedLicenceFull?.DmsFileId;
                linkedLicence.DmsPath = linkedLicenceFull?.DmsPath;
            }
        }

        returnLicences = returnLicences
            .Where(linkedLicence =>
                FormattingHelper.IsValidLicenceNumber(
                    linkedLicence.LicenceNumber!.Value!,
                    lookupConfiguration.RegionId) != false)
            .ToList();

        return returnLicences;
    }

    private static int GetRegionIdOrDefault(int? regionId, string? extraInfo = null)
    {
        const int defaultRegionId = 0;

        if (regionId == null)
        {
            ConsoleHelper.WriteLine(
                $"ERROR - {nameof(AbstractionLicenceSchemaConverter)} - " +
                $"Region id was missing, using {defaultRegionId}. {extraInfo}");
        }

        return regionId ?? defaultRegionId;
    }

    private static async Task<Licence?> GetLinkedLicenceAsync(
        Licence primaryLicence,
        LinkedLicence linkedLicence,
        IPdfDataExtractorService pdfDataExtractorService,
        List<string> previouslyParsedFiles,
        int processRunId,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService,
        List<Licence> allLicences)
    {
        var strippedLlNumbers = LinkedLicenceDecisions.StrippedFormsToTry(
            linkedLicence.LicenceNumber,
            GetRegionIdOrDefault(
                linkedLicence.RegionId,
                $"{primaryLicence.LicenceNumber} {linkedLicence.LicenceNumber}"));

        if (strippedLlNumbers.Count == 0
            || LinkedLicenceDecisions.IsAlreadyHeld(strippedLlNumbers, allLicences))
        {
            return null;
        }

        var dmsFileData = await lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
            linkedLicence.LicenceNumber,
            lookupConfiguration.CacheService);

        var primaryRegionId = GetRegionIdOrDefault(primaryLicence.RegionId, primaryLicence.LicenceNumber?.Value);
        var destinationFileName = dmsFileData?.DestinationFileName;
        var missingDocumentStatus = LinkedLicenceDecisions.MissingDocumentStatus(dmsFileData);

        if (missingDocumentStatus != null)
        {
            var status = missingDocumentStatus.Value;

            return new Licence
            {
                LicenceNumber = new ValueWithConfidence<string>(linkedLicence.LicenceNumber, -1, -1),
                Status = status,
                RegionId = primaryRegionId,
            };
        }

        var naldDataLine = await naldDataLookupService.GetNaldAbstractionDataLineAsync(
            linkedLicence.LicenceNumber,
            primaryRegionId);

        var clonedConfig = lookupConfiguration.Clone();
        clonedConfig.RegionId = LinkedLicenceDecisions.RegionForLookup(naldDataLine, primaryRegionId);

        (bool StopExecution, bool? AlreadySaved, MatchesResult? Item) relatedFileMatches;

        try
        {
            relatedFileMatches = await pdfDataExtractorService.GetMatchesAsync(
                destinationFileName!,
                dmsFileData!,
                clonedConfig,
                previouslyParsedFiles,
                processRunId);

            if (relatedFileMatches.StopExecution)
            {
                return null;
            }

            ConsoleHelper.WriteLine(
                $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - Finished/released lock/saving for {dmsFileData!.FileId}");

            if (relatedFileMatches.AlreadySaved != true && lookupConfiguration.UseLockExclusivity)
            {
                await pdfDataExtractorService.SaveMatchResultAsync(
                    relatedFileMatches.Item!,
                    dmsFileData.FileId,
                    processRunId,
                    lookupConfiguration.UseLockExclusivity);
            }
        }
        catch (Exception ex)
        {
            ConsoleHelper.WriteLine(
                $"ERROR - {nameof(AbstractionLicenceSchemaConverter)} - {dmsFileData!.FileId} had error, releasing lock. {ex}");

            var scrapeStatus = ex switch
            {
                OcrServiceTransientException => ScrapeStatus.TransientError,
                TooManyImagesException or TooManyPagesException => ScrapeStatus.NotScraped,
                _ => ScrapeStatus.Error
            };

            await lookupConfiguration.OutputService.SaveErrorMatchesResultAsync(
                destinationFileName!,
                dmsFileData.FileId,
                processRunId,
                $"(Via linked licence lookup) {ex}",
                lookupConfiguration.UseLockExclusivity,
                scrapeStatus);

            // Don't kill the parent licence that called it by rethrowing this error
            return null;
        }

        if (relatedFileMatches.StopExecution)
        {
            return null;
        }

        var licence = await ToLicenceAsync(
            relatedFileMatches.Item!,
            dmsFileData,
            naldDataLine?.LicenceNumber,
            (NaldLinkedLicenceHelper?)lookupConfiguration.NaldLinkedLicenceHelper,
            lookupConfiguration,
            cacheService,
            naldDataLookupService,
            processRunId);

        return licence;
    }

    private static async Task<(
        List<LinkedLicence> LinkedLicences,
        List<AbstractionLimitGroup> AbstractionLimits,
        List<Aggregate> Aggregates)> GetSectionDataAsync(
        string sectionName,
        List<LabelGroupResult> matches,
        int regionCode,
        string? licenceNumber,
        string? licenceVersionId,
        PointOfAbstraction[] allPoints,
        PurposeOfAbstraction[] allPurposes,
        NaldAbstractionData? naldDataLine,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService,
        AbstractionLimitGroup[] previouslyFoundIndividualLimits,
        DateTime? issueDate,
        DateTime? effectiveDate)
    {
        var section = matches
            .FirstOrDefault(result => result.LabelGroupName == sectionName);

        if (section == null)
        {
            return ([], [], []);
        }

        var sectionPoints = section.SubResults;

        var sectionLinkedLicences = new List<LinkedLicence>();
        var abstractionLimits = new List<AbstractionLimitGroup>();
        var aggregates = new List<Aggregate>();

        var count = 0;

        foreach (var sectionPoint in sectionPoints)
        {
            var abstractionLimitPointSubs = sectionPoint.SubResults
                .Where(linkedLicenceNumber =>
                    linkedLicenceNumber.MatchedLabelName == "AbstractionLimitPointSub")
                .ToList();

            var cutoffMatches = LimitPeriodHelper.CutoffMatchByClause(abstractionLimitPointSubs);

            foreach (var abstractionLimitPointSub in abstractionLimitPointSubs)
            {
                await GetAbstractionLimitsFromSectionAsync(
                    abstractionLimitPointSub,
                    null,
                    licenceNumber,
                    licenceVersionId,
                    allPoints,
                    allPurposes,
                    naldDataLine,
                    regionCode,
                    sectionName,
                    lookupConfiguration,
                    abstractionLimits,
                    aggregates,
                    sectionLinkedLicences,
                    noneSchemaData,
                    naldDataLookupService,
                    previouslyFoundIndividualLimits,
                    issueDate,
                    effectiveDate,
                    cutoffMatches.GetValueOrDefault(abstractionLimitPointSub),
                    FutureScheduleHelper.FutureScheduleStart(matches));
            }

            var linkedLicenceNumbers = sectionPoint.SubResults
                .Where(linkedLicenceNumber =>
                    linkedLicenceNumber.MatchedLabelName == $"{sectionName}LinkedLicenceNumber")
                .ToList();

            foreach (var linkedLicenceNumber in linkedLicenceNumbers)
            {
                sectionLinkedLicences.Add(
                    await LabelResultToLinkedLicenceAsync(
                        linkedLicenceNumber,
                        section,
                        sectionName,
                        regionCode,
                        count++,
                        noneSchemaData,
                        lookupConfiguration,
                        naldDataLookupService));
            }
        }

        foreach (var abstractionLimitGroup in abstractionLimits)
        {
            AbstractionLimitHelper.NullOutLimitLevelPointsAndPurposesIfRelevant(abstractionLimitGroup, abstractionLimitGroup.Limits);
        }

        return (sectionLinkedLicences, abstractionLimits, aggregates);
    }

    private static async Task<LinkedLicence> LabelResultToLinkedLicenceAsync(
        LabelGroupResult linkedLicenceNumber,
        LabelGroupResult section,
        string sectionName,
        int regionCode,
        int count,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        var (scrapedLicenceNumber, naldLicenceNumber, naldLicenceType) =
            GetNaldLicenceNumberAndType(linkedLicenceNumber);

        var dmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
            scrapedLicenceNumber,
            lookupConfiguration.CacheService);

        var (regionId, licenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
            naldLicenceNumber,
            scrapedLicenceNumber,
            naldLicenceType,
            regionCode,
            naldDataLookupService);

        var dmsFileData = await dmsFileDataTask;

        if (linkedLicenceNumber.Confidence != null)
        {
            noneSchemaData.Add($"Confidence:LinkedLicence_{sectionName}_{count}",
                linkedLicenceNumber.Confidence);
        }

        return new LinkedLicence
        {
            LicenceNumber = licenceNumber,
            RegionId = regionId,
            RawScrapedLicenceNumber = scrapedLicenceNumber,
            DmsPermitNumber = dmsFileData?.PermitNumber,
            Filename = dmsFileData?.DestinationFileName,
            DmsPath = dmsFileData?.DmsPath,
            NaldStatus = licenceStatus,
            LicenceType = licenceType,
            ContainedIn =
            [
                new ContainedInInformation
                {
                    Source = InformationSource.Document,
                    Direction = InformationDirection.Outgoing,
                    SectionName = sectionName,
                    LinkReason = LinkReasonHelper.GetLinkReason(
                        [GetParent(section, linkedLicenceNumber)],
                        linkedLicenceNumber.Text?.FirstOrDefault()?.Text),
                    LineNumber = linkedLicenceNumber.LabelStartLineNumber,
                    PageNumber = linkedLicenceNumber.LabelStartPageNumber
                }
            ]
        };
    }

    private static LabelGroupResult GetParent(LabelGroupResult root, LabelGroupResult child)
    {
        foreach (var item1 in root.SubResults)
        {
            if (item1.SubResults.Any(item2 => item2 == child))
            {
                return item1;
            }
        }

        throw new Exception("Cannot find parent");
    }

    private static (string? scrapedLicenceNumber, string? NaldLicenceNumber, string? NaldLicenceType)
        GetNaldLicenceNumberAndType(LabelGroupResult labelGroupResult)
    {
        var scrapedLicenceNumber = labelGroupResult.Text?.FirstOrDefault()?.Text;
        var additionalData = labelGroupResult.Text?.FirstOrDefault()?.AdditionalData;

        var naldLicenceNumber = (string?)JsonHelper.CastFromJsonTypeToNative(
            additionalData?[AbstractionLicenceNumber.NaldLicenceNumberKey]) ?? null;

        var naldLicenceType = (string?)JsonHelper.CastFromJsonTypeToNative(
            additionalData?[AbstractionLicenceNumber.NaldLicenceTypeKey]) ?? null;

        return (scrapedLicenceNumber, naldLicenceNumber, naldLicenceType);
    }

    private static async Task<List<LinkedLicence>> GetAnywhereInDocumentLinkedLicencesAsync(
        List<LabelGroupResult> matches,
        int regionCode,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        var generalLinkedLicenceNumbers = matches
            .Where(result => result.LabelGroupName == "LinkedLicenceNumber")
            .ToList();

        if (generalLinkedLicenceNumbers.Count == 0)
        {
            return [];
        }

        var count = 0;
        var returnList = new List<LinkedLicence>();

        foreach (var generalLinkedLicenceNumber in generalLinkedLicenceNumbers)
        {
            if (LinkedLicenceDecisions.IsInTheDocumentHeader(generalLinkedLicenceNumber))
            {
                continue;
            }

            var (scrapedLicenceNumber, naldLicenceNumber, naldLicenceType) =
                GetNaldLicenceNumberAndType(generalLinkedLicenceNumber);

            var dmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                scrapedLicenceNumber,
                lookupConfiguration.CacheService);

            var (regionId, licenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
                naldLicenceNumber,
                scrapedLicenceNumber,
                naldLicenceType,
                regionCode,
                naldDataLookupService);

            var dmsFileData = await dmsFileDataTask;

            if (generalLinkedLicenceNumber.Confidence != null)
            {
                noneSchemaData.Add($"Confidence:LinkedLicence_SomewhereInDocument_{count++}",
                    generalLinkedLicenceNumber.Confidence);
            }

            returnList.Add(new LinkedLicence
            {
                LicenceNumber = licenceNumber,
                RegionId = regionId,
                RawScrapedLicenceNumber = scrapedLicenceNumber,
                DmsPermitNumber = dmsFileData?.PermitNumber,
                Filename = dmsFileData?.DestinationFileName,
                DmsPath = dmsFileData?.DmsPath,
                NaldStatus = licenceStatus,
                LicenceType = licenceType,
                ContainedIn =
                [
                    new ContainedInInformation
                    {
                        Source = InformationSource.Document,
                        Direction = InformationDirection.Outgoing,
                        SectionName = GetUnknownSectionName(generalLinkedLicenceNumber.LabelStartPageNumber),
                        LinkReason = LinkReasonHelper.GetLinkReason([generalLinkedLicenceNumber], scrapedLicenceNumber),
                        LineNumber = generalLinkedLicenceNumber.LabelStartLineNumber,
                        PageNumber = generalLinkedLicenceNumber.LabelStartPageNumber
                    }
                ]
            });
        }

        return returnList;
    }

    private static async Task<(
            int RegionId,
            string? LicenceNumber,
            LicenceType LicenceType,
            NaldLicenceStatus LicenceStatus)>
        GetNaldLicenceDataAsync(
            string? naldLicenceNumber,
            string? scrapedLicenceNumber,
            string? naldLicenceType,
            int regionCode,
            INaldDataLookupService naldDataLookupService)
    {
        int regionId;
        string? licenceNumber;
        LicenceType licenceType;
        NaldLicenceStatus licenceStatus;

        var naldContainsSeperator =
            naldLicenceNumber?.Contains('|') == true
            || naldLicenceNumber?.Contains('/') == true
            || naldLicenceNumber?.Contains('.') == true
            || naldLicenceNumber?.Contains(' ') == true;

        var backupLicenceNumber = naldContainsSeperator ? naldLicenceNumber : scrapedLicenceNumber;

        if (naldLicenceType == "Impoundment")
        {
            var naldDataLine = await naldDataLookupService.GetNaldImpoundmentDataLineAsync(
                naldLicenceNumber,
                regionCode);

            regionId = naldDataLine?.FgacRegionCode ?? regionCode;
            licenceNumber = naldDataLine?.LicenceNumber ?? backupLicenceNumber;

            licenceType = LicenceType.Impoundment;
            licenceStatus = NaldHelper.GetImpoundmentLicenceStatus(naldDataLine);
        }
        else
        {
            var naldDataLine = await naldDataLookupService.GetNaldAbstractionDataLineAsync(
                naldLicenceNumber,
                regionCode);

            regionId = naldDataLine?.FgacRegionCode ?? regionCode;
            licenceNumber = naldDataLine?.LicenceNumber ?? backupLicenceNumber;

            (licenceStatus, licenceType) = NaldHelper.GetLicenceStatusAndType(naldDataLine);

            if (licenceType == LicenceType.Unknown && naldLicenceType == nameof(LicenceType.Abstraction))
            {
                licenceType = LicenceType.Abstraction;
            }
        }

        return (regionId, licenceNumber, licenceType, licenceStatus);
    }

    private static string GetUnknownSectionName(int pageNumber)
    {
        return pageNumber switch
        {
            1 => DocumentSectionNames.UnknownPage1,
            2 => DocumentSectionNames.UnknownPage2,
            3 => DocumentSectionNames.UnknownPage3,
            4 => DocumentSectionNames.UnknownPage4,
            5 => DocumentSectionNames.UnknownPage5,
            6 => DocumentSectionNames.UnknownPage6,
            7 => DocumentSectionNames.UnknownPage7,
            8 => DocumentSectionNames.UnknownPage8,
            9 => DocumentSectionNames.UnknownPage9,
            _ => DocumentSectionNames.Unknown
        };
    }

    private static async Task<List<LinkedLicence>> GetLicenceHistoryLinkedLicencesAsync(
        LabelGroupResult? licenceHistorySection,
        int regionCode,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        if (licenceHistorySection == null)
        {
            return [];
        }

        var count = 0;

        var licenceHistoryLinkedLicenceNumbers = licenceHistorySection
            .SubResults
            .Where(linkedLicenceNumber =>
                linkedLicenceNumber.MatchedLabelName == "LicenceHistoryLinkedLicenceNumber")
            .ToList();

        var returnList = new List<LinkedLicence>();

        foreach (var linkedLicenceNumber in licenceHistoryLinkedLicenceNumbers)
        {
            var (scrapedLicenceNumber, naldLicenceNumber, naldLicenceType) =
                GetNaldLicenceNumberAndType(linkedLicenceNumber);

            var dmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                scrapedLicenceNumber,
                lookupConfiguration.CacheService);

            var (regionId, licenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
                naldLicenceNumber,
                scrapedLicenceNumber,
                naldLicenceType,
                regionCode,
                naldDataLookupService);

            var dmsFileData = await dmsFileDataTask;

            if (linkedLicenceNumber.Confidence != null)
            {
                noneSchemaData.Add($"Confidence:LinkedLicence_LicenceHistory_{count++}",
                    linkedLicenceNumber.Confidence);
            }

            returnList.Add(new LinkedLicence
            {
                LicenceNumber = licenceNumber,
                RegionId = regionId,
                RawScrapedLicenceNumber = scrapedLicenceNumber,
                DmsPermitNumber = dmsFileData?.PermitNumber,
                Filename = dmsFileData?.DestinationFileName,
                DmsPath = dmsFileData?.DmsPath,
                NaldStatus = licenceStatus,
                LicenceType = licenceType,
                ContainedIn =
                [
                    new ContainedInInformation
                    {
                        Source = InformationSource.Document,
                        Direction = InformationDirection.Outgoing,
                        SectionName = DocumentSectionNames.LicenceHistory,
                        LinkReason =
                            LinkReasonHelper.GetLinkReason([licenceHistorySection],
                                scrapedLicenceNumber), // We haven't split licence history into sections like the others
                        LineNumber = linkedLicenceNumber.LabelStartLineNumber,
                        PageNumber = linkedLicenceNumber.LabelStartPageNumber
                    }
                ]
            });
        }

        return returnList;
    }

    private static async Task<List<LinkedLicence>> GetPurposesLinkedLicencesAsync(
        List<LabelGroupResult> matches,
        int regionCode,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService)
    {
        var purposeSection = matches
            .FirstOrDefault(result => result.LabelGroupName == "Purposes");

        if (purposeSection == null)
        {
            return [];
        }

        var count = 0;
        var returnList = new List<LinkedLicence>();

        foreach (var purposePointGroup in purposeSection.SubResults)
        {
            var purposes = purposePointGroup.SubResults
                .Where(x => x.MatchedLabelName == "Purposes")
                .ToList();

            foreach (var purpose in purposes)
            {
                var purposeLinkedLicenceNumber = purpose.SubResults
                    .Where(linkedLicenceNumber =>
                        linkedLicenceNumber.MatchedLabelName == "PurposeLinkedLicenceNumber")
                    .ToList();

                foreach (var linkedLicenceNumber in purposeLinkedLicenceNumber)
                {
                    returnList.Add(await LabelResultToLinkedLicenceAsync(
                        linkedLicenceNumber,
                        purposePointGroup,
                        DocumentSectionNames.Purposes,
                        regionCode,
                        count++,
                        noneSchemaData,
                        lookupConfiguration,
                        naldDataLookupService));
                }
            }
        }

        return returnList;
    }

    private static async Task<List<LinkedLicence>> GetPointsLinkedLicencesAsync(
        List<LabelGroupResult> matches,
        int regionCode,
        Dictionary<string, object?> noneSchemaData,
        LookupConfiguration lookupConfiguration,
        IAbstractionLicenceCacheService cacheService,
        INaldDataLookupService naldDataLookupService)
    {
        var pointsSection = matches
            .FirstOrDefault(result => result.LabelGroupName == "Points");

        if (pointsSection == null)
        {
            return [];
        }

        var count = 0;
        var returnList = new List<LinkedLicence>();

        foreach (var pointPurposeGroup in pointsSection.SubResults)
        {
            var points = pointPurposeGroup.SubResults
                .Where(x => x.MatchedLabelName == "Point")
                .ToList();

            foreach (var point in points)
            {
                var linkedLicenceNumbers = point.SubResults
                    .Where(linkedLicenceNumber =>
                        linkedLicenceNumber.MatchedLabelName == "LinkedLicenceNumber")
                    .ToList();

                foreach (var linkedLicenceNumber in linkedLicenceNumbers)
                {
                    returnList.Add(await LabelResultToLinkedLicenceAsync(
                        linkedLicenceNumber,
                        pointPurposeGroup,
                        DocumentSectionNames.Points,
                        regionCode,
                        count++,
                        noneSchemaData,
                        lookupConfiguration,
                        naldDataLookupService));
                }
            }
        }

        return returnList;
    }

    private static async Task<(Aggregate[] aggregates, AbstractionLimitGroup[] indiviudal, LinkedLicence[] linkedLicences)>
        GetAbstractionLimitsAsync(
            List<LabelGroupResult> matches,
            string? licenceNumber,
            string? licenceVersionId,
            PointOfAbstraction[] allPoints,
            PurposeOfAbstraction[] allPurposes,
            NaldAbstractionData? naldDataLine,
            int regionCode,
            Dictionary<string, object?> noneSchemaData,
            LookupConfiguration lookupConfiguration,
            INaldDataLookupService naldDataLookupService,
            DateTime? issueDate,
            DateTime? effectiveDate)
    {
        var abstractionLimitsSection = matches
            .FirstOrDefault(result => result.LabelGroupName == DocumentSectionNames.AbstractionLimits);

        var abstractionLimitPoints = abstractionLimitsSection?
            .SubResults
            .Where(res => res.MatchedLabelName == "AbstractionLimitPoint")
            .ToList();

        var abstractionLimitPointSubs = abstractionLimitPoints?
            .SelectMany(res => res.SubResults)
            .Where(res => res.MatchedLabelName == "AbstractionLimitPointSub")
            .ToList();

        if (abstractionLimitPointSubs == null)
        {
            return ([], [], []);
        }

        LimitQualifierHelper.MoveTrailingAggregateHeadingToNextClause(abstractionLimitPointSubs);

        var allAggregateLinkedLicences = new List<LinkedLicence>();
        var allAggregates = new List<Aggregate>();
        var allIndividualGroups = new List<AbstractionLimitGroup>();

        var headingQualifiers = LimitQualifierHelper.HeadingQualifierTextByClause(abstractionLimitPointSubs);
        var cutoffMatches = LimitPeriodHelper.CutoffMatchByClause(abstractionLimitPointSubs);

        foreach (var abstractionLimitPointSub in abstractionLimitPointSubs)
        {
            await GetAbstractionLimitsFromSectionAsync(
                abstractionLimitPointSub,
                headingQualifiers.GetValueOrDefault(abstractionLimitPointSub),
                licenceNumber,
                licenceVersionId,
                allPoints,
                allPurposes,
                naldDataLine,
                regionCode,
                DocumentSectionNames.AbstractionLimits,
                lookupConfiguration,
                allIndividualGroups,
                allAggregates,
                allAggregateLinkedLicences,
                noneSchemaData,
                naldDataLookupService,
                [],
                issueDate,
                effectiveDate,
                cutoffMatches.GetValueOrDefault(abstractionLimitPointSub),
                FutureScheduleHelper.FutureScheduleStart(matches));
        }

        if (allIndividualGroups is [{ Limits.Count: 0 }])
        {
            allIndividualGroups.Clear();
        }

        foreach (var individualGroup in allIndividualGroups)
        {
            AbstractionLimitHelper.NullOutLimitLevelPointsAndPurposesIfRelevant(individualGroup, individualGroup.Limits);
        }

        return (
            TracedAggregates(licenceNumber, allAggregates),
            allIndividualGroups.ToArray(),
            allAggregateLinkedLicences.ToArray());
    }

    /// "Abstraction Point A and B" names two points but spells only the first out in full, so
    /// matching whole names binds A alone and the clause reads as covering one point. Anchored
    /// on a full name and limited to the list that follows it, so a bare "A" elsewhere in the
    /// clause - "A borehole not exceeding" - cannot bind anything.
    private static HashSet<string> GetPointsNamedByElidedList(
        string qualifierSearchText,
        PointOfAbstraction[] allPoints)
    {
        var bound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var documentPoint in allPoints)
        {
            // A one-word name is not safe to anchor on: "A" is an ordinary English word, so
            // "A borehole ... and 273 millimetres" would bind point A and whatever follows.
            if (string.IsNullOrEmpty(documentPoint.Name)
                || string.IsNullOrEmpty(documentPoint.Id)
                || !documentPoint.Name.Contains(' '))
            {
                continue;
            }

            var match = Regex.Match(
                qualifierSearchText,
                $@"(?<![\w-]){Regex.Escape(documentPoint.Name)}((?:\s*(?:,|and|&)\s*[A-Za-z0-9]+)+)",
                RegexOptions.IgnoreCase);

            if (!match.Success)
            {
                continue;
            }

            bound.Add(documentPoint.Id);

            foreach (Match token in Regex.Matches(match.Groups[1].Value, @"[A-Za-z0-9]+"))
            {
                if (token.Value.Equals("and", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var sibling = allPoints.FirstOrDefault(x =>
                    !string.IsNullOrEmpty(x.Id)
                    && !string.IsNullOrEmpty(x.Name)
                    && x.Name.Split(' ').Last().Equals(token.Value, StringComparison.OrdinalIgnoreCase));

                if (sibling != null)
                {
                    bound.Add(sibling.Id!);
                }
            }
        }

        return bound;
    }

    private static async Task GetAbstractionLimitsFromSectionAsync(
        LabelGroupResult abstractionLimitPointSub,
        string? headingQualifierText,
        string? licenceNumber,
        string? licenceVersionId,
        PointOfAbstraction[] allPoints,
        PurposeOfAbstraction[] allPurposes,
        NaldAbstractionData? naldDataLine,
        int regionCode,
        string sectionName,
        LookupConfiguration lookupConfiguration,
        List<AbstractionLimitGroup> allIndividualGroups,
        List<Aggregate> allAggregates,
        List<LinkedLicence> sectionLinkedLicences,
        Dictionary<string, object?> noneSchemaData,
        INaldDataLookupService naldDataLookupService,
        AbstractionLimitGroup[] previouslyFoundIndividualLimits,
        DateTime? issueDate,
        DateTime? effectiveDate,
        LabelGroupResult? cutoffMatch,
        int futureScheduleStart = int.MaxValue)
    {
        if (FutureScheduleHelper.IsInFutureSchedule(abstractionLimitPointSub, futureScheduleStart))
        {
            return;
        }

        var individualGroups = new List<AbstractionLimitGroup>();

        var limitPointTable = abstractionLimitPointSub.SubResults
            .FirstOrDefault(x => x.MatchedLabelName == "LimitPointTable");

        // NE0260034052 has one
        if (noneSchemaData.ContainsKey(TemplateFeatures.LimitPointsTable))
        {
            if (limitPointTable != null)
            {
                noneSchemaData[TemplateFeatures.LimitPointsTable] = true;
            }
        }
        else
        {
            noneSchemaData.Add(TemplateFeatures.LimitPointsTable, limitPointTable != null);
        }

        var linkReason = LinkReasonHelper.GetLinkReason([abstractionLimitPointSub], " "); // Text to find being a space is a bit of a hack
        
        var containedIn = new ContainedInInformation[]
        {
            new()
            {
                Source = InformationSource.Document,
                Direction = InformationDirection.Outgoing,
                SectionName = sectionName,
                LinkReason = linkReason,
                PageNumber = abstractionLimitPointSub.LabelStartPageNumber,
                LineNumber = abstractionLimitPointSub.LabelStartLineNumber
            }
        };

        var documentIdentifier = abstractionLimitPointSub.SubResults
            .FirstOrDefault(sr => sr.MatchedLabelName == "DocumentIdentifier")?
            .Text?
            .FirstOrDefault()?
            .Text;

        var containsLegalText = abstractionLimitPointSub.SubResults
            .Any(x => x.MatchedLabelName == "LegalText");

        var sectionReason = LinkReasonHelper.GetLinkReason([abstractionLimitPointSub], string.Empty);

        if (LinkReasonHelper.IsExcludedLinkReason(sectionReason))
        {
            return;
        }

        if (limitPointTable != null)
        {
            var tableLines = limitPointTable.Text!;

            foreach (var tableLine in tableLines)
            {
                var words = tableLine.Text.Split(' ');
                var abstractionPoint = words[0];
                var hourlyQuantity = words.Length >= 2 && double.TryParse(words[1], out var hourlyQuantityDbl)
                    ? hourlyQuantityDbl
                    : (double?)null;
                var dailyQuantity = words.Length >= 3 && double.TryParse(words[2], out var dailyQuantityDbl)
                    ? dailyQuantityDbl
                    : (double?)null;
                var yearlyQuantity = words.Length >= 4 && double.TryParse(words[3], out var yearlyQuantityDbl)
                    ? yearlyQuantityDbl
                    : (double?)null;
                var instantRate = words.Length >= 5 && double.TryParse(words[4], out var instantRateDbl)
                    ? instantRateDbl
                    : (double?)null;

                if (hourlyQuantity == null
                    || dailyQuantity == null
                    || yearlyQuantity == null
                    || instantRate == null)
                {
                    ConsoleHelper.WriteLine(
                        $"INFO - {nameof(AbstractionLicenceSchemaConverter)} - Table was not in the expected format. Skipping");
                    continue;
                }

                var points = new Point[]
                {
                    new()
                    {
                        Id = abstractionPoint,
                        IsImplicit = false
                    }
                };

                var lineAbstractionLimitGroup = new AbstractionLimitGroup
                {
                    Points = points,
                    Purposes = allPurposes
                        .Select(p => new Purpose
                        {
                            IsImplicit = true,
                            Id = p.Id,
                            Description = p.Description
                        })
                        .ToArray(),
                    DocumentIdentifier = documentIdentifier,
                    ContainsLegalText = containsLegalText,
                    Limits =
                    [
                        new()
                        {
                            Value = hourlyQuantity,
                            PeriodType = LimitPeriodType.PerHour,
                            Units = "cubic metres",
                            Points = points,
                            ContainedIn = containedIn
                        },
                        new()
                        {
                            Value = dailyQuantity,
                            PeriodType = LimitPeriodType.PerDay,
                            Units = "cubic metres",
                            Points = points,
                            ContainedIn = containedIn
                        },
                        new()
                        {
                            Value = yearlyQuantity,
                            PeriodType = LimitPeriodType.PerYear,
                            Units = "cubic metres",
                            Points = points,
                            ContainedIn = containedIn
                        },
                        new()
                        {
                            Value = instantRate,
                            PeriodType = LimitPeriodType.PerSecond,
                            Units = "litres",
                            Points = points,
                            ContainedIn = containedIn
                        }
                    ]
                };

                individualGroups.Add(lineAbstractionLimitGroup);
            }

            allIndividualGroups.AddRange(individualGroups);
            return;
        }

        var nextClauseStart = AggregateHelper.NextClauseStart(
            abstractionLimitPointSub.Text,
            abstractionLimitPointSub.SubResults
                .FirstOrDefault(sr => sr.MatchedLabelName == "DocumentIdentifier")?
                .Text?
                .FirstOrDefault()?
                .Text);

        var siblings = nextClauseStart == null
            ? abstractionLimitPointSub.SubResults
            : abstractionLimitPointSub.SubResults
                .Where(sr => AggregateHelper.IsBefore(
                    sr.LabelStartPageNumber,
                    sr.LabelStartLineNumber,
                    nextClauseStart.Value))
                .ToList();

        var purposeConditions = siblings
            .Where(x => x.MatchedLabelName is "PurposeCondition" or "PurposeConditionSingleLine")
            .ToList();

        var clauseLines = (abstractionLimitPointSub.Text ?? [])
            .Select(l => (l.PageNumber, l.LineNumber))
            .ToHashSet();

        // Bounding by the next clause's start instead is not enough: a heading typeset above the
        // number it belongs to sits inside the previous clause's span. Both arms fail open, since
        // a condition with no position would otherwise be dropped from every clause.
        var purposeConditionSub = purposeConditions
            .SelectMany(pc => pc.SubResults)
            .Where(x => x.MatchedLabelName is "PurposeConditionSub" or "PurposeConditionSingleLineSub")
            .Where(x => clauseLines.Count == 0
                        || x.Text?.FirstOrDefault() is not { } line
                        || clauseLines.Contains((line.PageNumber, line.LineNumber)))
            .ToList();

        var abstractionLimitPointSubText = string.Join(" ", (abstractionLimitPointSub.Text ?? [])
            .Where(l => nextClauseStart == null
                        || AggregateHelper.IsBefore(l.PageNumber, l.LineNumber, nextClauseStart.Value))
            .Select(l => l.Text));

        // The heading's words are matched but never merged into Text: NextClauseStart reads Text
        // to find where this clause ends, and a foreign clause number in it truncates everything.
        var qualifierSearchText = string.IsNullOrWhiteSpace(headingQualifierText)
            ? abstractionLimitPointSubText
            : abstractionLimitPointSubText + " " + headingQualifierText;

        var limitPurposes = purposeConditionSub.Count > 0
            ? purposeConditionSub
                .Select(pcs =>
                {
                    var text = FormattingHelper.CapitaliseFirstLetter(pcs.Text!.FirstOrDefault()?.Text);
                    var documentPurpose = allPurposes.FirstOrDefault(ap => ap.Id == text
                                                                           || ap.Description?.Equals(text,
                                                                               StringComparison
                                                                                   .InvariantCultureIgnoreCase) ==
                                                                           true);

                    if (documentPurpose == null)
                    {
                        return null;
                    }

                    var purpose = new Purpose
                    {
                        Id = documentPurpose.Id,
                        Description = documentPurpose.Description,
                        IsImplicit = false
                    };

                    return purpose;
                })
                .Where(p => p != null)
                .Select(p => p!)
                .GroupBy(x => x.Id)
                .Select(x => x.First())
                .ToList()
            : null;

        AggregateTraceHelper.PurposeSeed(
            licenceNumber, "purposeConditionSub", (limitPurposes ?? []).Select(x => x.Id));

        limitPurposes = CheckForGenericTransferPurpose(limitPurposes, abstractionLimitPointSubText);

        AggregateTraceHelper.PurposeSeed(
            licenceNumber, "afterTransferCheck", (limitPurposes ?? []).Select(x => x.Id));

        var namedByTrailingPhrase =
            LimitQualifierHelper.UniquelyNamedByTrailingPhrase(allPurposes, qualifierSearchText);

        var namedByLeadingPhrase =
            LimitQualifierHelper.UniquelyNamedByLeadingPhrase(allPurposes, qualifierSearchText);

        foreach (var documentPurpose in allPurposes)
        {
            var documentPurposeNameSet = !string.IsNullOrEmpty(documentPurpose.Description);
            var documentPurposeIdSet = !string.IsNullOrEmpty(documentPurpose.Id);

            var nameInSingleQuotes = $"'{documentPurpose.Description}'";
            var idInSingleQuotes = $"'{documentPurpose.Id}'";

            var textContainsPurposeName1 = documentPurposeNameSet &&
                                           qualifierSearchText.Contains(
                                               nameInSingleQuotes,
                                               StringComparison.OrdinalIgnoreCase);

            // A whole-word match, not a length threshold: a short purpose like "industry" must
            // bind, or its clause inherits every purpose implicitly and reads as an aggregate.
            // Not \b either - a hyphen is a word boundary, so "evaporative cooling" would match
            // inside "non-evaporative cooling" and bind both purposes to one clause.
            var textContainsPurposeName2 = documentPurposeNameSet
                                           && Regex.IsMatch(
                                               qualifierSearchText,
                                               $@"(?<![\w-]){Regex.Escape(documentPurpose.Description!)}(?![\w-])",
                                               RegexOptions.IgnoreCase);

            var textContainsPurposeId1 = documentPurposeIdSet &&
                                         qualifierSearchText.Contains(
                                             idInSingleQuotes,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPurposeId2 = documentPurposeIdSet
                                         && documentPurpose.Id?.Contains(')') == true
                                         && qualifierSearchText.Contains(
                                             documentPurpose.Id!,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPurposeId3 = documentPurposeIdSet
                                         && (LimitQualifierHelper.CitedByConditionNumber(
                                                 qualifierSearchText,
                                                 "purposes?",
                                                 documentPurpose.Id)
                                             || LimitQualifierHelper.CitedDirectly(
                                                 qualifierSearchText,
                                                 "purposes?",
                                                 documentPurpose.Id));

            var textContains = textContainsPurposeName1
                               || ReferenceEquals(documentPurpose, namedByTrailingPhrase)
                               || ReferenceEquals(documentPurpose, namedByLeadingPhrase)
                               || textContainsPurposeName2
                               || textContainsPurposeId1
                               || textContainsPurposeId2
                               || textContainsPurposeId3;

            AggregateTraceHelper.PurposeMatch(
                licenceNumber,
                documentPurpose.Id,
                ("name1", textContainsPurposeName1),
                ("trailingPhrase", ReferenceEquals(documentPurpose, namedByTrailingPhrase)),
                ("leadingPhrase", ReferenceEquals(documentPurpose, namedByLeadingPhrase)),
                ("name2", textContainsPurposeName2),
                ("id1", textContainsPurposeId1),
                ("id2", textContainsPurposeId2),
                ("id3", textContainsPurposeId3));

            var matchedDocumentPurpose = limitPurposes?
                .FirstOrDefault(lp => lp.Id?.Equals(documentPurpose.Id, StringComparison.OrdinalIgnoreCase) == true
                                      || lp.Id?.Equals(documentPurpose.Description,
                                          StringComparison.OrdinalIgnoreCase) == true
                                      || lp.Description?.Equals(documentPurpose.Description,
                                          StringComparison.OrdinalIgnoreCase) == true);

            var allPurposesContains = matchedDocumentPurpose != null;

            if (!textContains || allPurposesContains)
            {
                continue;
            }

            limitPurposes ??= [];
            limitPurposes.Add(new Purpose
            {
                Id = documentPurpose.Id,
                Description = documentPurpose.Description,
                IsImplicit = false
            });
        }

        var pointCondition = siblings
            .Where(x => x.MatchedLabelName is "PointCondition" or "PointConditionSingleLine")
            .ToList();

        var pointConditionSub = pointCondition
            .SelectMany(pc => pc.SubResults)
            .Where(x => x.MatchedLabelName is "PointConditionSub" or "PointConditionSingleLineSub")
            .ToList();

        var limitPoints = pointConditionSub.Count > 0
            ? pointConditionSub
                .Select(pcs =>
                    new Point
                    {
                        Id = pcs.Text!.FirstOrDefault()?.Text,
                        IsImplicit = false
                    })
                .GroupBy(x => x.Id)
                .Select(x => x.First())
                .Where(p => allPoints.Any(ap => ap.Id == p.Id))
                .ToList()
            : null;

        var elidedPointIds = GetPointsNamedByElidedList(qualifierSearchText, allPoints);

        foreach (var documentPoint in allPoints)
        {
            var documentPointNameSet = !string.IsNullOrEmpty(documentPoint.Name);
            var nameInSingleQuotes = $"'{documentPoint.Name}'";
            var abstractionPointExplicit = $"Abstraction Point {documentPoint.Id}";
            var abstractionPointInQuotesExplicit = $"Abstraction Point '{documentPoint.Id}'";
            var abstractionPointExplicitAlt = !string.IsNullOrEmpty(documentPoint.AltId)
                ? $"Abstraction Point {documentPoint.AltId}"
                : "[NEVER_FIND_THIS]";
            var abstractionPointInQuotesExplicitAlt = !string.IsNullOrEmpty(documentPoint.AltId)
                ? $"Abstraction Point '{documentPoint.AltId}'"
                : "[NEVER_FIND_THIS]";

            var textContainsPointName1 = documentPointNameSet &&
                                         qualifierSearchText.Contains(
                                             nameInSingleQuotes,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName2 = documentPointNameSet &&
                                         qualifierSearchText.Contains(
                                             abstractionPointExplicit,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName3 = documentPointNameSet &&
                                         qualifierSearchText.Contains(
                                             abstractionPointExplicitAlt,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName4 = documentPointNameSet &&
                                         qualifierSearchText.Contains(
                                             abstractionPointInQuotesExplicit,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName5 = documentPointNameSet &&
                                         qualifierSearchText.Contains(
                                             abstractionPointInQuotesExplicitAlt,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName6 = documentPointNameSet &&
                                         documentPoint.Name!.Length > 10 &&
                                         qualifierSearchText.Contains(
                                             documentPoint.Name!,
                                             StringComparison.OrdinalIgnoreCase);

            // A limit can name a point by the label inside its own description - "Abstraction
            // Points 1 (The Ings) and 2 (the Pond)" - neither the condition number nor the marker.
            var descriptionLabel = LimitQualifierHelper.PointLabelFromDescription(documentPoint.Description);

            var textContainsPointName7 = descriptionLabel != null
                                         && qualifierSearchText.Contains(
                                             descriptionLabel,
                                             StringComparison.OrdinalIgnoreCase);

            var textContainsPointName8 = LimitQualifierHelper.CitedByConditionNumber(
                qualifierSearchText,
                "points?",
                documentPoint.Id);

            // "From point of abstraction 2.1:" names a point with no "condition" keyword for
            // CitedByConditionNumber to anchor on. Purposes bind through both matchers.
            var textContainsPointName9 = LimitQualifierHelper.CitedDirectly(
                qualifierSearchText,
                "points?",
                documentPoint.Id);

            var textContainsPoint = textContainsPointName1
                                    || (documentPoint.Id != null && elidedPointIds.Contains(documentPoint.Id))
                                    || textContainsPointName2
                                    || textContainsPointName3
                                    || textContainsPointName4
                                    || textContainsPointName5
                                    || textContainsPointName6
                                    || textContainsPointName7
                                    || textContainsPointName8
                                    || textContainsPointName9;

            if (!textContainsPoint
                || LimitQualifierHelper.AlreadyBoundToClause(limitPoints, allPoints, documentPoint))
            {
                continue;
            }

            limitPoints ??= [];
            limitPoints.Add(new Point
            {
                Id = documentPoint.Id,
                IsImplicit = false
            });
        }

        var wordedAsAggregateButAllPurposes =
            abstractionLimitPointSubText.Contains("The aggregate quantity", StringComparison.OrdinalIgnoreCase)
            && abstractionLimitPointSubText.Contains("for all purposes", StringComparison.OrdinalIgnoreCase)
            || (abstractionLimitPointSubText.Contains("for the purposes of", StringComparison.OrdinalIgnoreCase)
                && allPurposes.Length > 1
                && limitPurposes?.Count == allPurposes.Length);

        var textSuggestsIsAggregate =
            (abstractionLimitPointSubText.Contains("The aggregate quantity", StringComparison.OrdinalIgnoreCase)
             && !wordedAsAggregateButAllPurposes)
            || abstractionLimitPointSubText.Contains("The quantities detailed below are in aggregate",
                StringComparison.OrdinalIgnoreCase)
            || abstractionLimitPointSubText.Contains("quantity equal to the difference between",
                StringComparison.OrdinalIgnoreCase)
            || abstractionLimitPointSubText.Contains("under this licence and licence number",
                StringComparison.OrdinalIgnoreCase)
            || abstractionLimitPointSubText.Contains("In aggregate with licence", StringComparison.OrdinalIgnoreCase);

        var textIsMisleadinglyWordedAsAggregate =
            abstractionLimitPointSubText.Contains("In aggregate from both sources", StringComparison.OrdinalIgnoreCase);

        if (textIsMisleadinglyWordedAsAggregate)
        {
            textSuggestsIsAggregate = false;
        }

        var datePurposesTimePeriods = siblings
            .Where(sibling => sibling.MatchedLabelName == "DatePurposeRough")
            .ToList(); // E.g. Jan, Feb etc..

        var timeCutoff = LimitPeriodHelper.GetTimeCutoff(cutoffMatch);

        // A DateOnly naming both ends is a range, which GetTimeCutoff declines. Periods otherwise
        // come only from DatePurposeRough (month names), so without this the phrase reaches
        // neither field: NE/023/0001/019 condition 9.2 is "Between 01 June and 31 July inclusive".
        var dateOnlyPeriod = LimitPeriodHelper.GetTimePeriod(cutoffMatch);

        if (AggregateTraceHelper.IsEnabledFor(licenceNumber))
        {
            var clauseLineSpan = abstractionLimitPointSub.Text is { Count: > 0 } traceLines
                ? $"p{traceLines[0].PageNumber}l{traceLines[0].LineNumber}"
                  + $"..p{traceLines[^1].PageNumber}l{traceLines[^1].LineNumber}"
                : null;

            AggregateTraceHelper.Cutoff(
                licenceNumber,
                abstractionLimitPointSub.SubResults
                    .FirstOrDefault(sr => sr.MatchedLabelName == "DocumentIdentifier")?
                    .Text?
                    .FirstOrDefault()?
                    .Text,
                clauseLineSpan,
                nextClauseStart,
                abstractionLimitPointSub.SubResults
                    .Where(sr => sr.MatchedLabelName == "DateOnly")
                    .Select(sr => (
                        sr.LabelStartPageNumber,
                        sr.LabelStartLineNumber,
                        (string?)string.Join(" ", (sr.Text ?? []).Select(l => l.Text)),
                        nextClauseStart == null
                        || AggregateHelper.IsBefore(
                            sr.LabelStartPageNumber,
                            sr.LabelStartLineNumber,
                            nextClauseStart.Value))),
                timeCutoff == null
                    ? null
                    : $"{timeCutoff.CutoffType}/{timeCutoff.Date}");
        }

        var valueResults = siblings
            .Where(sibling => !string.IsNullOrEmpty(sibling.MatchedLabelRelatedName))
            .ToList();

        if (limitPurposes is { Count: > 1 })
        {
            limitPurposes = LimitQualifierHelper.WithoutPurposesOnlyMatchedInsideAnother(
                limitPurposes, qualifierSearchText);
        }

        var multiplePointsSpecified = limitPoints?.Count > 1;
        var thisLimitedByPoints = multiplePointsSpecified && limitPoints!.Count != allPoints.Length;

        var multiplePurposesSpecified = limitPurposes?.Count > 1;
        var thisLimitedByPurpose = multiplePurposesSpecified && limitPurposes!.Count != allPurposes.Length;

        var othersLimitedByPurpose = allIndividualGroups.Any(g =>
            g.Purposes?.Count(p => p.IsImplicit != true) > 0
            && g.Purposes?.Count(p => p.IsImplicit != true) != allPurposes.Length);

        var containsUnderThisLicenceText =
            abstractionLimitPointSubText.Contains("under this licence")
            || abstractionLimitPointSubText.Contains("under the licence");

        // Need to see if there are any limits that were for a single point or purpose and this has
        // multiple points or purposes
        var alreadyHadSpecificLimitsForAPointOrPurpose = allIndividualGroups.Any(ig =>
            ig.Purposes?.Length < allPurposes.Length
            || ig.Points?.Length < allPoints.Length);

        var countPurposesAppliesTo = limitPurposes?.Count ?? allPurposes.Length;
        var countPointsAppliesTo = limitPoints?.Count ?? allPoints.Length;

        var lessSpecificThenPrevious = alreadyHadSpecificLimitsForAPointOrPurpose
                                       && allIndividualGroups.Any(ig => countPurposesAppliesTo > ig.Purposes?.Length
                                                                        || countPointsAppliesTo > ig.Points?.Length);

        var meetsAggregateConditions =
            // "the aggregate quantity ... under this licence" states the aggregate outright, so it
            // does not also have to be less specific than a clause before it. Dropping that term
            // trades clause-numbered recall 98% for 81% against about two points of precision.
            (textSuggestsIsAggregate
             && (thisLimitedByPoints
                 || thisLimitedByPurpose
                 || containsUnderThisLicenceText))
            || (multiplePurposesSpecified && othersLimitedByPurpose);


        // We are limited by points or purposes - its an aggregate
        if (!meetsAggregateConditions)
        {
            if (limitPoints?.Count > 1 && limitPoints.Count < allPoints.Length)
            {
                meetsAggregateConditions = true;
            }

            if (limitPurposes?.Count > 1 && limitPurposes.Count < allPurposes.Length)
            {
                meetsAggregateConditions = true;
            }
        }

        var linkedLicenceNumbers1 = siblings
            .Where(sibling => sibling.MatchedLabelName == "LinkedLicenceNumber")
            .ToList();

        var linkedLicenceNumbers = new List<LinkedLicence>();

        foreach (var linkedLicenceNumber in linkedLicenceNumbers1)
        {
            var condition = (Condition?)null; // TODO

            var (scrapedLicenceNumber, naldLicenceNumber, naldLicenceType) =
                GetNaldLicenceNumberAndType(linkedLicenceNumber);

            var dmsFileDataTask = lookupConfiguration.DmsLookupService.GetDmsFileDataAsync(
                scrapedLicenceNumber,
                lookupConfiguration.CacheService);

            var (regionId, naldDataLicenceNumber, licenceType, licenceStatus) = await GetNaldLicenceDataAsync(
                naldLicenceNumber,
                scrapedLicenceNumber,
                naldLicenceType,
                regionCode,
                naldDataLookupService);

            var dmsFileData = await dmsFileDataTask;

            linkedLicenceNumbers.Add(new LinkedLicence
            {
                LicenceNumber = naldDataLicenceNumber,
                RegionId = regionId,
                RawScrapedLicenceNumber = scrapedLicenceNumber,
                DmsPermitNumber = dmsFileData?.PermitNumber,
                DmsPath = dmsFileData?.DmsPath,
                Filename = dmsFileData?.DestinationFileName,
                NaldStatus = licenceStatus,
                LicenceType = licenceType,
                Condition = condition,
                IsBecauseOfAggregate = meetsAggregateConditions,
                ContainedIn =
                [
                    new ContainedInInformation
                    {
                        Source = InformationSource.Document,
                        Direction = InformationDirection.Outgoing,
                        SectionName = sectionName,
                        LinkReason = LinkReasonHelper.GetLinkReason([abstractionLimitPointSub],
                            linkedLicenceNumber.Text?.FirstOrDefault()?.Text),
                        LineNumber = linkedLicenceNumber.LabelStartLineNumber,
                        PageNumber = linkedLicenceNumber.LabelStartPageNumber,
                        DocumentIdentifier = documentIdentifier
                    }
                ]
            });
        }

        linkedLicenceNumbers = linkedLicenceNumbers
            .Where(linkedLicence =>
                FormattingHelper.IsValidLicenceNumber(
                    linkedLicence.LicenceNumber!,
                    regionCode) != false)
            .Where(linkedLicence =>
                !LicenceHelper.ContainsOther(
                    licenceNumber,
                    linkedLicence.LicenceNumber,
                    regionCode))
            .ToList();
        
        const string shallNotExceedTheQuantityAuthorisedToBeAbstractedUnderThisLicence
            = "shall not exceed the quantity authorised to be abstracted under this licence";

        var shouldCopyIndividualValues = abstractionLimitPointSubText.Contains(
            shallNotExceedTheQuantityAuthorisedToBeAbstractedUnderThisLicence
            , StringComparison.OrdinalIgnoreCase);

        if (shouldCopyIndividualValues)
        {
            var allLicenceNumbers = linkedLicenceNumbers
                .Select(ll => ll.LicenceNumber!)
                .ToArray();

            var licenceNumbersRaw = allLicenceNumbers
                .Distinct()
                .ToArray();

            if (licenceNumbersRaw.Length != allLicenceNumbers.Length)
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(AbstractionLicenceSchemaConverter)} - dropped "
                    + $"{allLicenceNumbers.Length - licenceNumbersRaw.Length} duplicate "
                    + $"linked licence(s) for {licenceNumber}");
            }

            LinkedLicenceAssertions.AssertNoDuplicateLinkedLicences(licenceNumbersRaw);
            
            allAggregates.AddRange(
                previouslyFoundIndividualLimits
                    .Select(previouslyFoundIndividualLimit =>
                        new Aggregate
                        {
                            PrimaryType = PrimaryType.LicenceToLicence,
                            LinkedLicences = licenceNumbersRaw,
                            SourceLicenceNumber = licenceNumber,
                            SourceLicenceVersionId = licenceVersionId,
                            NaldType = AggregateHelper.GetNaldType(naldDataLine),
                            Limits = previouslyFoundIndividualLimit.Limits
                                .Select(l => l.Clone())
                                .ToList(),
                            Points = previouslyFoundIndividualLimit.Points,
                            Purposes = previouslyFoundIndividualLimit.Purposes,
                            IsExplicitlyAggregate = true,
                            ContainsLegalText = containsLegalText
                        }
                    )
            );

            return;
        }

        var abstractionLinkedLicences = linkedLicenceNumbers
            .Where(lln => lln.ContainedIn?.Any(ci => !LinkReasonHelper.IsExcludedLinkReason(ci.LinkReason)) == true)
            .ToList();
        
        var hasLinkedLicenceNumber = abstractionLinkedLicences.Count > 0;
        var isAggregate = hasLinkedLicenceNumber || meetsAggregateConditions;

        AggregateTraceHelper.Vocabulary(
            licenceNumber,
            allPoints.Select(x => (x.Id, x.Name)),
            allPurposes.Select(x => (x.Id, x.Description)));

        AggregateTraceHelper.Clause(
            licenceNumber,
            string.Join(" | ", (abstractionLimitPointSub.Text ?? []).Select(t => t.Text)),
            (limitPoints ?? []).Select(x => x.Id),
            (limitPurposes ?? []).Select(x => x.Id),
            allPoints.Length,
            allPurposes.Length,
            textSuggestsIsAggregate,
            isAggregate);

        if (isAggregate)
        {
            foreach (var linkedLicenceNumber in linkedLicenceNumbers)
            {
                linkedLicenceNumber.IsBecauseOfAggregate = true;
            }
        }

        if (limitPoints == null || limitPoints.Count == 0)
        {
            limitPoints = allPoints
                .Select(p => new Point
                {
                    Id = p.Id,
                    Description = !string.IsNullOrEmpty(p.Id) ? null : p.Description,
                    IsImplicit = true
                })
                .ToList();
        }

        if (limitPurposes == null || limitPurposes.Count == 0)
        {
            limitPurposes = allPurposes
                .Select(p => new Purpose
                {
                    Id = p.Id,
                    Description = !string.IsNullOrEmpty(p.Id) ? null : p.Description,
                    IsImplicit = true
                })
                .ToList();
        }

        if (timeCutoff != null && !isAggregate)
        {
            individualGroups.Add(new AbstractionLimitGroup
            {
                TimeCutoff = timeCutoff,
                DocumentIdentifier = documentIdentifier,
                Limits = [],
                Points = limitPoints.ToArray(),
                Purposes = limitPurposes.ToArray(),
                ContainsLegalText = containsLegalText
            });
        }
        else if (dateOnlyPeriod != null && !isAggregate)
        {
            individualGroups.Add(new AbstractionLimitGroup
            {
                TimePeriod = dateOnlyPeriod,
                DocumentIdentifier = documentIdentifier,
                Limits = [],
                Points = limitPoints.ToArray(),
                Purposes = limitPurposes.ToArray(),
                ContainsLegalText = containsLegalText
            });
        }
        else if (datePurposesTimePeriods.Count >= 1)
        {
            individualGroups.Add(new AbstractionLimitGroup
            {
                Limits = [],
                Points = limitPoints.ToArray(),
                Purposes = limitPurposes.ToArray(),
                DocumentIdentifier = documentIdentifier,
                ContainsLegalText = containsLegalText
            });

            foreach (var datePurpose in datePurposesTimePeriods)
            {
                individualGroups.Add(new AbstractionLimitGroup
                {
                    TimePeriod = LimitPeriodHelper.GetTimePeriod(datePurpose),
                    DocumentIdentifier = documentIdentifier,
                    Limits = [],
                    Points = limitPoints?.ToArray(),
                    Purposes = limitPurposes?.ToArray(),
                    ContainsLegalText = containsLegalText
                });
            }
        }
        else if (allIndividualGroups.Count == 0 && individualGroups.Count == 0)
        {
            // Add a group
            individualGroups.Add(new AbstractionLimitGroup
            {
                Limits = [],
                DocumentIdentifier = documentIdentifier,
                Points = limitPoints.ToArray(),
                Purposes = limitPurposes.ToArray(),
                ContainsLegalText = containsLegalText
            });
        }
        else if (individualGroups.Count == 0)
        {
            individualGroups.Add(allIndividualGroups[0]);
        }

        var isExcludedLinkReason = LinkReasonHelper.IsExcludedLinkReason(linkReason);
        
        var relatedNamesDict = new Dictionary<string, int>();
        var aggregateAbstractionLimits = new List<AbstractionLimit>();

        var newValueResults = new List<LabelGroupResult>();

        if (!isExcludedLinkReason)
        {
            // Work out the best match when a value found for multiple lines
            foreach (var valueResult in valueResults)
            {
                var allDuplicates = valueResults
                    .Where(vr => vr.Text?.FirstOrDefault()?.Text == valueResult.Text?.FirstOrDefault()?.Text
                                 && vr.LabelStartPageNumber == valueResult.LabelStartPageNumber
                                 && vr.LabelStartLineNumber == valueResult.LabelStartLineNumber)
                    .Select(vr => (vr, siblings.FirstOrDefault(sibling =>
                        sibling.MatchedLabelName == vr.MatchedLabelRelatedName)))
                    .ToList();

                var bestResult = allDuplicates
                    .OrderBy(vrg =>
                    {
                        var lineDiff = vrg.Item2?.LabelStartLineNumber - vrg.vr.LabelStartLineNumber;

                        // If just after it talks about it being over 5 years, prefer that match
                        if (vrg.vr.MatchedLabelName == "Per5YearValue" && lineDiff <= 1)
                        {
                            return -1;
                        }

                        return lineDiff == 0 ? 0 : 1;
                    })
                    .First();

                if (!newValueResults.Contains(bestResult.vr))
                {
                    newValueResults.Add(bestResult.vr);
                }
            }

            valueResults = newValueResults;

            foreach (var valueResult in valueResults)
            {
                if (!double.TryParse(valueResult.Text?.FirstOrDefault()?.Text, out var number))
                {
                    continue;
                }

                if (!relatedNamesDict.TryAdd(valueResult.MatchedLabelRelatedName!, 0))
                {
                    relatedNamesDict[valueResult.MatchedLabelRelatedName!] += 1;
                }

                var allUnits = siblings?
                    .Where(sibling =>
                        sibling.MatchedLabelName == valueResult.MatchedLabelRelatedName)
                    .ToList();

                var unitPosition = relatedNamesDict[valueResult.MatchedLabelRelatedName!];

                var units = allUnits!.Count > unitPosition
                    ? allUnits[unitPosition]
                        .Text?
                        .FirstOrDefault()?
                        .Text
                    : null;

                // We can't give a value that has no units (this fixes an issue on 12100068)
                if (string.IsNullOrEmpty(units))
                {
                    continue;
                }

                var text = valueResult.MatchedLabelTextFirstLine;

                var abstractionLimit = new AbstractionLimit
                {
                    PeriodType = LimitPeriodHelper.ToLimitPeriodType(text),
                    Value = number,
                    Units = units,
                    Points = limitPoints?.ToArray(),
                    Purposes = limitPurposes?.ToArray(),
                    ContainedIn = containedIn
                };

                if (isAggregate)
                {
                    aggregateAbstractionLimits.Add(abstractionLimit);
                    continue;
                }

                var pos = GetPositionRelativeToDateLines(datePurposesTimePeriods, valueResult);
                var individualGroup = individualGroups[pos];

                var groupPointsStr = individualGroup.Points?.Count(p => p.IsImplicit != true) > 0
                    ? string.Join(',', individualGroup.Points.Select(p => p.Id))
                    : string.Empty;

                var limitPointsStr = abstractionLimit.Points?.Count(p => p.IsImplicit != true) > 0
                    ? string.Join(',', abstractionLimit.Points.Select(p => p.Id))
                    : string.Empty;

                var groupPurposesStr = individualGroup.Purposes?.Count(p => p.IsImplicit != true) > 0
                    ? string.Join(',', individualGroup.Purposes.Select(p => p.Id))
                    : string.Empty;

                var limitPurposesStr = abstractionLimit.Purposes?.Count(p => p.IsImplicit != true) > 0
                    ? string.Join(',', abstractionLimit.Purposes.Select(p => p.Id))
                    : string.Empty;

                if (individualGroup.Limits.Count > 0
                    && (groupPointsStr != limitPointsStr
                        || groupPurposesStr != limitPurposesStr
                        || documentIdentifier != individualGroup.DocumentIdentifier))
                {
                    individualGroup = individualGroups.FirstOrDefault(ig =>
                    {
                        groupPointsStr = ig.Points?.Count(p => p.IsImplicit != true) > 0
                            ? string.Join(',', ig.Points.Select(p => p.Id))
                            : string.Empty;

                        groupPurposesStr = ig.Purposes?.Count(p => p.IsImplicit != true) > 0
                            ? string.Join(',', ig.Purposes.Select(p => p.Id))
                            : string.Empty;

                        return groupPointsStr == limitPointsStr
                               && groupPurposesStr == limitPurposesStr
                               && ig.DocumentIdentifier == documentIdentifier;
                    });

                    if (individualGroup == null)
                    {
                        individualGroup = new AbstractionLimitGroup
                        {
                            Points = abstractionLimit.Points,
                            Purposes = abstractionLimit.Purposes,
                            Limits = [],
                            DocumentIdentifier = documentIdentifier,
                            ContainsLegalText = containsLegalText
                        };

                        individualGroups.Add(individualGroup);
                    }
                }

                individualGroup.Limits.Add(abstractionLimit);
            }
        }

        var notIncludedList = new List<AbstractionLimitGroup>();

        foreach (var individualGroup in individualGroups)
        {
            if (allIndividualGroups.Contains(individualGroup))
            {
                continue;
            }

            notIncludedList.Add(individualGroup);
        }

        if (!isExcludedLinkReason)
        {
            allIndividualGroups.AddRange(
                notIncludedList.Where(grp => grp.Limits.Count > 0));
        }

        if (aggregateAbstractionLimits.Count == 0)
        {
            foreach (var linkedLicenceNumber in linkedLicenceNumbers)
            {
                linkedLicenceNumber.IsBecauseOfAggregate = false;
            }

            sectionLinkedLicences.AddRange(linkedLicenceNumbers);
            return;
        }

        const string noneDigitAggregateKey = "Plus a quantity equal to the";
        var containsVagueValue = abstractionLimitPointSubText.Contains(
            noneDigitAggregateKey,
            StringComparison.OrdinalIgnoreCase);

        if (containsVagueValue)
        {
            var abstractionLimitPointSubTemp = abstractionLimitPointSubText.Replace(
                noneDigitAggregateKey,
                "±",
                StringComparison.OrdinalIgnoreCase);

            var parts = abstractionLimitPointSubTemp.Split('±');

            if (parts.Length >= 2)
            {
                var untilDot = parts[1].Split('.')[0];
                var fullLine = $"{noneDigitAggregateKey} {untilDot}";

                foreach (var limit in aggregateAbstractionLimits)
                {
                    limit.ValueAdditionalText = fullLine;
                }
            }
        }

        var pointsLoop = aggregateAbstractionLimits.First().Points;
        var purposesLoop = aggregateAbstractionLimits.First().Purposes;
        var timePeriod = LimitPeriodHelper.GetTimePeriod(
            siblings?.FirstOrDefault(s => s.MatchedLabelName == "DateOnly"));

        var aggregateLinkedLicencesWithoutFollowOns = abstractionLinkedLicences
            .GroupBy(lln => lln.LicenceNumber!)
            .Select(lln => lln.First())
            .ToArray();

        var completeAggregateLinkedLicencesIncludingFollowOns = new List<LinkedLicence>();
        var issuedAggregateLinkedLicences = new List<LinkedLicence>();
        
        int preDeDupeCount;
        
        foreach (var aggregateLinkedLicence in aggregateLinkedLicencesWithoutFollowOns)
        {
            completeAggregateLinkedLicencesIncludingFollowOns.Add(aggregateLinkedLicence);
            issuedAggregateLinkedLicences.Add(aggregateLinkedLicence);

            var (hasSuccessor, history) =
                lookupConfiguration.LicenceNumberService.AnyNewerLicenceNumber(aggregateLinkedLicence
                    .LicenceNumber);

            if (!hasSuccessor)
            {
                continue;
            }

            var extendedHistory = ExtendedHistory(aggregateLinkedLicence, history);

            var followOns = history
                .SelectMany(h => h.FollowOnLicenceNumbers)
                .ToList();

            foreach (var followOn in followOns)
            {
                LinkedLicence? clonedLinkedLicence = null;
                
                if (aggregateLinkedLicencesWithoutFollowOns.All(ll => ll.LicenceNumber != followOn))
                {
                    clonedLinkedLicence = await FollowOnStringToLinkedLicenceAsync(
                        aggregateLinkedLicence,
                        followOn,
                        lookupConfiguration,
                        regionCode,
                        naldDataLookupService,
                        extendedHistory);

                    ContainedInHelper.AddFollowOnContainedIns(clonedLinkedLicence, clonedLinkedLicence);
                    completeAggregateLinkedLicencesIncludingFollowOns.Add(clonedLinkedLicence);
                }

                if (!containsLegalText)
                {
                    continue;
                }

                if (clonedLinkedLicence == null)
                {
                    clonedLinkedLicence = await FollowOnStringToLinkedLicenceAsync(
                        aggregateLinkedLicence,
                        followOn,
                        lookupConfiguration,
                        regionCode,
                        naldDataLookupService,
                        extendedHistory);

                    ContainedInHelper.AddFollowOnContainedIns(clonedLinkedLicence, clonedLinkedLicence);
                }
                else
                {
                    clonedLinkedLicence = clonedLinkedLicence.Clone();
                }

                issuedAggregateLinkedLicences.Add(clonedLinkedLicence);
            }

            preDeDupeCount = completeAggregateLinkedLicencesIncludingFollowOns.Count;
            
            // Extracting the same linked licence twice is not grounds to lose the whole licence, and
            // the guard below is deliberate and tested - so dedupe here rather than weakening it.
            completeAggregateLinkedLicencesIncludingFollowOns = completeAggregateLinkedLicencesIncludingFollowOns
                .GroupBy(lln => lln.LicenceNumber!)
                .Select(lln => lln.First())
                .ToList();
            
            if (completeAggregateLinkedLicencesIncludingFollowOns.Count != preDeDupeCount)
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(AbstractionLicenceSchemaConverter)} - dropped "
                    + $"{preDeDupeCount - completeAggregateLinkedLicencesIncludingFollowOns.Count} duplicate "
                    + $"linked licence(s) for {licenceNumber}");
            }
        }
        
        preDeDupeCount = completeAggregateLinkedLicencesIncludingFollowOns.Count;

        // Extracting the same linked licence twice is not grounds to lose the whole licence, and
        // the guard below is deliberate and tested - so dedupe here rather than weakening it.
        aggregateLinkedLicencesWithoutFollowOns = aggregateLinkedLicencesWithoutFollowOns
            .GroupBy(lln => lln.LicenceNumber!)
            .Select(lln => lln.First())
            .ToArray();
        
        if (aggregateLinkedLicencesWithoutFollowOns.Length != preDeDupeCount)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(AbstractionLicenceSchemaConverter)} - dropped "
                + $"{preDeDupeCount - aggregateLinkedLicencesWithoutFollowOns.Length} duplicate "
                + $"linked licence(s) for {licenceNumber}");
        }

        var aggregateLinkedLicencesWithoutFollowOnsStrings = aggregateLinkedLicencesWithoutFollowOns
            .Select(ll => ll.LicenceNumber!)
            .ToArray();
        
        var aggregateLinkedLicencesIncludingFollowOnsStrings = completeAggregateLinkedLicencesIncludingFollowOns
            .Select(ll => ll.LicenceNumber!)
            .ToArray();

        var linkedLicencesToUse = containsLegalText
            ? aggregateLinkedLicencesIncludingFollowOnsStrings.Length > 0 ? aggregateLinkedLicencesIncludingFollowOnsStrings : null
            : aggregateLinkedLicencesWithoutFollowOnsStrings.Length > 0 ? aggregateLinkedLicencesWithoutFollowOnsStrings : null;
        
        LinkedLicenceAssertions.AssertNoDuplicateLinkedLicences(linkedLicencesToUse);
        
        var lls = abstractionLinkedLicences.ToList();
        lls.Add(new LinkedLicence
        {
            LicenceNumber = licenceNumber
        });
        
        var licenceArray = lls
            .Select(ll => new Licence
            {
                LicenceNumber = new ValueWithConfidence<string> { Value = ll.LicenceNumber }
            })
            .ToArray();
        
        var completeAggregate = new Aggregate
        {
            LicenceSetId = abstractionLinkedLicences.Count > 0
                ? LicenceSet.GetLicenceSetId(licenceArray, LicenceSetType.LicencesGroupedByAbstractionLimits)
                : null,
            SourceLicenceNumber = licenceNumber,
            SourceLicenceVersionId = licenceVersionId,
            PrimaryType = abstractionLinkedLicences.Count >= 1
                ? PrimaryType.LicenceToLicence
                : PrimaryType.InLicence,
            NaldType = AggregateHelper.GetNaldType(naldDataLine),
            LinkedLicences = linkedLicencesToUse?.Length > 0 ? linkedLicencesToUse : null,
            Limits = aggregateAbstractionLimits,
            Points = pointsLoop?.ToArray() ?? [],
            Purposes = purposesLoop?.ToArray() ?? [],
            TimeCutoff = timeCutoff,
            TimePeriod = timePeriod,
            DocumentIdentifier = documentIdentifier,
            ContainsLegalText = containsLegalText,
            IssueDate = issueDate,
            EffectiveDate = effectiveDate
        };

        var aggregatePointsLength = completeAggregate.Points.Count(p => p.IsImplicit != true);

        // If there are no points, purposes or licences specified, then it
        // must mean it's relevant to all points and purposes
        if (aggregatePointsLength == 0
            && completeAggregate.Purposes.Length == 0
            && abstractionLinkedLicences.Count == 0)
        {
            completeAggregate.Points = allPoints.Select(Point (p) => p).ToArray();
            completeAggregate.Purposes = allPurposes.Select(Purpose (p) => p).ToArray();
        }

        if (aggregatePointsLength > 1)
        {
            completeAggregate.SubType = SubType.PointToPoint;
        }
        else if (completeAggregate.Purposes.Length > 1)
        {
            completeAggregate.SubType = SubType.PurposeToPurpose;
        }

        AbstractionLimitHelper.NullOutLimitLevelPointsAndPurposesIfRelevant(
            completeAggregate,
            aggregateAbstractionLimits);

        var issuedLicenceNumbers = issuedAggregateLinkedLicences.ToList();
        issuedLicenceNumbers.Add(new LinkedLicence
        {
            LicenceNumber = licenceNumber
        });

        licenceArray = issuedLicenceNumbers.Select(iln =>
            new Licence
            {
                LicenceNumber = new ValueWithConfidence<string>
                {
                    Value = iln.LicenceNumber
                }
            }).ToArray();
        
        var issuedAggregate = completeAggregate.Clone();
        issuedAggregate.IsAsIssued = true;
        issuedAggregate.LicenceSetId = issuedAggregateLinkedLicences.Count > 0
            ? LicenceSet.GetLicenceSetId(licenceArray, LicenceSetType.LicencesGroupedByAbstractionLimits)
            : null;
        issuedAggregate.LinkedLicences = issuedAggregateLinkedLicences.Count > 0
            ? issuedAggregateLinkedLicences.Select(ll => ll.LicenceNumber!).ToArray()
            : null;
        
        if (!isExcludedLinkReason)
        {
            // We don't want it repeated twice if they are identical
            if (completeAggregate.Id != issuedAggregate.Id)
            {
                allAggregates.Add(completeAggregate);
            }

            allAggregates.Add(issuedAggregate);
        }

        sectionLinkedLicences.AddRange(aggregateLinkedLicencesWithoutFollowOns);
    }

    private static int GetPositionRelativeToDateLines(
        List<LabelGroupResult>? dateLines,
        LabelGroupResult line)
    {
        if (dateLines == null || dateLines.Count == 0)
        {
            return 0;
        }

        if (line.MatchedLabelName == "PerYearValue")
        {
            return 0;
        }

        var match = dateLines
            .OrderBy(matchLineNumber =>
            {
                var diff = matchLineNumber.LabelStartLineNumber - line.LabelStartLineNumber;

                if (0 > diff)
                {
                    return int.MaxValue;
                }

                return diff;
            })
            .First();

        return dateLines.IndexOf(match) + 1;
    }

    private static List<Purpose>? CheckForGenericTransferPurpose(
        List<Purpose>? limitPurposes,
        string abstractionLimitPointSubText)
    {
        const string forThePurposeOfTransferGeneric = "for the purpose of transfer shall";

        if ((limitPurposes == null || limitPurposes.Count == 0)
            && abstractionLimitPointSubText.Contains(forThePurposeOfTransferGeneric,
                StringComparison.OrdinalIgnoreCase))
        {
            return
            [
                new Purpose
                {
                    Id = "Transfer",
                    Description = "Transfer",
                    IsImplicit = false
                }
            ];
        }

        return limitPurposes;
    }
    
    private static MeanOfAbstraction[] GetMeansOfAbstraction(
        List<LabelGroupResult> matches,
        ref Dictionary<string, object?> noneSchemaData)
    {
        var meansResult = DataHelper.GetFirstMatchByLabelGroup(matches, "MeansOfAbstraction");
        var returnList = new List<MeanOfAbstraction>();

        if (meansResult == null)
        {
            return returnList.ToArray();
        }

        if (meansResult.Confidence != null)
        {
            noneSchemaData.Add("Confidence:MeansOfAbstraction", meansResult.Confidence);
        }

        var containedIn = new ContainedInInformation
        {
            Source = InformationSource.Document,
            PageNumber = meansResult.LabelStartPageNumber,
            LineNumber = meansResult.LabelStartLineNumber
        };

        foreach (var meanResult in meansResult.SubResults)
        {
            var textWithoutNumber = meanResult.SubResults
                .FirstOrDefault(subResult => subResult.MatchedLabelName == "TextWithoutNumber")?
                .Text?
                .Select(t => t.Text);

            var meansPointTable = DataHelper.GetFirstMatchByLabel(meanResult.SubResults, "MeanPointTable");

            // NE0260034052 has one
            if (noneSchemaData.ContainsKey(TemplateFeatures.MeansPointsTable))
            {
                if (meansPointTable != null)
                {
                    noneSchemaData[TemplateFeatures.MeansPointsTable] = true;
                }
            }
            else
            {
                noneSchemaData.Add(TemplateFeatures.MeansPointsTable, meansPointTable != null);
            }

            var meanIdResult = DataHelper.GetFirstMatchByLabel(meanResult.SubResults, "MeanId");

            if (textWithoutNumber == null && meanIdResult == null)
            {
                continue;
            }

            var description = textWithoutNumber != null
                ? string.Join('\n', textWithoutNumber)
                : null;

            var documentSectionNumber = DataHelper.GetFirstLineTextFromMatch(meanIdResult);

            var perSecondUnits = DataHelper.GetTextFromFirstMatchByLabel(
                meanResult.SubResults,
                "PerSecondUnitsMeans");

            var perSecondValueString = DataHelper.GetTextFromFirstMatchByLabel(
                meanResult.SubResults,
                "PerSecondValueMeans");

            var perSecondValue = double.TryParse(perSecondValueString, out var valueResult)
                ? valueResult
                : (double?)null;

            var periodType = LimitPeriodType.Unknown;

            if (description?.Contains("second", StringComparison.OrdinalIgnoreCase) == true)
            {
                periodType = LimitPeriodType.PerSecond;
            }

            returnList.Add(new MeanOfAbstraction
            {
                Id = documentSectionNumber,
                Description = description,
                AbstractionLimit = perSecondValue != null
                    ? new AbstractionLimit
                    {
                        PeriodType = periodType,
                        Units = perSecondUnits,
                        Value = perSecondValue,
                        ContainedIn = [containedIn]
                    }
                    : null
            });
        }

        return returnList.ToArray();
    }

    private static PointOfAbstraction[] GetPoints(
        string sectionName,
        List<LabelGroupResult> matches,
        NaldAbstractionData? naldDataLine,
        ref Dictionary<string, object?> noneSchemaData)
    {
        noneSchemaData.Add($"Nald{sectionName}Data", naldDataLine?.Points ?? []);

        var pointsResults = DataHelper.GetFirstMatchByLabelGroup(matches, sectionName);
        var returnList = new List<PointOfAbstraction>();

        if (pointsResults == null)
        {
            return returnList.ToArray();
        }

        if (pointsResults.Confidence != null)
        {
            noneSchemaData.Add($"Confidence:{sectionName}", pointsResults.Confidence);
        }

        var naldPoints = naldDataLine?.Points
            .Select(point =>
                new NaldPointData
                {
                    Id = point.PointId.ToString(),
                    Name = point.PointName,
                    NationalGridReferences = point.NationalGridReferences.Select(n =>
                        new NationalGridReference
                        {
                            ReferenceIndex = n.ReferenceIndex,
                            Sheet = n.Sheet,
                            East = n.East,
                            North = n.North
                        }).ToList(),
                    CartesianReferences = point.CartesianReferences.Select(c =>
                        new CartesianReference
                        {
                            ReferenceIndex = c.ReferenceIndex,
                            East = c.East,
                            North = c.North
                        }).ToList(),
                    NaldPurposeIds = point.PurposeIds
                })
            .ToList() ?? [];

        var usedNaldPointIds = new List<string>();
        List<LabelGroupResult> pointPurposeGroups;

        var pointPurposeGroupSingleLinePerItem = pointsResults.SubResults
            .Where(sr => sr.MatchedLabelName == "PointPurposeGroupSingleLinePerItem")
            .ToList();

        if (pointPurposeGroupSingleLinePerItem.Count > 1)
        {
            pointPurposeGroups = pointPurposeGroupSingleLinePerItem;
        }
        else
        {
            pointPurposeGroups = pointsResults.SubResults
                .Where(sr => sr.MatchedLabelName == "PointPurposeGroup")
                .ToList();
        }

        var anyNoneEmptyStringMatches = pointPurposeGroups
            .Any(ppg => ppg.MatchedLabelTextFirstLine != string.Empty);

        if (anyNoneEmptyStringMatches)
        {
            pointPurposeGroups = pointPurposeGroups
                .Where(ppg => ppg.MatchedLabelTextFirstLine != string.Empty)
                .ToList();
        }

        var pointPurposeGroupCount = -1;

        foreach (var pointPurposeGroup in pointPurposeGroups)
        {
            if (pointPurposeGroup.Confidence != null)
            {
                noneSchemaData.Add(
                    $"Confidence:{sectionName}_PointPurposeGroup_{++pointPurposeGroupCount}",
                    pointPurposeGroup.Confidence);
            }

            var purposeGroupName = DataHelper.GetFirstMatchByLabel(
                pointPurposeGroup.SubResults,
                "PurposeGroupName");

            var purposeIds = purposeGroupName?.SubResults
                .Where(x => x.MatchedLabelName == "PurposeGroupSub")
                .Select(x => x.Text?.FirstOrDefault()?.Text)
                .Where(x => !string.IsNullOrEmpty(x))
                .Select(x => x!)
                .ToArray();

            var points = DataHelper.GetMatchesByLabel(
                pointPurposeGroup.SubResults,
                "Point");

            var pointCount = 0;

            foreach (var point in points)
            {
                var pointNumber = DataHelper.GetTextFromFirstMatchByLabel(
                    point.SubResults,
                    "PointPointNumber");

                // Some text layers write the number as "2. 2", which the labels now match, but
                // the id has to read the way the rest of the system writes it.
                pointNumber = pointNumber?.Replace(". ", ".");

                if (pointNumber != null && point.Confidence != null)
                {
                    noneSchemaData.Add(
                        $"Confidence:{sectionName}_PointPurposeGroup_{pointPurposeGroupCount}_Point_{pointCount++}_PointPointNumber",
                        point.Confidence);
                }

                var pointTextWithoutPurposeAndPoint = point.SubResults
                    .FirstOrDefault(x => x.MatchedLabelName == "PointTextWithoutPurposeAndPoint");

                var tLines = pointTextWithoutPurposeAndPoint?
                    .Text?
                    .Select(t => t.Text)
                    .ToList();

                const string tKey = "Up to and Including ";
                var upToAndIncludeLine = tLines?
                    .FirstOrDefault(t => t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase));

                TimeCutoff? timeCutoff = null;

                if (upToAndIncludeLine != null)
                {
                    var date = upToAndIncludeLine.Replace(tKey, string.Empty);

                    timeCutoff = new TimeCutoff
                    {
                        CutoffType = CutoffType.Upto,
                        Date = date
                    };
                }

                // 63347S0172R01 has one
                var fromToPointTable = DataHelper.GetFirstMatchByLabel(point.SubResults, "FromToPointTable");

                if (noneSchemaData.ContainsKey(TemplateFeatures.FromToPointsTable))
                {
                    if (fromToPointTable != null)
                    {
                        noneSchemaData[TemplateFeatures.FromToPointsTable] = true;
                    }
                }
                else
                {
                    noneSchemaData.Add(TemplateFeatures.FromToPointsTable, fromToPointTable != null);
                }

                if (fromToPointTable != null)
                {
                    if (fromToPointTable.Confidence != null)
                    {
                        noneSchemaData.Add(
                            $"Confidence:{sectionName}_PointPurposeGroup_{pointPurposeGroupCount}_Point_{pointCount}_FromToPointTable",
                            fromToPointTable.Confidence);
                    }

                    var tableLines = fromToPointTable.Text!;

                    foreach (var tableLine in tableLines)
                    {
                        // The rest of the licence is still usable when a row comes back short, so
                        // the row goes rather than the file.
                        if (tableLine.Columns.Count < 2)
                        {
                            continue;
                        }

                        var id = $"{tableLine.Columns[0].Text} to {tableLine.Columns[1].Text}";

                        var containedInList1 = new List<ContainedInInformation>
                        {
                            new()
                            {
                                Source = InformationSource.Document,
                                SectionName = sectionName,
                                PageNumber = tableLine.PageNumber,
                                LineNumber = tableLine.LineNumber
                            }
                        };

                        var naldPoint2 = GetNaldPointData(
                            naldPoints,
                            tableLine.Text,
                            GetKnownAs(tableLine.Text),
                            GetNear(tableLine.Text),
                            usedNaldPointIds);

                        var naldDescription2 = (string?)null;
                        var naldId2 = (string?)null;

                        List<NationalGridReference>? nationalGridReferences2 = null;
                        List<CartesianReference>? cartesianReferences2 = null;

                        if (naldPoint2 != null)
                        {
                            usedNaldPointIds.Add(naldPoint2.Id!);

                            naldDescription2 = naldPoint2.Name;
                            naldId2 = naldPoint2.Id;
                            nationalGridReferences2 = naldPoint2.NationalGridReferences;
                            cartesianReferences2 = naldPoint2.CartesianReferences;

                            containedInList1.Add(new ContainedInInformation
                            {
                                Source = InformationSource.Nald
                            });
                        }

                        returnList.Add(
                            new PointOfAbstraction
                            {
                                Description = $"From {id}",
                                NaldDescription = naldDescription2,
                                Id = $"{pointNumber} {id}", // e.g 2.1 - From TL123 to TL456
                                NaldId = naldId2,
                                AltId = id,
                                NationalGridReferences = nationalGridReferences2,
                                CartesianReferences = cartesianReferences2,
                                PurposeIds = purposeIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList1.ToArray()
                            });
                        // Format is 'Abstraction National Grid Location Description Map'
                    }

                    continue;
                }

                // NE0260034052 has one
                var pointTable = DataHelper.GetFirstMatchByLabel(point.SubResults, "PointTable");

                if (noneSchemaData.ContainsKey(TemplateFeatures.PointsTable))
                {
                    if (pointTable != null)
                    {
                        noneSchemaData[TemplateFeatures.PointsTable] = true;
                    }
                }
                else
                {
                    noneSchemaData.Add(TemplateFeatures.PointsTable, pointTable != null);
                }

                if (pointTable != null)
                {
                    if (pointTable.Confidence != null)
                    {
                        noneSchemaData.Add(
                            $"Confidence:{sectionName}_PointPurposeGroup_{pointPurposeGroupCount}_Point_{pointCount}_PointTable",
                            pointTable.Confidence);
                    }

                    var tableLines = pointTable.Text!;

                    foreach (var tableLine in tableLines)
                    {
                        var words = tableLine.Text.Split(' ');
                        var subId = words[0]; // e.g. A, D, E

                        var containedInList2 = new List<ContainedInInformation>
                        {
                            new()
                            {
                                Source = InformationSource.Document,
                                SectionName = sectionName,
                                PageNumber = tableLine.PageNumber,
                                LineNumber = tableLine.LineNumber
                            }
                        };

                        var naldPoint1 = GetNaldPointData(
                            naldPoints,
                            tableLine.Text,
                            GetKnownAs(tableLine.Text),
                            GetNear(tableLine.Text),
                            usedNaldPointIds);

                        var naldDescription1 = (string?)null;
                        var naldId1 = (string?)null;
                        List<NationalGridReference>? nationalGridReferences1 = null;
                        List<CartesianReference>? cartesianReferences1 = null;

                        if (naldPoint1 != null)
                        {
                            usedNaldPointIds.Add(naldPoint1.Id!);

                            naldDescription1 = naldPoint1.Name;
                            naldId1 = naldPoint1.Id;
                            nationalGridReferences1 = naldPoint1.NationalGridReferences;
                            cartesianReferences1 = naldPoint1.CartesianReferences;

                            containedInList2.Add(new ContainedInInformation
                            {
                                Source = InformationSource.Nald
                            });
                        }

                        returnList.Add(
                            new PointOfAbstraction
                            {
                                Description = tableLine.Text,
                                NaldDescription = naldDescription1,
                                Id = $"{pointNumber} {subId}", // e.g 2.1 - A
                                AltId = subId,
                                NaldId = naldId1,
                                NationalGridReferences = nationalGridReferences1,
                                CartesianReferences = cartesianReferences1,
                                PurposeIds = purposeIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList2.ToArray()
                            });
                        // Format is 'Abstraction National Grid Location Description Map'
                    }

                    continue;
                }

                var allTextWithoutNumber = tLines?
                    .Where(t => !t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (allTextWithoutNumber == null)
                {
                    continue;
                }

                var description = string.Join(' ', allTextWithoutNumber);
                description = FormattingHelper.TrimFormatting(description, false, true);

                var namedRespectively = PointDescriptionHelper.PointsNamedRespectively(description);

                if (namedRespectively.Count > 0)
                {
                    foreach (var (respectiveName, respectiveGridRef) in namedRespectively)
                    {
                        returnList.Add(
                            new PointOfAbstraction
                            {
                                Name = respectiveName,
                                AltId = respectiveName,
                                Id = pointNumber,
                                Description = $"At National Grid Reference {respectiveGridRef} "
                                              + $"marked '{respectiveName}'",
                                ContainedIn =
                                [
                                    new ContainedInInformation
                                    {
                                        Source = InformationSource.Document,
                                        SectionName = sectionName,
                                        PageNumber = point.LabelStartPageNumber,
                                        LineNumber = point.LabelStartLineNumber
                                    }
                                ],
                                NationalGridReferences = [GetGridReference(respectiveGridRef)!]
                            });
                    }

                    continue;
                }

                var (name, gridRef, letterId) = GetPointNameGridRefLetterId(description);

                var knownAs = GetKnownAs(description);
                var near = GetNear(description);

                var containedInList = new List<ContainedInInformation>
                {
                    new()
                    {
                        Source = InformationSource.Document,
                        SectionName = sectionName,
                        PageNumber = point.LabelStartPageNumber,
                        LineNumber = point.LabelStartLineNumber
                    }
                };

                var naldDescription = (string?)null;
                var naldId = (string?)null;
                var naldPoint = GetNaldPointData(naldPoints, description, knownAs, near, usedNaldPointIds);

                List<NationalGridReference>? nationalGridReferences =
                    !string.IsNullOrEmpty(gridRef)
                        ? [GetGridReference(gridRef)!]
                        : null;

                List<CartesianReference>? cartesianReferences = null;

                if (naldPoint != null)
                {
                    usedNaldPointIds.Add(naldPoint.Id!);

                    naldDescription = naldPoint.Name;
                    naldId = naldPoint.Id;
                    nationalGridReferences = naldPoint.NationalGridReferences;
                    cartesianReferences = naldPoint.CartesianReferences;

                    containedInList.Add(new ContainedInInformation
                    {
                        Source = InformationSource.Nald
                    });
                }

                returnList.Add(
                    new PointOfAbstraction
                    {
                        Name = name,
                        KnownAs = knownAs,
                        Near = near,
                        NationalGridReferences = nationalGridReferences,
                        CartesianReferences = cartesianReferences,
                        Description = description,
                        NaldDescription = naldDescription,
                        NaldId = naldId,
                        Id = pointNumber,
                        AltId = letterId,
                        PurposeIds = purposeIds,
                        TimeCutoff = timeCutoff,
                        ContainedIn = containedInList.ToArray()
                    });
            }
        }

        foreach (var naldPoint in naldPoints)
        {
            if (usedNaldPointIds.Contains(naldPoint.Id!))
            {
                continue;
            }

            var naldContainedInList = new List<ContainedInInformation>
            {
                new()
                {
                    Source = InformationSource.Nald
                }
            };

            returnList.Add(
                new PointOfAbstraction
                {
                    Id = naldPoint.Id,
                    Name = naldPoint.Name,
                    NationalGridReferences = naldPoint.NationalGridReferences,
                    CartesianReferences = naldPoint.CartesianReferences,
                    Description = naldPoint.Name,
                    ContainedIn = naldContainedInList.ToArray()
                });
        }

        foreach (var item in returnList)
        {
            if (string.IsNullOrEmpty(item.Id) && !string.IsNullOrEmpty(item.Name))
            {
                item.Id = item.Name;
            }
        }

        // A document that writes the point's name as a heading above its numbered line yields the
        // point twice, the copies differing only by that heading in the description. The name has
        // to be set for this: points read from a table share one condition id and carry no name,
        // and six real points would collapse into one.
        var namedPoints = new HashSet<string>();

        return returnList
            .Where(x => string.IsNullOrEmpty(x.Name) || namedPoints.Add(x.Id + "\u0001" + x.Name))
            .ToArray();
    }

    private static string? GetKnownAs(string? description)
    {
        var knownAsParts = description?.Split("known as ");
        return knownAsParts?.Length >= 2 ? knownAsParts[1].Split(" near")[0] : null;
    }

    private static string? GetNear(string? description)
    {
        var nearParts = description?.Split("near ");
        return nearParts?.Length >= 2 ? nearParts[1].Split(",")[0] : null;
    }

    private static NationalGridReference? GetGridReference(string? gridRef)
    {
        if (string.IsNullOrEmpty(gridRef))
        {
            return null;
        }

        var gridRefNoLetters = gridRef.Replace(" ", string.Empty);

        if (gridRefNoLetters.Length == 10)
        {
            return Get10LetterGridRef(gridRefNoLetters);
        }

        return gridRefNoLetters.Length != 12 ? null : Get12LetterGridRef(gridRefNoLetters);
    }

    private static NationalGridReference Get10LetterGridRef(string gridRefNoLetters)
    {
        var letters = gridRefNoLetters[..2];
        var east = gridRefNoLetters.Substring(2, 4);
        var north = gridRefNoLetters.Substring(6, 4);

        return new NationalGridReference
        {
            Sheet = letters,
            East = east,
            North = north
        };
    }

    private static NationalGridReference Get12LetterGridRef(string gridRefNoLetters)
    {
        var letters = gridRefNoLetters[..2];
        var east = gridRefNoLetters.Substring(2, 5);
        var north = gridRefNoLetters.Substring(7, 5);

        return new NationalGridReference
        {
            Sheet = letters,
            East = east,
            North = north
        };
    }


    private static (string? Name, string? GridRef, string? LetterId) GetPointNameGridRefLetterId(
        string? description)
    {
        if (string.IsNullOrEmpty(description))
        {
            return (null, null, null);
        }

        // If its like 'A SE' or 'B NE' get rid of the A and B
        if (description.Length > 2 && char.IsAsciiLetterUpper(description[0]) && description[1] == ' ')
        {
            description = description[2..];
        }

        var parts = description.Split(" at ");
        var name = parts[0];
        var gridRef = parts.Length >= 2 ? parts[1] : null;

        if (parts.Length == 1 && description.Contains("National Grid Reference"))
        {
            parts = description.Split("National Grid Reference");

            name = null;
            gridRef = parts[1].Trim();
        }

        if (gridRef?.Contains(" marked") == true)
        {
            parts = gridRef.Split(" marked");
            gridRef = parts[0];
        }

        gridRef = gridRef?.Replace("point ", string.Empty);

        var letterIdParts = description.Replace("\"", "'").Split("marked '");
        var letterId = letterIdParts.Length >= 2 ? letterIdParts[1].Replace("\"", "'").Split('\'')[0] : null;

        if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(letterId))
        {
            name = letterId;
        }

        return (name, gridRef, letterId);
    }

    private static NaldPointData? GetNaldPointData(
        List<NaldPointData> naldPoints,
        string? description,
        string? knownAs,
        string? near,
        List<string> usedNaldPointIds)
    {
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        switch (naldPoints.Count)
        {
            case 0:
                return null;
            case 1:
                return naldPoints[0];
        }

        foreach (var naldPoint in naldPoints)
        {
            if (usedNaldPointIds.Contains(naldPoint.Id!))
            {
                continue;
            }

            var containsGridRef = naldPoint.NationalGridReferences
                .Any(ngr => description.Contains($"{ngr.Sheet} {ngr.East} {ngr.North}"));
            var containsKnownAs = !string.IsNullOrEmpty(knownAs) &&
                                  naldPoint.Name?.Contains(knownAs, StringComparison.OrdinalIgnoreCase) == true;
            var containsNear = !string.IsNullOrEmpty(near) &&
                               naldPoint.Name?.Contains(near, StringComparison.OrdinalIgnoreCase) == true;

            var isSame = containsGridRef || containsKnownAs || containsNear;

            if (isSame)
            {
                return naldPoint;
            }
        }

        return null;
    }

    private static async Task<PurposeOfAbstraction[]> GetPurposesAsync(
        string licenceNumber,
        LookupConfiguration config,
        List<LabelGroupResult> matches,
        NaldAbstractionData? naldDataLine,
        INaldDataLookupService naldDataLookupService,
        Dictionary<string, object?> noneSchemaData)
    {
        noneSchemaData.Add("NaldPurposesData", naldDataLine?.Purposes ?? []);

        var purposeResults = matches.FirstOrDefault(result => result.LabelGroupName == "Purposes");
        var returnList = new List<PurposeOfAbstraction>();

        if (purposeResults == null)
        {
            return returnList.ToArray();
        }

        var naldPurposes = NaldDataLookupService.ToNaldPurposeData(naldDataLine?.Purposes);

        var usedNaldPurposeIds = new List<string>();
        var pointPurposeGroupCount = -1;

        foreach (var purposePointGroup in purposeResults.SubResults)
        {
            pointPurposeGroupCount += 1;
            var pointCount = 0;

            var pointGroupName = purposePointGroup.SubResults
                .FirstOrDefault(x => x.MatchedLabelName == "PointGroupName");

            var pointIds = pointGroupName?.SubResults
                .Where(x => x.MatchedLabelName == "PointGroupSub")
                .Select(x => x.Text?.FirstOrDefault()?.Text)
                .Where(x => !string.IsNullOrEmpty(x))
                .Select(x => x!)
                .ToArray();

            var purposes = purposePointGroup.SubResults
                .Where(x => x.MatchedLabelName == "Purposes")
                .ToList();

            foreach (var purpose in purposes)
            {
                pointCount += 1;

                var purposeNumber = purpose.SubResults
                    .FirstOrDefault(x => x.MatchedLabelName == "PurposeNumber");

                var pointTextWithoutPurposeAndPoint = purpose.SubResults
                    .FirstOrDefault(x => x.MatchedLabelName == "TextWithoutPoints");

                var tLines = pointTextWithoutPurposeAndPoint?
                    .Text?
                    .Select(t => t.Text)
                    .ToArray();

                if (pointTextWithoutPurposeAndPoint is { Confidence: not null })
                {
                    noneSchemaData.Add(
                        $"Confidence:Points_PointPurposeGroup_{pointPurposeGroupCount}_Point_{pointCount}_PointTextWithoutPurposeAndPoint",
                        pointTextWithoutPurposeAndPoint.Confidence);
                }

                var tKey = "Up to and Including ";

                var allTextWithoutNumber = tLines?
                    .Where(t => !t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (allTextWithoutNumber == null && purposeNumber == null)
                {
                    continue;
                }

                var upToAndIncludeLine = tLines?
                    .FirstOrDefault(t => t.StartsWith(tKey, StringComparison.OrdinalIgnoreCase));

                TimeCutoff? timeCutoff = null;

                if (upToAndIncludeLine != null)
                {
                    var date = upToAndIncludeLine.Replace(tKey, string.Empty);

                    timeCutoff = new TimeCutoff
                    {
                        CutoffType = CutoffType.Upto,
                        Date = date
                    };
                }

                var description = allTextWithoutNumber != null
                    ? string.Join(' ', allTextWithoutNumber)
                    : null;

                var number = purposeNumber?.Text?.FirstOrDefault()?.Text?.Replace(". ", ".");

                var containedInList = new List<ContainedInInformation>
                {
                    new()
                    {
                        Source = InformationSource.Document,
                        SectionName = "Purposes",
                        PageNumber = purpose.LabelStartPageNumber,
                        LineNumber = purpose.LabelStartLineNumber
                    }
                };

                if (purposes.Count == 1)
                {
                    // TODO more of this should be done in the parser
                    if (description?.Contains("i) ") == true && description.Contains("ii)"))
                    {
                        var points = RomanNumeralsSplit(description);

                        foreach (var point in points)
                        {
                            var (naldPurposeData, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                                naldPurposes,
                                point.Trim(),
                                usedNaldPurposeIds,
                                licenceNumber,
                                config.SavePurposeMapping);

                            if (naldPurposeData.Length >= 1)
                            {
                                foreach (var naldPurpose in naldPurposeData)
                                {
                                    usedNaldPurposeIds.Add(naldPurpose.Id!);
                                }

                                containedInList.Add(new ContainedInInformation
                                {
                                    Source = InformationSource.Nald
                                });
                            }

                            returnList.Add(new PurposeOfAbstraction
                            {
                                Id = number,
                                Description = PurposeDescriptionHelper.WithoutForeignText(point),
                                NaldLevel1Description = naldPurposeData.FirstOrDefault()?.PrimaryCategoryDescription,
                                NaldLevel2Description = naldPurposeData.FirstOrDefault()?.SecondaryCategoryDescription,
                                NaldLevel3Description = naldPurposeData.FirstOrDefault()?.UseDescription,
                                NaldIds = naldPurposeData.Select(nd => nd.Id!).ToArray(),
                                PointIds = pointIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList.ToArray()
                            });
                        }

                        continue;
                    }

                    // TODO more of this should be done in the parser
                    if (description?.Contains("(1) ") == true && description.Contains("(2)"))
                    {
                        var points = BracketNumbersSplit(description);

                        foreach (var point in points)
                        {
                            var (naldData, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                                naldPurposes,
                                point.Trim(),
                                usedNaldPurposeIds,
                                licenceNumber,
                                config.SavePurposeMapping);

                            if (naldData.Length >= 1)
                            {
                                foreach (var naldPurpose in naldData)
                                {
                                    usedNaldPurposeIds.Add(naldPurpose.Id!);
                                }

                                containedInList.Add(new ContainedInInformation
                                {
                                    Source = InformationSource.Nald
                                });
                            }

                            returnList.Add(new PurposeOfAbstraction
                            {
                                Id = number,
                                Description = PurposeDescriptionHelper.WithoutForeignText(point),
                                NaldIds = naldData.Select(nd => nd.Id!).ToArray(),
                                NaldLevel1Description = naldData.FirstOrDefault()?.PrimaryCategoryDescription,
                                NaldLevel2Description = naldData.FirstOrDefault()?.SecondaryCategoryDescription,
                                NaldLevel3Description = naldData.FirstOrDefault()?.UseDescription,
                                PointIds = pointIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList.ToArray()
                            });
                        }

                        continue;
                    }

                    // TODO more of this should be done in the parser
                    if (description?.Contains("1. ") == true && description.Contains("2. "))
                    {
                        var points = NumberDotSplit(description);

                        foreach (var point in points)
                        {
                            var (naldData, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                                naldPurposes,
                                point.Trim(),
                                usedNaldPurposeIds,
                                licenceNumber,
                                config.SavePurposeMapping);

                            if (naldData.Length >= 1)
                            {
                                foreach (var naldPurpose in naldData)
                                {
                                    usedNaldPurposeIds.Add(naldPurpose.Id!);
                                }

                                containedInList.Add(new ContainedInInformation
                                {
                                    Source = InformationSource.Nald
                                });
                            }

                            returnList.Add(new PurposeOfAbstraction
                            {
                                Id = number,
                                Description = PurposeDescriptionHelper.WithoutForeignText(point),
                                NaldIds = naldData.Select(nd => nd.Id!).ToArray(),
                                NaldLevel1Description = naldData.FirstOrDefault()?.PrimaryCategoryDescription,
                                NaldLevel2Description = naldData.FirstOrDefault()?.SecondaryCategoryDescription,
                                NaldLevel3Description = naldData.FirstOrDefault()?.UseDescription,
                                PointIds = pointIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList.ToArray()
                            });
                        }

                        continue;
                    }

                    // TODO more of this should be done in the parser
                    if (description?.Contains("(a) ") == true && description.Contains("(b) "))
                    {
                        var points = LetterBracketSplit(description);

                        foreach (var point in points)
                        {
                            var (naldData, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                                naldPurposes,
                                point.Trim(),
                                usedNaldPurposeIds,
                                licenceNumber,
                                config.SavePurposeMapping);

                            if (naldData.Length >= 1)
                            {
                                foreach (var naldPurpose in naldData)
                                {
                                    usedNaldPurposeIds.Add(naldPurpose.Id!);
                                }

                                containedInList.Add(new ContainedInInformation
                                {
                                    Source = InformationSource.Nald
                                });
                            }

                            returnList.Add(new PurposeOfAbstraction
                            {
                                Id = number,
                                Description = PurposeDescriptionHelper.WithoutForeignText(point),
                                NaldIds = naldData.Select(nd => nd.Id!).ToArray(),
                                NaldLevel1Description = naldData.FirstOrDefault()?.PrimaryCategoryDescription,
                                NaldLevel2Description = naldData.FirstOrDefault()?.SecondaryCategoryDescription,
                                NaldLevel3Description = naldData.FirstOrDefault()?.UseDescription,
                                PointIds = pointIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList.ToArray()
                            });
                        }

                        continue;
                    }

                    // TODO more of this should be done in the parser
                    if (description?.Contains("4.2 ") == true && description.Contains("4.3 "))
                    {
                        var points = FourPointSplit(description);

                        foreach (var point in points)
                        {
                            var (naldData, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                                naldPurposes,
                                point.Trim(),
                                usedNaldPurposeIds,
                                licenceNumber,
                                config.SavePurposeMapping);

                            if (naldData.Length >= 1)
                            {
                                foreach (var naldPurpose in naldData)
                                {
                                    usedNaldPurposeIds.Add(naldPurpose.Id!);
                                }

                                containedInList.Add(new ContainedInInformation
                                {
                                    Source = InformationSource.Nald
                                });
                            }

                            returnList.Add(new PurposeOfAbstraction
                            {
                                Id = number,
                                Description = PurposeDescriptionHelper.WithoutForeignText(point),
                                NaldIds = naldData.Select(nd => nd.Id!).ToArray(),
                                NaldLevel1Description = naldData.FirstOrDefault()?.PrimaryCategoryDescription,
                                NaldLevel2Description = naldData.FirstOrDefault()?.SecondaryCategoryDescription,
                                NaldLevel3Description = naldData.FirstOrDefault()?.UseDescription,
                                PointIds = pointIds,
                                TimeCutoff = timeCutoff,
                                ContainedIn = containedInList.ToArray()
                            });
                        }

                        continue;
                    }
                }

                var (naldData1, _) = await naldDataLookupService.GetRelevantNaldPurposesAsync(
                    naldPurposes,
                    description,
                    usedNaldPurposeIds,
                    licenceNumber,
                    config.SavePurposeMapping);

                if (naldData1.Length >= 1)
                {
                    foreach (var naldPurpose in naldData1)
                    {
                        usedNaldPurposeIds.Add(naldPurpose.Id!);
                    }

                    containedInList.Add(new ContainedInInformation
                    {
                        Source = InformationSource.Nald
                    });
                }

                returnList.Add(new PurposeOfAbstraction
                {
                    Id = number,
                    Description = PurposeDescriptionHelper.WithoutForeignText(description),
                    NaldIds = naldData1.Select(nd => nd.Id!).ToArray(),
                    NaldLevel1Description = naldData1.FirstOrDefault()?.PrimaryCategoryDescription,
                    NaldLevel2Description = naldData1.FirstOrDefault()?.SecondaryCategoryDescription,
                    NaldLevel3Description = naldData1.FirstOrDefault()?.UseDescription,
                    PointIds = pointIds,
                    TimeCutoff = timeCutoff,
                    ContainedIn = containedInList.ToArray()
                });
            }
        }

        // TODO! should be grouped purposes probably
        foreach (var naldPurpose in naldPurposes)
        {
            if (usedNaldPurposeIds.Contains(naldPurpose.Id!))
            {
                continue;
            }

            var purposesWithoutNaldData = returnList
                .Where(p => p.ContainedIn!.All(ci => ci.Source != InformationSource.Nald))
                .ToList();

            // Not sure if this is still useful
            if (purposesWithoutNaldData.Count != 1)
            {
                continue;
            }

            usedNaldPurposeIds.Add(naldPurpose.Id!);

            var containedInClone = purposesWithoutNaldData[0].ContainedIn!.ToList();
            containedInClone.Add(new ContainedInInformation
            {
                Source = InformationSource.Nald
            });

            purposesWithoutNaldData[0].NaldLevel3Description = naldPurpose.UseDescription;
            purposesWithoutNaldData[0].NaldIds = [naldPurpose.Id!];
            purposesWithoutNaldData[0].ContainedIn = containedInClone.ToArray();
        }

        return returnList.ToArray();
    }

    private static string[] FourPointSplit(string text)
    {
        var x = text
            .Replace("4.1 ", "$")
            .Replace("4.2 ", "$")
            .Replace("4.3 ", "$")
            .Replace("4.4 ", "$")
            .Replace("4.5 ", "$")
            .Replace("\n", " ")
            .Trim();

        if (x.StartsWith("$"))
        {
            x = x[1..];
        }

        return x.Split('$');
    }

    private static string[] LetterBracketSplit(string text)
    {
        var x = text
            .Replace("(a) ", "$")
            .Replace("(b) ", "$")
            .Replace("(c) ", "$")
            .Replace("(d) ", "$")
            .Replace("(e) ", "$")
            .Replace("\n", " ")
            .Trim();

        if (x.StartsWith("$"))
        {
            x = x[1..];
        }

        return x.Split('$');
    }

    private static string[] NumberDotSplit(string text)
    {
        var x = text
            .Replace("1. ", "$")
            .Replace("2. ", "$")
            .Replace("3. ", "$")
            .Replace("4. ", "$")
            .Replace("5. ", "$")
            .Replace("\n", " ")
            .Trim();

        if (x.StartsWith("$"))
        {
            x = x[1..];
        }

        return x.Split('$');
    }

    private static string[] BracketNumbersSplit(string text)
    {
        var x = text
            .Replace("(1) ", "$")
            .Replace("(2) ", "$")
            .Replace("(3) ", "$")
            .Replace("(4) ", "$")
            .Replace("(5) ", "$")
            .Replace("\n", " ")
            .Trim();

        if (x.StartsWith("$"))
        {
            x = x[1..];
        }

        return x.Split('$');
    }

    private static string[] RomanNumeralsSplit(string text)
    {
        var x = text
            .Replace("iii) ", "$")
            .Replace("ii) ", "$")
            .Replace("iv) ", "$")
            .Replace("i) ", "$")
            .Replace("v) ", "$")
            .Replace("\n", " ")
            .Trim();

        if (x.StartsWith("$"))
        {
            x = x[1..];
        }

        return x.Split('$');
    }

    public static async Task<List<LicenceSet>> AddAdditionalLicenceSetsAsync(
        List<IReadOnlyList<LicenceSet>> licenceSetGroups,
        LookupConfiguration lookupConfiguration,
        INaldDataLookupService naldDataLookupService)
    {
        var stepStart = DateTime.Now;
        var distinctLicenceSets = LicenceSetHelper.AsDistinctLicenceSets(licenceSetGroups);

        var allLicencesIncludingDuplicates = distinctLicenceSets
            .SelectMany(ls => ls.Licences)
            .Distinct()
            .ToList();

        LogStep($"{distinctLicenceSets.Count} distinct sets over {allLicencesIncludingDuplicates.Count} licences");

        LinkedLicenceAssertions.FixNoLicenceSetWithoutLicenceHavingLinkedLicence(allLicencesIncludingDuplicates);
        LinkedLicenceAssertions.AssertNoLicenceSetWithoutLinkedLicence(allLicencesIncludingDuplicates);

        LogStep("Linked licence assertions");

        distinctLicenceSets.AddRange(
            await AddIncomingLinksAndLicenceSetReferencesAsync(
                licenceSetGroups,
                lookupConfiguration,
                naldDataLookupService));

        LogStep("Incoming links and set references");

        // After the above, as it copies the sets and aggregates of the placeholders on to the scraped licences
        LicenceSetHelper.ReplacePlaceholdersWithScrapedLicences(distinctLicenceSets, licenceSetGroups);

        allLicencesIncludingDuplicates = distinctLicenceSets
            .SelectMany(ls => ls.Licences)
            .Distinct()
            .ToList();

        LogStep("Placeholders replaced with scraped licences");

        LinkedLicenceAssertions.FixNowIncorrectDiscrepancies(allLicencesIncludingDuplicates);
        
        LinkedLicenceAssertions.FixNoLicenceSetWithoutLicenceHavingLinkedLicence(allLicencesIncludingDuplicates);
        LinkedLicenceAssertions.AssertNoLicenceSetWithoutLinkedLicence(allLicencesIncludingDuplicates);

        AggregateViewHelper.RemoveDuplicateViews(allLicencesIncludingDuplicates);
        AggregateAssertions.AssertNoDuplicateViews(allLicencesIncludingDuplicates);

        LogStep("Duplicate views");
        
        distinctLicenceSets = LicenceSetHelper.RemoveSingleLicenceSetsWhenOtherLicenceSetsArePresent(
            distinctLicenceSets,
            true,
            false);
        
        LogStep("Redundant single sets");

        /*distinctLicenceSets =*/ AssertMissingLicenceSetsReferencedInLicence(allLicencesIncludingDuplicates, distinctLicenceSets);

        LogStep("Missing set assertions");

        distinctLicenceSets = LicenceSetHelper.PreferEncompassingLicenceSets(distinctLicenceSets);
        
        LogStep($"Prefer larger sets, {distinctLicenceSets.Count} sets out");
        
        AggregateHelper.SortAggregatesAlphabetically(distinctLicenceSets, allLicencesIncludingDuplicates);
        distinctLicenceSets = AggregateHelper.SortLicenceSetsAlphabetically(distinctLicenceSets);
        AggregateHelper.SortLicencesInLicenceSetsAlphabetically(distinctLicenceSets);
        LicenceHelper.SortLinkedLicencesInLicencesAlphabetically(allLicencesIncludingDuplicates);
        
        return distinctLicenceSets;

        void LogStep(string step)
        {
            ConsoleHelper.WriteLine($"INFO - {nameof(AbstractionLicenceSchemaConverter)} - "
                                    + $"{nameof(AddAdditionalLicenceSetsAsync)} - {step} in "
                                    + $"{(DateTime.Now - stepStart).TotalSeconds:F1}s");

            stepStart = DateTime.Now;
        }
    }

    private static void AssertMissingLicenceSetsReferencedInLicence(
        List<Licence> allLicences,
        List<LicenceSet> allLicenceSets)
    {
        var okayLicences = allLicences
            .Where(l => l.Status == ScrapeStatus.Ok)
            .ToList();

        foreach (var licence in okayLicences)
        {
            foreach (var licenceLicenceSet in licence.LicenceSets)
            {
                if (allLicenceSets.All(ls => ls.LicenceSetId != licenceLicenceSet.LicenceSetId))
                {
                    throw new Exception(
                        $"Licence {licence.LicenceNumber?.Value} references {licenceLicenceSet.LicenceSetId} that " +
                        $"does not exist in all licence sets");
                }
            }
        }
    }

    private static (
        string? LicenceNumber,
        string? ScrapedLicenceNumber,
        double? Confidence,
        double? OcrConfidence,
        string Source)
        GetLicenceNumber(
            MatchesResult matchesResult,
            string? naldLicenceNumber,
            Dictionary<string, object?>? noneSchemaData = null)
    {
        string? licenceNumber = null;
        var (scrapedLicenceNumber, confidence, ocrConfidence) =
            GetScrapedLicenceNumber(matchesResult);

        if (!string.IsNullOrEmpty(scrapedLicenceNumber))
        {
            noneSchemaData?.TryAdd("scrapedLicenceNumber", scrapedLicenceNumber);
            licenceNumber = FormattingHelper.FormatLicenceNumber(scrapedLicenceNumber, matchesResult.RegionCode);
        }

        if (!string.IsNullOrEmpty(naldLicenceNumber))
        {
            licenceNumber = naldLicenceNumber;
            return (licenceNumber, scrapedLicenceNumber, 100.0, null, "NaldLicenceNumber");
        }

        string? fileNameLicenceNumber = null;
        var source = "Scraped";

        if (!string.IsNullOrEmpty(matchesResult.Filename))
        {
            var filenameParts = matchesResult.Filename!.Replace(" ", "_").Split('_');
            var licenceNumberPart = filenameParts[0];
            var isPartALicenceNumber = licenceNumberPart.Length > 5
                                       && !licenceNumberPart.Contains('.')
                                       && licenceNumberPart.Count(char.IsDigit) >= 3;

            if (isPartALicenceNumber)
            {
                fileNameLicenceNumber = licenceNumberPart.Replace("-", "/");

                fileNameLicenceNumber = fileNameLicenceNumber.Contains('/')
                    ? FormattingHelper.FormatLicenceNumber(fileNameLicenceNumber, matchesResult.RegionCode)
                    : FormattingHelper.NoneSeperatedToNaldLicenceNumber(fileNameLicenceNumber,
                        matchesResult.RegionCode);

                if (!string.IsNullOrEmpty(fileNameLicenceNumber))
                {
                    noneSchemaData?.TryAdd("filenameLicenceNumber", fileNameLicenceNumber);

                    if (string.IsNullOrEmpty(scrapedLicenceNumber))
                    {
                        licenceNumber = fileNameLicenceNumber;
                        source = "Filename";
                    }
                }
            }
        }

        // If they are similar, use the filename version of the licence number
        if (!string.IsNullOrEmpty(scrapedLicenceNumber)
            && !string.IsNullOrEmpty(fileNameLicenceNumber)
            && FormattingHelper.FormatLicenceNumber(scrapedLicenceNumber, matchesResult.RegionCode) !=
            fileNameLicenceNumber)
        {
            var formattedScraped = FormattingHelper.FormatLicenceNumber(scrapedLicenceNumber, matchesResult.RegionCode);
            var characterDifferenceCount = DifferenceCount(fileNameLicenceNumber, formattedScraped);

            if (characterDifferenceCount <= 2)
            {
                licenceNumber = fileNameLicenceNumber;
                source = "Filename";
            }
        }

        licenceNumber = FormattingHelper.FormatLicenceNumber(licenceNumber, matchesResult.RegionCode)?.ToUpper();
        return (licenceNumber, scrapedLicenceNumber, confidence, ocrConfidence, source);
    }

    private static (string? ScrapedLicenceNumber, double? Confidence, double? OcrConfidence)
        GetScrapedLicenceNumber(MatchesResult matches)
    {
        var text = DataHelper.GetTextFromFirstMatchByLabelGroup(
            matches.Matches!,
            "LicenceNumber",
            out var licenceNumberMatch);

        return (
            text,
            licenceNumberMatch?.Confidence,
            licenceNumberMatch?.Text?.FirstOrDefault()?.OcrConfidence);
    }

    private static List<LicenceSetReference> AddAndCheckEncompassingLicenceSets(
        Licence licence,
        List<LicenceSet> distinctLicenceSets,
        List<LicenceSetReference> newLicenceSetIds)
    {
        var returnList = new List<LicenceSetReference>(newLicenceSetIds);

        foreach (var distinctLicenceSet in distinctLicenceSets)
        {
            var setContainsLicence = distinctLicenceSet.Licences
                .Any(l => l.LicenceNumber == licence.LicenceNumber);

            if (!setContainsLicence)
            {
                continue;
            }

            var licenceContainsSet = returnList.Any(ls => ls.LicenceSetId == distinctLicenceSet.LicenceSetId);

            if (!licenceContainsSet)
            {
                throw new Exception("Licence set not found");
            }

            var licencesLicenceSet =
                returnList.First(x =>
                    x.LicenceSetId ==
                    distinctLicenceSet
                        .LicenceSetId); // TODO should be single, but that errors for some reaosn in some circumstances

            var licencesLicenceSetType = licencesLicenceSet.LicenceSetType;
            var licenceSetContainsType = distinctLicenceSet.LicenceSetType == licencesLicenceSetType;

            if (!licenceSetContainsType)
            {
                throw new Exception("Doing some strange resetting here");
                distinctLicenceSet.LicenceSetType = licencesLicenceSetType;
            }
        }

        return returnList;
    }

    private static int DifferenceCount(string? str1, string? str2)
    {
        if (str1 == null)
        {
            return -1;
        }

        if (str2 == null)
        {
            return -1;
        }

        var set1 = str1.Split(' ').Distinct().ToList();
        var set2 = str2.Split(' ').Distinct().ToList();

        var diff = set2.Count > set1.Count
            ? set2.Except(set1).ToList()
            : set1.Except(set2).ToList();

        return diff.Count;
    }

    public static void CalculateCombinedAggregates(List<LicenceSet> allLicenceSets)
    {
        var allLicences = allLicenceSets
            .SelectMany(ls => ls.Licences)
            .GroupBy(l => l.Id)
            .Select(l => l.First())
            .ToList();

        foreach (var licence in allLicences)
        {
            if (licence.AbstractionLimits.Aggregates == null)
            {
                continue;
            }

            foreach (var aggregate in licence.AbstractionLimits.Aggregates)
            {
                if (aggregate.LinkedLicences == null || aggregate.LinkedLicences.Length == 0)
                {
                    continue;
                }

                foreach (var limit in aggregate.Limits)
                {
                    if (string.IsNullOrEmpty(limit.ValueAdditionalText))
                    {
                        continue;
                    }

                    var otherLicence = allLicences
                        .FirstOrDefault(l => l.LicenceNumber?.Value == aggregate.LinkedLicences[0]);

                    if (otherLicence == null)
                    {
                        continue;
                    }

                    var otherLicenceLimits = new List<AbstractionLimit>();

                    if (otherLicence.AbstractionLimits.Aggregates != null)
                    {
                        otherLicenceLimits.AddRange(
                            otherLicence.AbstractionLimits.Aggregates!
                                .Where(a => a.Id != aggregate.Id)
                                .SelectMany(a => a.Limits)
                                .Where(l => l.PeriodType == limit.PeriodType));
                    }

                    if (otherLicence.AbstractionLimits.Individual != null)
                    {
                        otherLicenceLimits.AddRange(
                            otherLicence.AbstractionLimits.Individual!
                                .SelectMany(i => i.Limits)
                                .Where(l => l.PeriodType == limit.PeriodType));
                    }

                    if (otherLicenceLimits.Count == 0)
                    {
                        continue;
                    }

                    var units1 = limit.Units;
                    var value1 = limit.Value;

                    var units2 = otherLicenceLimits.First().Units;
                    var value2 = otherLicenceLimits.Sum(oll => oll.Value);

                    var differentUnits = units1?.Equals(units2) != true;

                    const string cubicMetres = "cubic metres";
                    const string thousandCubicMetres = "thousand cubic metres";

                    if (differentUnits)
                    {
                        switch (units1?.ToLower())
                        {
                            case thousandCubicMetres:
                                if (units2 == cubicMetres)
                                {
                                    value1 *= 1_000;
                                }

                                break;
                            case cubicMetres:
                                if (units2 == thousandCubicMetres)
                                {
                                    value2 *= 1_000;
                                }

                                break;
                        }
                    }

                    var combinedAmount = value1 + value2;

                    limit.Value = combinedAmount;
                    limit.ValueAdditionalText = null;
                }
            }
        }
    }



    private static Aggregate[] TracedAggregates(string? licenceNumber, List<Aggregate> aggregates)
    {
        AggregateTraceHelper.Result(
            licenceNumber,
            aggregates.Select(a => (
                a.DocumentIdentifier,
                a.PrimaryType.ToString(),
                a.Limits.Select(l => $"{l.Value} {l.Units}/{l.PeriodType}"),
                a.TimePeriod == null
                    ? null
                    : $"{a.TimePeriod.StartDate}..{a.TimePeriod.EndDate}/{a.TimePeriod.PeriodType}"
                      + $" cutoff={a.TimeCutoff?.CutoffType}:{a.TimeCutoff?.Date}")));

        return aggregates.ToArray();
    }
}
