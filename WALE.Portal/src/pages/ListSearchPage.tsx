import {useSearchParams} from 'react-router-dom';
import {OutputListDataItem, CumulativeFilterCounts, RegionOption } from "../api/generated/apiClient.ts";
import {useState, useEffect, useCallback, useRef} from 'react'
import {waleApiClient} from '../api/apiClient';
import LicencesTableRow from "../components/LicencesTableRow";
import LicencesTableFooters from "../components/LicencesTableFooters";
import LicenceSetsTableHeaders from "../components/LicenceSetsTableHeaders";
import LicenceSetsTableFooters from "../components/LicenceSetsTableFooters";
import LicenceSetsTableBody, {type LicenceSetsTotals} from "../components/LicenceSetsTableBody";
import FilesList from "../components/FilesList";
import '../assets/liststyles.css'
import {useTotals} from "../utils/useTotals.ts";
import {useListPageTitle} from "../utils/useListPageTitle.ts";
import {useReportModals} from "../utils/useReportModals.ts";
import {ReportModalContainer} from "../components/ReportModalContainer";
import Paging from "../components/Paging.tsx";
import PageControls from "../components/PageControls.tsx";
import type {ProcessRunQuery} from "../class/ProcessRunQuery.tsx";
import ProcessRunLicenceFilters from "../components/ProcessRunLicenceFilters";
import {usePendingQuery} from "../utils/usePendingQuery.ts";
import ScrapeDocuments from "../components/ScrapeDocuments.tsx";
import ExportImportVerifications from "../components/ExportImportVerifications.tsx";
import RefreshLicenceListData from "../components/RefreshLicenceListData";
import ExportLicenceEstate from "../components/ExportLicenceEstate.tsx";
import LicenceFinderAction from "../components/LicenceFinderAction";
import PageNotifications from "../components/PageNotifications";
import LoadingSpinner from "../components/LoadingSpinner";
import {FileIdMapProvider, useFileIdMap} from "../utils/useFileIdMap.tsx";

function ListSearchPage() {
    const [searchParams] = useSearchParams();
    const processRunId = searchParams.get('processRunId');
    const parsedProcessRunId = Number(processRunId);

    const processRunIdNumber =
        processRunId !== null &&
        Number.isInteger(parsedProcessRunId)
            ? parsedProcessRunId
            : 0;

    return (
        <FileIdMapProvider processRunId={processRunIdNumber}>
            <ListSearchPageContent processRunId={processRunIdNumber}/>
        </FileIdMapProvider>
    );
}

function ListSearchPageContent({processRunId}: {processRunId: number}) {
    const {getLicenceNumber} = useFileIdMap();
    const lastFilterKey = useRef<string | null>(null);

    const [pageNumber, setPageNumber] = useState(1);
    const [query, setQuery] = useState<ProcessRunQuery>({
        searchTerm: '',
        skip: 0,
        take: 1000,
        issuer: '',
        regionId: undefined,
        limitsEmpty: undefined,
        aggregatesFilter: undefined,
        aggregatePrimaryTypeFilter: undefined,
        purposesEmpty: undefined,
        pointsEmpty: undefined,
        ocrScan: undefined,
        issueYear: undefined,
        meansFound: undefined,
        isLicenceNumberFlagged: undefined,
        isIssueDateFlagged: undefined,
        ShortLicenceSetId: '',
        linkedLicencesType: '',
        verificationType: undefined,
        sortField: '',
        sortAscending: true,
        licenceNumbers: [],
        verificationSections: undefined,
        scrapeStatus: undefined
    });
    const pending = usePendingQuery(query, setQuery, setPageNumber);
    const setPageSize = (value: number) => {
        setPageNumber(1);
        setQuery(previous => ({...previous, take: value, skip: 0}));
    };
    const [outputList, setOutputList] = useState<OutputListDataItem[]>([]);
    const [cumulativeFilterCounts, setCumulativeFilterCounts] = useState<CumulativeFilterCounts | undefined>(undefined);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    const [activeTab, setActiveTab] = useState<'licences' | 'licenceSets' | 'files' | 'actions'>('licences');

    const [showSingles, setShowSingles] = useState(false);

    const [licenceSetsTotals, setLicenceSetsTotals] = useState<LicenceSetsTotals | undefined>(undefined);
    const [verifyType, setVerifyType] = useState('');
    const [verifySections, setVerifySections] = useState<string[] | undefined>(undefined);
    const totals = useTotals(outputList, verifyType, verifySections);

    const [totalPages, setTotalPages] = useState(1);
    const [totalLicences, setTotalLicences] = useState(0);
    const [issuers, setIssuers] = useState<string[]>([]);
    const [regions, setRegions] = useState<RegionOption[]>([]);
    const regionDefaultedForRunRef = useRef<number | undefined>(undefined);
    useListPageTitle(processRunId, query.regionId, regions);
    const [issueDates, setIssueDates] = useState<string[]>([]);
    const [shortLicenceIds, setShortLicenceIds] = useState<string[]>([]);
    const fetchOutputList = useCallback(async (force: boolean = false) => {
        const currentQuery: ProcessRunQuery = {
            ...query,
            searchTerm: query.searchTerm?.trim() || "N/A",
            skip: (pageNumber - 1) * query.take,
            take: query.take
        };

        let filterKey = processRunId +
            (currentQuery.searchTerm ?? '') +
            '' +
            currentQuery.skip +
            currentQuery.take +
            currentQuery.issuer +
            currentQuery.regionId +
            currentQuery.limitsEmpty +
            currentQuery.aggregatesFilter +
            currentQuery.aggregatePrimaryTypeFilter +
            currentQuery.ocrScan +
            currentQuery.purposesEmpty +
            currentQuery.pointsEmpty +
            currentQuery.issueYear +
            currentQuery.meansFound +
            currentQuery.isLicenceNumberFlagged +
            currentQuery.isIssueDateFlagged +
            currentQuery.ShortLicenceSetId +
            currentQuery.linkedLicencesType +
            currentQuery.verificationType +
            currentQuery.verificationSections +
            currentQuery.scrapeStatus +
        currentQuery.sortField +
        currentQuery.sortAscending;

        // Outside the try, as its finally would end the loading state of the fetch still running.
        // Per mount: the rows do not survive a remount, so a key that does would skip the
        // fetch that refills them.
        if (!force && filterKey == lastFilterKey.current) {
            return;
        }

        lastFilterKey.current = filterKey;

        try {
            setLoading(true);
            
            const listDataItems = await waleApiClient.getProcessRunList(
                processRunId,
                currentQuery.searchTerm,
                '',
                currentQuery.skip,
                currentQuery.take,
                currentQuery.issuer,
                currentQuery.regionId,
                currentQuery.limitsEmpty,
                currentQuery.aggregatesFilter,
                currentQuery.aggregatePrimaryTypeFilter,
                currentQuery.ocrScan,
                currentQuery.purposesEmpty,
                currentQuery.pointsEmpty,
                currentQuery.issueYear,
                currentQuery.meansFound,
                currentQuery.isLicenceNumberFlagged,
                currentQuery.isIssueDateFlagged,
                currentQuery.ShortLicenceSetId,
                currentQuery.linkedLicencesType,
                currentQuery.verificationType,
                currentQuery.sortField,
                currentQuery.sortAscending,
                currentQuery.licenceNumbers,
                currentQuery.verificationSections,
                currentQuery.scrapeStatus
            );

            setOutputList(listDataItems.records);
            setCumulativeFilterCounts(listDataItems.cumulativeFilterCounts);
            setVerifyType(currentQuery.verificationType ?? '');
            setVerifySections(currentQuery.verificationSections);
            setShortLicenceIds(listDataItems.licenceSetIds ?? []);
            setIssuers(listDataItems.issuers ?? []);
            const fetchedRegions = listDataItems.regions ?? [];
            setRegions(fetchedRegions);
            if (regionDefaultedForRunRef.current !== processRunId) {
                regionDefaultedForRunRef.current = processRunId;
                if (fetchedRegions.length === 1 && currentQuery.regionId === undefined) {
                    setQuery(previous => ({...previous, regionId: fetchedRegions[0].regionId}));
                }
            }
            setIssueDates(listDataItems.issueDates ?? []);
            const totalRecords = listDataItems.totalRecords;
            setTotalLicences(totalRecords);
            setTotalPages(totalRecords > 0 ? Math.ceil(totalRecords / currentQuery.take) : 0);
        } catch (err) {
            setError(err instanceof Error ? err.message : 'Failed to fetch process runs');
            console.error('Error fetching process runs:', err);
        } finally {
            setLoading(false);
        }
    }, [processRunId, pageNumber, query, totalLicences]);

    useEffect(() => {
        fetchOutputList();
    }, [fetchOutputList]);

    const {
        modals,
        openReport,
        openLicenceSetReport,
        closeModal,
        updateModalPosition,
        maximizeModal,
        minimizeModal,
        updateModalOutputItem
    } = useReportModals();

    const openReportWithId = useCallback((fileId: string, licenceId: number, matchesResultId: number) => {
        const knownItem = outputList.find(item => item.fileId === fileId);
        
        // If we know just the file ID, we can often get the rest of the stuff we need
        if (!!knownItem && !licenceId && !matchesResultId) {
            licenceId = knownItem.licenceId!;
            matchesResultId = knownItem.matchesResultId!;
        }
        
        openReport(fileId, licenceId, matchesResultId, processRunId, knownItem, openReportWithId);

        if (!knownItem) {
            const licenceNumber = getLicenceNumber(fileId);
            if (licenceNumber) {
                waleApiClient.getProcessRunList(
                    processRunId,
                    'N/A',
                    '',
                    0,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    undefined,
                    [licenceNumber],
                    undefined,
                    undefined
                ).then(result => {
                    const resolvedItem = result.records?.find(item => item.fileId === fileId);
                    if (resolvedItem) {
                        updateModalOutputItem(fileId, resolvedItem);
                    }
                }).catch(err => {
                    console.error('Error resolving linked licence report data:', err);
                });
            }
        }
    }, [openReport, processRunId, outputList, getLicenceNumber, updateModalOutputItem]);

    const openLicenceSetReportWithId = useCallback((fileId: string, licenceId: number, matchesResultId: number, licenceSetId: string) => {
        openLicenceSetReport(fileId, licenceId, matchesResultId, licenceSetId, processRunId);
    }, [openLicenceSetReport, processRunId]);

    useEffect(() => {
        modals.forEach(modal => {
            if (modal.type === 'report') {
                const updatedItem = outputList.find(item => item.fileId === modal.fileId);
                if (updatedItem && JSON.stringify(updatedItem) !== JSON.stringify(modal.outputListDataItem)) {
                    updateModalOutputItem(modal.fileId, updatedItem);
                }
                if (!updatedItem) {
                    const licenceNumber = getLicenceNumber(modal.fileId);
                    if (licenceNumber) {
                        waleApiClient.getProcessRunList(
                            processRunId,
                            'N/A',
                            '',
                            0,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            undefined,
                            [licenceNumber],
                            undefined,
                            undefined
                        ).then(result => {
                            const resolvedItem = result.records?.find(item => item.fileId === modal.fileId);
                            if (resolvedItem) {
                                updateModalOutputItem(modal.fileId, resolvedItem);
                            }
                        }).catch(err => {
                            console.error('Error resolving linked licence report data:', err);
                        });
                    }
                }
            }
        });
    }, [outputList, modals, updateModalOutputItem]);
    
    if (error) return <div className="container error"><p>Error: {error}</p></div>;

    // @ts-ignore
    
    return (
        <div className="list-page-container">
            
            <h1>
                <PageNotifications />
                <a
                    href="#"
                    id="licencesLink"
                    className={activeTab === 'licences' ? 'selected' : ''}
                    onClick={(e) => {
                        e.preventDefault();
                        setActiveTab('licences');
                    }}>
                    Licences
                </a>
                {' | '}
                <a
                    href="#"
                    id="licenceSetsLink"
                    className={activeTab === 'licenceSets' ? 'selected' : ''}
                    onClick={(e) => {
                        e.preventDefault();
                        setActiveTab('licenceSets');
                    }}>
                    Licence sets
                </a>
                {' | '}
                <a
                    href="#"
                    id="filesLink"
                    className={activeTab === 'files' ? 'selected' : ''}
                    onClick={(e) => {
                        e.preventDefault();
                        setActiveTab('files');
                    }}>
                    Files
                </a>
                {' | '}
                <a
                    href="#"
                    id="actionsLink"
                    className={activeTab === 'actions' ? 'selected' : ''}
                    onClick={(e) => {
                        e.preventDefault();
                        setActiveTab('actions');
                    }}>
                    Actions
                </a>
            </h1>

            {activeTab === 'licences' && (
                <div id="licences">
                    <RefreshLicenceListData processRunId={processRunId} />
                    {loading ? <LoadingSpinner text="Loading licences..."/> : <>
                    <div style={{ width: 'fit-content' }}>
                        <Paging
                            pageNumber={pageNumber}
                            totalPages={totalPages}
                            totalLicences={totalLicences}
                            pageSize={query.take}
                            searchTerm={query.searchTerm ?? ''}
                            setPageNumber={setPageNumber}
                            setPageSize={setPageSize}
                            onApply={pending.applyAll}
                            onClear={pending.clearAll}
                        />
                        <table id="licencesTable">
                            <thead>
                                <ProcessRunLicenceFilters
                                    query={query}
                                    pending={pending}
                                    issuers={issuers}
                                    regions={regions}
                                    shortLicenceIds={shortLicenceIds}
                                    issueDates={issueDates}
                                    showSingles={showSingles}
                                    onToggleSingles={setShowSingles}
                                    showScrapeStatusFilter
                                />
                           </thead>
                            <tbody>
                            {outputList.map((item, index) => (
                                <LicencesTableRow
                                    item={item}
                                    key={index}
                                    oddRow={index % 2 === 0}
                                    onOpenReport={openReportWithId}
                                    onOpenLicenceSetReport={openLicenceSetReportWithId}
                                    showSingles={showSingles}
                                    verificationSections={verifySections}
                                />
                            ))}
                            </tbody>
                            <tfoot>
                                {totalPages > 0 && (
                                    <tr>
                                        <td colSpan={14}>
                                            <PageControls
                                                pageNumber={pageNumber}
                                                totalPages={totalPages}
                                                pageSize={query.take}
                                                setPageNumber={setPageNumber}
                                                setPageSize={setPageSize}
                                                scrollToTop
                                            />
                                        </td>
                                    </tr>
                                )}
                                <LicencesTableFooters cumulativeTotals={cumulativeFilterCounts} totals={totals}/>
                            </tfoot>
                        </table>
                    </div>
                    </>}
                </div>
            )}

            {activeTab === 'licenceSets' && (
                <div id="licenceSets">
                    {loading ? <LoadingSpinner text="Loading licence sets..."/> : (
                    <table style={{'marginTop': '30px', 'width': '100%'}}>
                        <thead><LicenceSetsTableHeaders/></thead>
                        <LicenceSetsTableBody 
                            data={outputList} 
                            onOpenReport={openReportWithId} 
                            onOpenLicenceSetReport={openLicenceSetReportWithId} 
                            onTotalsCalculated={setLicenceSetsTotals}
                        />
                        <tfoot><LicenceSetsTableFooters totals={licenceSetsTotals}/></tfoot>
                    </table>
                    )}
                </div>
            )}

            {activeTab === 'files' && (
                <div id="files">
                    <FilesList/>
                </div>
            )}

            {activeTab === 'actions' && (
                <div id="actions">
                    <ScrapeDocuments documentType="AbstractionLicence"/>
                    <ExportLicenceEstate processRunId={processRunId} />
                    <ExportImportVerifications />
                    <LicenceFinderAction />
                </div>
            )}

            <ReportModalContainer
                modals={modals}
                onClose={closeModal}
                onMaximize={maximizeModal}
                onMinimize={minimizeModal}
                onPositionChange={updateModalPosition}
                onRefresh={() => fetchOutputList(true)}
            />
        </div>);
}

export default ListSearchPage;