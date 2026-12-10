import {useState, useImperativeHandle, forwardRef, useEffect, useRef} from 'react';
import {
    type Licence,
    LinkedLicence,
    NullableOfInformationDirection,
    LicenceSectionVerification,
    ContainedInInformation,
    InformationSource
} from "../../../api/generated/apiClient.ts";
import {waleApiClient} from "../../../api/apiClient.ts";
import {type ILicenceSectionBody, type LicenceSectionBodyProps} from "../LicenceSection";
import {LinkedLicenceItem} from "./LinkedLicenceItem";
import {LicenceSectionVerificationInfo} from "../LicenceSectionVerificationInfo";
import {hasAnyOutgoingSections, getVerificationTypeBackgroundColor} from "../../../utils/verificationUtils.ts";
import {compareAlphanumeric} from "../../../utils/formatting.ts";
import {useFileIdMap} from "../../../utils/useFileIdMap.tsx";
import NaldStatusTag from "../../NaldStatusTag.tsx";
import NaldOnlyTag from "../../NaldOnlyTag.tsx";
interface LinkedLicencesProps extends LicenceSectionBodyProps {
    licence?: Licence;
    currentLicence?: Licence | null;
    onJumpToPage?: (pageNumber: number) => void;
    scrapedView?: boolean;
    history?: LicenceSectionVerification[];
    processRunId?: number;
}

export const LinkedLicences = forwardRef<ILicenceSectionBody, LinkedLicencesProps>(
    ({licence, currentLicence, onJumpToPage, onItemVerificationRequested, onOpenReport, outputListDataItem, scrapedView, history, processRunId}, ref) => {
        const [linkedLicences, setLinkedLicences] = useState<LinkedLicence[]>([]);
        const [implicitLinkedLicences, setImplicitLinkedLicences] = useState<LinkedLicence[]>([]);
        const [scrapedData, setScrapedData] = useState<LinkedLicence[] | null>(null);
        const [snapshotData, setSnapshotData] = useState<LinkedLicence[] | null>(null);

        const noneOutgoingVerification = (history || [])
            .filter(v => v.licenceSectionName === 'Linked Licences' && v.licenceSectionItemId === 'None Outgoing')
            .sort((a, b) => {
                const dateA = a.createdDateTimeUtc ? new Date(a.createdDateTimeUtc).getTime() : 0;
                const dateB = b.createdDateTimeUtc ? new Date(b.createdDateTimeUtc).getTime() : 0;
                return dateB - dateA;
            })[0];

        const latestNoneOutgoingType = noneOutgoingVerification?.verificationType;
        const canConfirmNoneOutgoing = latestNoneOutgoingType !== 'RequestBusinessReview';
        const canRequestNoneOutgoingBusinessReview = latestNoneOutgoingType !== 'RequestBusinessReview';
        const canCompleteNoneOutgoingBusinessReview = latestNoneOutgoingType !== 'CompleteBusinessReview';

        const [isLoading, setIsLoading] = useState(false);
        const [error, setError] = useState<string | null>(null);
        const [editingIndex, setEditingIndex] = useState<number | null>(null);
        const [originalItem, setOriginalItem] = useState<LinkedLicence | null>(null);
        const [isAddingNew, setIsAddingNew] = useState(false);
        const [isWaitingForVerification, setIsWaitingForVerification] = useState(false);
        const [frozenOrder, setFrozenOrder] = useState<number[] | null>(null);
        const naldLookupRequestRef = useRef(0);

        const getSortedIndices = () => linkedLicences
            .map((_, i) => i)
            .sort((a, b) => compareAlphanumeric(
                linkedLicences[a].licenceNumber || linkedLicences[a].permitNumber,
                linkedLicences[b].licenceNumber || linkedLicences[b].permitNumber
            ));

        // Expose data to parent via ref
        useImperativeHandle(ref, () => ({
            getData: async (itemId?: string) => {
                if (itemId) {
                    return linkedLicences.find((ll, index) => (ll.licenceNumber || ll.permitNumber || `item-${index}`) === itemId);
                }
                return linkedLicences;
            },
            getScrapedData: async (itemId?: string) => {
                if (itemId) {
                    return scrapedData?.find((ll, index) => (ll.licenceNumber || ll.permitNumber || `item-${index}`) === itemId);
                }
                return scrapedData;
            },
            getSnapshotData: async (itemId?: string) => {
                if (itemId) {
                    return snapshotData?.find((ll, index) => (ll.licenceNumber || ll.permitNumber || `item-${index}`) === itemId);
                }
                return snapshotData;
            },
            onVerificationCancelled: () => {
                setIsWaitingForVerification(false);
            }
        }), [linkedLicences, scrapedData, snapshotData]);

        useEffect(() => {
            const fetchLinkedLicences = async () => {
                const fileId = licence?.dmsFileId;
                if (!fileId || processRunId === undefined) return;

                setIsLoading(true);
                setError(null);
                try {

                    const incomingLinkedLicencesTask = waleApiClient.incomingLinkedLicences(
                        fileId,
                        processRunId);

                    const referencedAlongsideLinkedLicencesTask = waleApiClient.referencedAlongsideLinkedLicences(
                        fileId,
                        processRunId);

                    const outgoingLinkedLicences = await waleApiClient.outgoingLinkedLicences(
                        fileId,
                        processRunId);
                    
                    setLinkedLicences(outgoingLinkedLicences || []);
                    
                    const incomingLinkedLicences = await incomingLinkedLicencesTask;
                    const referencedAlongsideLinkedLicences = await referencedAlongsideLinkedLicencesTask;

                    let combined = incomingLinkedLicences.concat(referencedAlongsideLinkedLicences);

                    combined = combined.filter((obj, index, self) =>
                        index === self.findIndex((t) => t.licenceNumber === obj.licenceNumber)
                    );
                    
                    setImplicitLinkedLicences(combined || []);
                    setScrapedData(outgoingLinkedLicences?.map(ll => LinkedLicence.fromJS(ll)) || []);

                    if (!scrapedView) {
                        const currentOutgoingLinkedLicences = (currentLicence?.linkedLicences || [])
                            .filter(ll => hasAnyOutgoingSections(ll.containedIn))
                            .map(ll => {
                                const licence = LinkedLicence.fromJS(ll);
                                licence.containedIn = (licence.containedIn || [])
                                    .filter(c => c.direction === NullableOfInformationDirection.Outgoing);
                                return licence;
                            });

                        setLinkedLicences(currentOutgoingLinkedLicences);
                        setSnapshotData(currentOutgoingLinkedLicences.map(ll => LinkedLicence.fromJS(ll)));
                    }
                } catch (err) {
                    console.error("Error fetching linked licences:", err);
                    setError("Failed to load linked licences.");
                } finally {
                    setIsLoading(false);
                }
            };

            fetchLinkedLicences();
        }, [licence?.dmsFileId, processRunId, currentLicence]);

        const addingLicenceNumber = isAddingNew && editingIndex !== null
            ? linkedLicences[editingIndex]?.licenceNumber?.trim()
            : undefined;

        const lookupNaldData = async (index: number, licenceNumber: string) => {
            const requestId = ++naldLookupRequestRef.current;
            try {
                const naldData = await waleApiClient.getLicenceNaldData(licenceNumber);
                if (requestId !== naldLookupRequestRef.current) return;

                setLinkedLicences(prev => {
                    const ll = prev[index];
                    if (!ll || ll.licenceNumber?.trim() !== licenceNumber) return prev;

                    const newList = [...prev];
                    newList[index] = new LinkedLicence({
                        ...ll,
                        naldStatus: naldData.naldStatus,
                        licenceType: naldData.licenceType,
                        regionId: naldData.regionId
                    });
                    return newList;
                });
            } catch (err) {
                console.error('Error looking up NALD data:', err);
            }
        };

        // Debounced so typing a licence number doesn't fire a request per keystroke
        useEffect(() => {
            if (!addingLicenceNumber || editingIndex === null) return;

            const handle = setTimeout(() => lookupNaldData(editingIndex, addingLicenceNumber), 500);

            return () => clearTimeout(handle);
        }, [addingLicenceNumber, editingIndex]);

        const handleAddLicence = () => {
            const newLicence = new LinkedLicence({
                licenceNumber: '',
                permitNumber: '',
                containedIn: [
                    new ContainedInInformation({
                        source: InformationSource.Document,
                        direction: NullableOfInformationDirection.Outgoing,
                        sectionName: '',
                        linkReason: '',
                        //isBecauseOfAggregate: false // TODO this isn't done here
                    })
                ]
            });
            const newList = [...linkedLicences, newLicence];
            setFrozenOrder([...getSortedIndices(), newList.length - 1]);
            setLinkedLicences(newList);
            setEditingIndex(newList.length - 1);
            setIsAddingNew(true);
            setOriginalItem(null);
            setIsWaitingForVerification(false);
        };

        const handleUpdateLicence = (index: number, updated: LinkedLicence) => {
            const newList = [...linkedLicences];
            newList[index] = updated;
            setLinkedLicences(newList);
        };

        const handleRemoveLicence = (index: number) => {
            const newList = linkedLicences.filter((_, i) => i !== index);
            setLinkedLicences(newList);
            if (editingIndex === index) {
                setEditingIndex(null);
                setIsAddingNew(false);
                setOriginalItem(null);
                setFrozenOrder(null);
            } else {
                if (editingIndex !== null && editingIndex > index) setEditingIndex(editingIndex - 1);
                setFrozenOrder(prev => prev && prev.filter(i => i !== index).map(i => i > index ? i - 1 : i));
            }
        };

        const handleDiscard = () => {
            if (editingIndex === null) return;

            if (isAddingNew) {
                handleRemoveLicence(editingIndex);
            } else if (originalItem) {
                const newList = [...linkedLicences];
                newList[editingIndex] = originalItem;
                setLinkedLicences(newList);
                setEditingIndex(null);
                setOriginalItem(null);
            } else {
                setEditingIndex(null);
            }
            setIsAddingNew(false);
            setFrozenOrder(null);
        };

        return (
            <div className="linked-licences-container" style={{padding: '8px'}}>
                <div className="linked-licences-list">
                    {isLoading &&
                        <p style={{textAlign: 'center', padding: '20px', color: '#888'}}>Loading linked licences...</p>}
                    {error && <p style={{color: 'red', textAlign: 'center', padding: '20px'}}>{error}</p>}
                    {!isLoading && !error && linkedLicences.length === 0 && (
                        <div style={{textAlign: 'center', padding: '20px'}}>
                            <p style={{color: '#888', marginBottom: '16px'}}>No outgoing linked licences found.</p>
                            {noneOutgoingVerification && (
                                <LicenceSectionVerificationInfo verification={noneOutgoingVerification}/>
                            )}
                            {!scrapedView && (
                                <div style={{
                                    display: 'flex',
                                    flexDirection: 'column',
                                    alignItems: 'center',
                                    gap: '8px',
                                    marginTop: noneOutgoingVerification ? '12px' : '0'
                                }}>
                                    <button
                                        disabled={!canConfirmNoneOutgoing}
                                        onClick={() => onItemVerificationRequested?.('ConfirmNone', 'None Outgoing')}
                                        style={{
                                            padding: '6px 20px',
                                            backgroundColor: getVerificationTypeBackgroundColor('Confirmed'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canConfirmNoneOutgoing ? 'pointer' : 'not-allowed',
                                            opacity: canConfirmNoneOutgoing ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Confirm No Outgoing Linked Licences
                                    </button>
                                    <button
                                        disabled={!canRequestNoneOutgoingBusinessReview}
                                        onClick={() => onItemVerificationRequested?.('RequestBusinessReview', 'None Outgoing')}
                                        style={{
                                            padding: '6px 12px',
                                            backgroundColor: getVerificationTypeBackgroundColor('RequestBusinessReview'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canRequestNoneOutgoingBusinessReview ? 'pointer' : 'not-allowed',
                                            opacity: canRequestNoneOutgoingBusinessReview ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Request Business Review - None Outgoing
                                    </button>
                                    <button
                                        disabled={!canCompleteNoneOutgoingBusinessReview}
                                        onClick={() => onItemVerificationRequested?.('CompleteBusinessReview', 'None Outgoing')}
                                        style={{
                                            padding: '6px 12px',
                                            backgroundColor: getVerificationTypeBackgroundColor('CompleteBusinessReview'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canCompleteNoneOutgoingBusinessReview ? 'pointer' : 'not-allowed',
                                            opacity: canCompleteNoneOutgoingBusinessReview ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Complete Business Review - None Outgoing
                                    </button>
                                </div>
                            )}
                        </div>
                    )}
                            
                    {!isLoading && !error && linkedLicences.length > 0 && noneOutgoingVerification && (
                        <div style={{
                            marginBottom: '12px',
                            padding: '8px',
                            backgroundColor: '#f9f9f9',
                            borderRadius: '4px'
                        }}>
                            <LicenceSectionVerificationInfo verification={noneOutgoingVerification}/>
                        </div>
                    )}
                    {!isLoading && !error && (editingIndex !== null && frozenOrder ? frozenOrder : getSortedIndices())
                        .map((index) => {
                            const ll = linkedLicences[index];
                            return (
                                <LinkedLicenceItem
                                    key={index}
                                    linkedLicence={ll}
                                    isEditing={editingIndex === index && !isWaitingForVerification}
                                    isAddingNew={isAddingNew && editingIndex === index && !isWaitingForVerification}
                                    onUpdate={(updated) => handleUpdateLicence(index, updated)}
                                    onRemove={() => handleRemoveLicence(index)}
                                    onDiscard={handleDiscard}
                                    onJumpToPage={onJumpToPage}
                                    onVerify={() => onItemVerificationRequested?.('Confirm', (ll.licenceNumber || ll.permitNumber || `item-${index}`))}
                                    onReject={() => onItemVerificationRequested?.('Remove', (ll.licenceNumber || ll.permitNumber || `item-${index}`))}
                                    onRequestBusinessReview={() => onItemVerificationRequested?.('RequestBusinessReview', (ll.licenceNumber || ll.permitNumber || `item-${index}`))}
                                    onCompleteBusinessReview={() => onItemVerificationRequested?.('CompleteBusinessReview', (ll.licenceNumber || ll.permitNumber || `item-${index}`))}
                                    onOverride={async () => {
                                        if (editingIndex === index) {
                                            // Added before the debounced lookup resolved, so resolve now to save the LL with its NALD data
                                            const licenceNumber = ll.licenceNumber?.trim();
                                            if (isAddingNew && licenceNumber && !ll.naldStatus) {
                                                await lookupNaldData(index, licenceNumber);
                                            }
                                            setIsWaitingForVerification(true);
                                            onItemVerificationRequested?.(isAddingNew ? 'Added' : 'Edit', (ll.licenceNumber || ll.permitNumber || `item-${index}`));
                                        } else {
                                            setFrozenOrder(getSortedIndices());
                                            setEditingIndex(index);
                                            setIsAddingNew(false);
                                            setOriginalItem(LinkedLicence.fromJS(ll));
                                            setIsWaitingForVerification(false);
                                        }
                                    }}
                                    onOpenReport={onOpenReport}
                                    outputListDataItem={outputListDataItem}
                                    scrapedView={scrapedView}
                                    history={history}
                                />
                            );
                        })}

                    {!isLoading && !error && implicitLinkedLicences.length > 0 && (
                        <div style={{
                            marginBottom: '12px',
                            padding: '8px',
                            backgroundColor: '#f9f9f9',
                            borderRadius: '4px',
                            textAlign: 'center'
                        }}>
                            <p style={{color: '#888', marginBottom: '16px'}}>Incoming or referenced alongside links found.</p>
                            <ul style={{
                                listStyle: "none"
                            }}>
                                {implicitLinkedLicences.map((ll, index) => {
                                    const {getFileId, getLicenceId, getMatchesResultId} = useFileIdMap();
                                    const licenceNumber = ll.licenceNumber;

                                    const linkedLicenceId = getLicenceId(licenceNumber);
                                    const linkedMatchesResultId = getMatchesResultId(licenceNumber);
                                    const linkedFileId = getFileId(licenceNumber);

                                    const styledLicenceNumber = licenceNumber ?? '';
                                    
                                    if (linkedFileId) {
                                        return (
                                            <li key={index} title={styledLicenceNumber} >
                                                <a  style={{
                                                    color: '#888',
                                                    textAlign: 'center'
                                                }}                                               
                                                    href="#"
                                                    onClick={(e) => {
                                                        e.preventDefault();

                                                        onOpenReport?.(
                                                            linkedFileId,
                                                            linkedLicenceId!,
                                                            linkedMatchesResultId!
                                                        );
                                                    }}
                                                >
                                                    {styledLicenceNumber}
                                                </a>
                                                <NaldStatusTag status={ll.naldStatus} />
                                                <NaldOnlyTag containedIn={ll.containedIn}/>
                                            </li>
                                        );
                                    }

                                    return (
                                        <li key={index} title={styledLicenceNumber}>
                                            {styledLicenceNumber}

                                            <NaldStatusTag status={ll.naldStatus} />
                                            
                                        </li>
                                    );
                                })}
                            </ul>
                        </div>
                    )}
                    {!isLoading && !error && implicitLinkedLicences.length === 0 && (
                        <div style={{
                            marginBottom: '12px',
                            padding: '8px',
                            backgroundColor: '#f9f9f9',
                            borderRadius: '4px',
                            textAlign: 'center'
                        }}>
                            <p style={{color: '#888', marginBottom: '16px'}}>No Incoming or referenced alongside links found.</p>
                        </div>
                    )}
                </div>
                <div style={{marginTop: '16px', display: 'flex', justifyContent: 'center'}}>
                    {!scrapedView && (
                        <button
                            onClick={handleAddLicence}
                            style={{
                                padding: '10px 24px',
                                backgroundColor: getVerificationTypeBackgroundColor('Added'),
                                color: 'white',
                                border: 'none',
                                borderRadius: '4px',
                                cursor: 'pointer',
                                fontWeight: 'bold',
                                fontSize: '0.9rem',
                                boxShadow: '0 2px 0 rgba(0,0,0,0.045)'
                            }}
                        >
                            + Add Linked Licence
                        </button>
                    )}
                </div>
            </div>
        );
    }
);
