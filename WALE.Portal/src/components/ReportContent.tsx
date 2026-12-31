import {useState, useEffect, useRef} from 'react';
import JsonView from 'react18-json-view';
import 'react18-json-view/src/style.css';
import '../assets/reportstyles.css';
import {VerificationContent} from "./LicenceSectionVerification/VerificationContent";
import {getImageUrl, getPdfUrl} from "../utils/images.ts";
import {waleApiClient, waleApiBaseUrl} from '../api/apiClient';
import {Licence, LicenceSet, type MatchesResult, OutputListDataItem} from "../api/generated/apiClient.ts";
import LicenceImages from "./LicenceImages";
import LicenceNumberFlagTag from "./LicenceNumberFlagTag";
import DocumentTextView from './DocumentTextView';
import TemplateTypeTag from "./TemplateTypeTag";

interface ReportContentProps {
    fileId: string;
    licenceId: number,
    matchesResultId: number,
    hideBackLink?: boolean;
    processRunId: number;
    onRefresh?: () => void;
    outputListDataItem?: OutputListDataItem;
    onOpenReport?: (fileId: string, licenceId: number, matchesResultId: number) => void;
}

type TabType = 'verification' | 'json-new' | 'json-new-verify' | 'json-set' | 'json-ai' | 'json' | 'text' | 'images';

export function ReportContent({ fileId, licenceId, matchesResultId, hideBackLink = true, processRunId, onRefresh, outputListDataItem, onOpenReport}: ReportContentProps) {
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState<string | null>(null);

    // Data states
    const [reportData, setReportData] = useState<MatchesResult | null>(null);
    const [matchesResultString, setMatchesResultString] = useState<string | null>(null);
    const [reportData2, setReportData2] = useState<Licence | null>(null);
    const [currentLicence, setCurrentLicence] = useState<Licence | null>(null);
    const [licenceSetsData, setLicenceSetsData] = useState<LicenceSet[] | null>(null);
    const [licenceString, setLicenceString] = useState<string | null>(null);
    const [licenceVerificationStringResult, setLicenceVerificationStringResult] = useState<string | null>(null);
    // const [aiData, setAiData] = useState<AiData | null>(null);
    const [documentText, setDocumentText] = useState<string | null>(null);
    const [documentTextLoading, setDocumentTextLoading] = useState(false);

    // UI states
    const [activeTab, setActiveTab] = useState<TabType>('verification');

    const iframeParentRef = useRef<HTMLDivElement>(null);

    /// Raw fetch: the generated client has no DocumentText method.
    const loadDocumentText = async () => {
        if (documentText !== null || documentTextLoading) {
            return;
        }

        setDocumentTextLoading(true);

        try {
            const response = await fetch(`${waleApiBaseUrl}/BFF/FileData/DocumentText?fileId=${fileId}`);
            const text = response.ok ? await response.text() : '';

            // The endpoint answers an empty body, not a 404, when nothing is cached for the file.
            setDocumentText(text.trim() === '' ? null : text);
        } catch {
            setDocumentText(null);
        } finally {
            setDocumentTextLoading(false);
        }
    };

    // Load all data
    const loadAllData = async () => {
        try {
            setLoading(true);
            
            // Load data using API client
            const [matchesResult, matchesResultString, licenceResult, currentLicenceResult, licenceSetsResult, licenceStringResult, licenceVerificationStringResult] = await Promise.allSettled([
                waleApiClient.getMatchesResultByMatchesResultId(matchesResultId),
                waleApiClient.getMatchesResultByMatchesResultIdString(matchesResultId),
                waleApiClient.licenceByLicenceId(licenceId, false),
                waleApiClient.licenceByLicenceId(licenceId, true),
                waleApiClient.licenceSetsByLicenceIdString(licenceId),
                waleApiClient.licenceByLicenceIdString(licenceId, false),
                waleApiClient.licenceByLicenceIdString(licenceId, true)
            ]);

            if (matchesResult.status === 'fulfilled') setReportData(matchesResult.value);
            if (matchesResultString.status === 'fulfilled') setMatchesResultString(JSON.parse(matchesResultString.value));
            if (licenceResult.status === 'fulfilled') setReportData2(licenceResult.value);
            if (currentLicenceResult.status === 'fulfilled') setCurrentLicence(currentLicenceResult.value);
            if (licenceSetsResult.status === 'fulfilled') setLicenceSetsData(JSON.parse(licenceSetsResult.value));
            if (licenceStringResult.status === 'fulfilled') setLicenceString(JSON.parse(licenceStringResult.value));
            if (licenceVerificationStringResult.status === 'fulfilled') setLicenceVerificationStringResult(JSON.parse(licenceVerificationStringResult.value));

        } catch (err) {
            setError(err instanceof Error ? err.message : 'Failed to load report');
            console.error('Error loading report:', err);
        } finally {
            setLoading(false);
        }
    };

    useEffect(() => {
        loadAllData();
    }, [fileId]);

    const handleRefresh = () => {
        loadAllData();
        if (onRefresh) {
            onRefresh();
        }
    };

    // Helper functions (converted from report.js)
    /*const getText = (dataToUse: any, path: string): string | null => {
        const matched = getMatch(dataToUse, path);
        return toText(matched);
    };

    const getMatch = (dataToUse: any, path: string): any => {
        const matches = getMatches(dataToUse, path);
        return matches.length > 0 ? matches[0] : null;
    };

    const getMatches = (dataToUse: any, path: string): any[] => {
        try {
            const results = JSONPath({path, json: dataToUse});
            return results || [];
        } catch {
            return [];
        }
    };

    const toText = (matched: any): string | null => {
        if (!matched?.text || matched.text.length === 0) return null;
        return matched.text[0].text;
    };*/

    const jumpToPage = (pageNumber: number) => {
        const imgEle = document.getElementById(`page${pageNumber}`);
        if (!imgEle || !iframeParentRef.current) return;

        iframeParentRef.current.scrollTo({
            top: imgEle.offsetTop + 350,
            left: 0,
            behavior: 'smooth'
        });
    };

    if (loading) {
        return <div style={{padding: '20px'}}>Loading report...</div>;
    }

    if (error) {
        return <div style={{padding: '20px', color: 'red'}}>Error: {error}</div>;
    }

    if (!reportData) {
        return <div style={{padding: '20px'}}>No report data available</div>;
    }

    return (
        <div id="container">
            <div id="leftCol">
                <div id="left-cell">
                    <div className="leftDetails">
                        {reportData2?.licenceNumber?.value && (
                            <div style={{
                                marginBottom: '10px',
                                display: 'flex',
                                alignItems: 'center',
                                justifyContent: 'center',
                                gap: '5px',
                                flexWrap: 'wrap'
                            }}>
                                <span style={{ fontWeight: 'bold', fontSize: '1.2em' }}>
                                    Licence Number {reportData2.licenceNumber.value}
                                </span>
                                {outputListDataItem?.isLicenceNumberFlagged && <LicenceNumberFlagTag reason={outputListDataItem.licenceNumberFlagReason}/>}
                                <TemplateTypeTag
                                    templateType={(reportData2 as unknown as {templateType?: string})?.templateType}
                                    template={(reportData2 as unknown as {template?: string})?.template}/>
                            </div>
                        )}
                        {/* Tab Navigation */}
                        <ul className="ul-links">
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'verification' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('verification');
                                    }}
                                >
                                    Verification
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'json-new' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('json-new');
                                    }}
                                >
                                    Licence data
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'json-new-verify' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('json-new-verify');
                                    }}
                                >
                                    Licence data with Verifications
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'json-set' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('json-set');
                                    }}
                                >
                                    Licence set data
                                </a>
                            </li>
                            <li style={{display: 'none'}}>
                                <a
                                    href="#"
                                    className={activeTab === 'json-ai' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('json-ai');
                                    }}
                                >
                                    JSON (LLM)
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'json' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('json');
                                    }}
                                >
                                    Internal data
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'text' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('text');
                                        void loadDocumentText();
                                    }}
                                >
                                    Document text
                                </a>
                            </li>
                            <li>
                                <a
                                    href="#"
                                    className={activeTab === 'images' ? 'selectedTab' : ''}
                                    onClick={(e) => {
                                        e.preventDefault();
                                        setActiveTab('images');
                                    }}
                                >
                                    Images
                                </a>
                            </li>
                        </ul>

                        {/* Tab Content */}
                        {activeTab === 'json-new' && licenceString && (
                            <div id="jsonNewPath">
                                <JsonView src={licenceString} collapsed={1} theme="default"/>
                            </div>
                        )}
                        
                        {/* Tab Content */}
                        {activeTab === 'json-new-verify' && licenceString && (
                            <div id="jsonNewPathVerify">
                                <JsonView src={licenceVerificationStringResult} collapsed={1} theme="default"/>
                            </div>
                        )}

                        {activeTab === 'json-set' && licenceSetsData && (
                            <div id="jsonSetPath">
                                <JsonView src={licenceSetsData} collapsed={1} theme="default"/>
                            </div>
                        )}

                        {/*{activeTab === 'json-ai' && (*/}
                        {/*    <div id="jsonAiPath">*/}
                        {/*        {aiData ? (*/}
                        {/*            <JsonView src={aiData} collapsed={1} theme="default" />*/}
                        {/*        ) : (*/}
                        {/*            <pre>AI data not available</pre>*/}
                        {/*        )}*/}
                        {/*    </div>*/}
                        {/*)}*/}

                        {activeTab === 'json' && (
                            <div id="jsonPath">
                                <JsonView src={matchesResultString} collapsed={1} theme="default"/>
                            </div>
                        )}

                        {activeTab === 'text' && (
                            <div id="text">
                                {documentTextLoading && <p>Loading...</p>}
                                {!documentTextLoading && documentText === null && (
                                    <p>No text is cached for this document.</p>
                                )}
                                {documentText !== null && <DocumentTextView text={documentText}/>}
                            </div>
                        )}
                        
                        {activeTab === 'images' && (
                            <div id="images">
                                <LicenceImages fileId={fileId} />
                            </div>
                        )}

                        {activeTab === 'verification' && reportData2 && (
                            <div id="overview">
                                <VerificationContent
                                    licence={reportData2}
                                    currentLicence={currentLicence}
                                    processRunId={processRunId}
                                    onJumpToPage={jumpToPage}
                                    onRefresh={handleRefresh}
                                    outputListDataItem={outputListDataItem}
                                    onOpenReport={onOpenReport}
                                />
                            </div>
                        )}

                        {!hideBackLink && (
                            <h1 id="backLink">
                                <a href={`/listSearch?processRunId=${processRunId}`}>Back to all licences</a>
                            </h1>
                        )}
                    </div>
                </div>

                <div id="right-cell">
                    <div id="rightPdf">
                        <h1>
                            <a
                                id="filename"
                                href={`${getPdfUrl(reportData.filename)}`}
                                target="_blank"
                                rel="noopener noreferrer"
                            >
                                {reportData.filename}
                            </a>
                        </h1>

                        <div id="iframeParent" ref={iframeParentRef}>
                            <div id="pdf-images">
                                {Array.from({length: reportData.numberOfPages!}, (_, i) => i + 1).map(
                                    (pageNum) => (
                                        <img
                                            key={pageNum}
                                            id={`page${pageNum}`}
                                            src={getImageUrl(`${fileId}`, `${pageNum}`, `PdfPig`)}
                                            alt="JPEG image (text not available)"
                                            onError={(e) => {
                                                e.currentTarget.style.display = 'none';
                                            }}
                                        />
                                    )
                                )}
                            </div>
                        </div>
                    </div>
                </div>
            </div>
        </div>
    );
}