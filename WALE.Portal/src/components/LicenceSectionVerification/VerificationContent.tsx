import { useState, useEffect, useCallback } from "react";
import type {Licence, LicenceSectionVerification, OutputListDataItem} from "../../api/generated/apiClient.ts";
import {LicenceSection} from "./LicenceSection";
import {ScrapedLicenceSection} from "./ScrapedLicenceSection";
import {LinkedLicences} from "./LinkedLicences/LinkedLicences";
import {LicenceVerificationHistory} from "./LicenceVerificationHistory";
import {waleApiClient} from "../../api/apiClient.ts";
import {Aggregates} from "./Aggregates/Aggregates.tsx";
import {DefinitionOfYear} from "./DefinitionOfYear/DefinitionOfYear.tsx";
import {DocumentInfo} from "./DocumentInfo.tsx";

interface VerificationContentProps {
    licence: Licence;
    currentLicence?: Licence | null;
    processRunId: number;
    onJumpToPage: (pageNumber: number) => void;
    onRefresh?: () => void;
    outputListDataItem?: OutputListDataItem;
    onOpenReport?: (fileId: string, licenceId: number, matchesResultId: number) => void;
}

type SubTabType = 'scraped' | 'current' | 'history';

export function VerificationContent({ licence, currentLicence, processRunId, onJumpToPage, onRefresh, outputListDataItem, onOpenReport }: VerificationContentProps) {
    const [activeSubTab, setActiveSubTab] = useState<SubTabType>('current');
    const [history, setHistory] = useState<LicenceSectionVerification[]>([]);
    const [isLoadingHistory, setIsLoadingHistory] = useState(false);
    const [scrapedResetKey, setScrapedResetKey] = useState(0);

    const sourceLicenceNumber = licence.licenceNumber?.value;

    const fetchHistory = useCallback(() => {
        if (licence.dmsFileId && sourceLicenceNumber) {
            setIsLoadingHistory(true);
            waleApiClient.licenceSectionVerifications(licence.dmsFileId, sourceLicenceNumber)
                .then((data) => {
                    setHistory(data);
                })
                .catch((error) => {
                    console.error("Error fetching licence history", error);
                })
                .finally(() => {
                    setIsLoadingHistory(false);
                });
        }
    }, [licence.dmsFileId, sourceLicenceNumber]);

    const handleVerified = () => {
        fetchHistory();
        setScrapedResetKey(prev => prev + 1);
    };

    useEffect(() => {
        fetchHistory();
    }, [fetchHistory]);

    const activeHistory = history.filter(v => !v.deletedDateTimeUtc);

    return (
        <div id="properties" style={{ padding: '10px' }}>
            <DocumentInfo licence={licence} outputListDataItem={outputListDataItem} />

            <ul className="ul-links">
                <li>
                    <a
                        href="#"
                        className={activeSubTab === 'current' ? 'selectedTab' : ''}
                        onClick={(e) => {
                            e.preventDefault();
                            setActiveSubTab('current');
                        }}
                    >
                        Current
                    </a>
                </li>
                <li>
                    <a
                        href="#"
                        className={activeSubTab === 'scraped' ? 'selectedTab' : ''}
                        onClick={(e) => {
                            e.preventDefault();
                            setActiveSubTab('scraped');
                        }}
                    >
                        {`Scraped PR ${processRunId}`}
                    </a>
                </li>
                <li>
                    <a
                        href="#"
                        className={activeSubTab === 'history' ? 'selectedTab' : ''}
                        onClick={(e) => {
                            e.preventDefault();
                            setActiveSubTab('history');
                        }}
                    >
                        History
                    </a>
                </li>
            </ul>

            {activeSubTab === 'current' && (
                <div key={scrapedResetKey}>
                    <LicenceSection 
                        title="Linked Licences" 
                        itemType="linked licence"
                        licenceFileId={licence.dmsFileId!} 
                        sourceLicenceNumber={sourceLicenceNumber ?? ''}
                        processRunId={processRunId}
                        onRefresh={onRefresh}
                        onVerified={handleVerified}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <LinkedLicences
                            licence={licence}
                            processRunId={processRunId}
                            currentLicence={currentLicence}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            history={activeHistory}
                        />
                    </LicenceSection>
                    <LicenceSection
                        title="Aggregates"
                        itemType="aggregate"
                        licenceFileId={licence.dmsFileId!}
                        sourceLicenceNumber={sourceLicenceNumber ?? ''}
                        processRunId={processRunId}
                        onRefresh={onRefresh}
                        onVerified={handleVerified}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <Aggregates
                            licence={licence}
                            currentLicence={currentLicence}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            history={activeHistory}
                        />
                    </LicenceSection>
                    <LicenceSection
                        title="Definition of Year"
                        singleItem={true}
                        licenceFileId={licence.dmsFileId!}
                        sourceLicenceNumber={sourceLicenceNumber ?? ''}
                        processRunId={processRunId}
                        onRefresh={onRefresh}
                        onVerified={handleVerified}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <DefinitionOfYear
                            licence={licence}
                            currentLicence={currentLicence}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            history={activeHistory}
                        />
                    </LicenceSection>
                </div>
            )}

            {activeSubTab === 'scraped' && (
                <div>
                    <ScrapedLicenceSection 
                        title="Linked Licences" 
                        itemType="linked licence"
                        licenceFileId={licence.dmsFileId!} 
                        processRunId={processRunId}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <LinkedLicences
                            licence={licence}
                            processRunId={processRunId}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            scrapedView={true}
                            history={activeHistory}
                        />
                    </ScrapedLicenceSection>
                    <ScrapedLicenceSection
                        title="Aggregates"
                        itemType="aggregate"
                        licenceFileId={licence.dmsFileId!}
                        processRunId={processRunId}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <Aggregates
                            licence={licence}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            scrapedView={true}
                            history={activeHistory}
                        />
                    </ScrapedLicenceSection>
                    <ScrapedLicenceSection
                        title="Definition of Year"
                        licenceFileId={licence.dmsFileId!}
                        processRunId={processRunId}
                        initialOpen={true}
                        outputListDataItem={outputListDataItem}
                        onOpenReport={onOpenReport}
                    >
                        <DefinitionOfYear
                            licence={licence}
                            onJumpToPage={onJumpToPage}
                            outputListDataItem={outputListDataItem}
                            scrapedView={true}
                            history={activeHistory}
                        />
                    </ScrapedLicenceSection>
                </div>
            )}

            {activeSubTab === 'history' && (
                <LicenceVerificationHistory
                    verifications={history}
                    isLoading={isLoadingHistory}
                    onJumpToPage={onJumpToPage}
                    onRefresh={onRefresh}
                    onDeleted={handleVerified}
                />
            )}
        </div>
    );
}
