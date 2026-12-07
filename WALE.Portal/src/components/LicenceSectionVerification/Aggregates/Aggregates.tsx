import {useState, useImperativeHandle, forwardRef, useEffect, useRef} from 'react';
import {
    type Licence,
    Aggregate,
    LicenceSectionVerification,
    PrimaryType,
    NullableOfSubType,
    ContainedInInformation,
    InformationSource,
    Point,
    Purpose,
    AbstractionLimit
} from "../../../api/generated/apiClient.ts";
import {waleApiClient} from "../../../api/apiClient.ts";
import {type ILicenceSectionBody, type LicenceSectionBodyProps, type VerificationRequestPayload} from "../LicenceSection";
import {AggregateItem} from "./AggregateItem";
import {LicenceSectionVerificationInfo} from "../LicenceSectionVerificationInfo";
import {getVerificationTypeBackgroundColor, hasAnyOutgoingSections} from "../../../utils/verificationUtils.ts";
import {compareAlphanumeric} from "../../../utils/formatting.ts";
import {flattenWithVariations, getVariationParentIds, toVerificationValue, type FlattenedAggregateRow} from "../../../utils/aggregateUtils.ts";

// Parallel to each aggregate list: set for rows that are variations nested in an incoming aggregate
type RowVariationInfo = Omit<FlattenedAggregateRow, 'aggregate'>;

const NO_AGGREGATES_ITEM_ID = 'None';

interface AggregatesProps extends LicenceSectionBodyProps {
    licence?: Licence;
    currentLicence?: Licence | null;
    onJumpToPage?: (pageNumber: number) => void;
    scrapedView?: boolean;
    history?: LicenceSectionVerification[];
}

export const Aggregates = forwardRef<ILicenceSectionBody, AggregatesProps>(
    ({licence, currentLicence, onJumpToPage, onItemVerificationRequested, onOpenReport, outputListDataItem, scrapedView, history}, ref) => {
        const [aggregates, setAggregates] = useState<Aggregate[]>([]);
        const [scrapedData, setScrapedData] = useState<Aggregate[] | null>(null);
        const [snapshotData, setSnapshotData] = useState<Aggregate[] | null>(null);

        // Tracks requests to calculate aggregate IDs
        const [aggregateIds, setAggregateIds] = useState<string[]>([]);
        const [scrapedDataIds, setScrapedDataIds] = useState<string[]>([]);
        const [snapshotDataIds, setSnapshotDataIds] = useState<string[]>([]);
        const [rowInfo, setRowInfo] = useState<RowVariationInfo[]>([]);
        const [scrapedRowInfo, setScrapedRowInfo] = useState<RowVariationInfo[]>([]);
        const [snapshotRowInfo, setSnapshotRowInfo] = useState<RowVariationInfo[]>([]);
        const aggregateIdsRequestRef = useRef(0);

        const noAggregatesVerification = (history || [])
            .filter(v => v.licenceSectionName === 'Aggregates' && v.licenceSectionItemId === NO_AGGREGATES_ITEM_ID)
            .sort((a, b) => {
                const dateA = a.createdDateTimeUtc ? new Date(a.createdDateTimeUtc).getTime() : 0;
                const dateB = b.createdDateTimeUtc ? new Date(b.createdDateTimeUtc).getTime() : 0;
                return dateB - dateA;
            })[0];

        const latestNoAggregatesType = noAggregatesVerification?.verificationType;
        const canConfirmNoAggregates = latestNoAggregatesType !== 'RequestBusinessReview';
        const canRequestNoAggregatesBusinessReview = latestNoAggregatesType !== 'RequestBusinessReview';
        const canCompleteNoAggregatesBusinessReview = latestNoAggregatesType !== 'CompleteBusinessReview';

        const [isLoading, setIsLoading] = useState(false);
        const [error, setError] = useState<string | null>(null);
        const [editingIndex, setEditingIndex] = useState<number | null>(null);
        const [originalItem, setOriginalItem] = useState<Aggregate | null>(null);
        const [isAddingNew, setIsAddingNew] = useState(false);
        const [isWaitingForVerification, setIsWaitingForVerification] = useState(false);
        const [frozenOrder, setFrozenOrder] = useState<number[] | null>(null);

        const getSortedIndices = () => aggregates
            .map((_, i) => i)
            .sort((a, b) =>
                compareAlphanumeric(aggregates[a].documentIdentifier, aggregates[b].documentIdentifier)
                || compareAlphanumeric(aggregateIds[a], aggregateIds[b]));
        
        // Incoming aggregates holding one of this licence's variations are represented by that variation instead
        const variationParentIds = getVariationParentIds(rowInfo);
        const isShownAsIncoming = (index: number) => {
            const aggregate = aggregates[index];
            return aggregate.sourceLicenceNumber !== licence?.licenceNumber?.value
                && !rowInfo[index]?.parent
                && !(aggregate.id && variationParentIds.has(aggregate.id));
        };
        const hasIncomingAggregates = aggregates.some((_, index) => isShownAsIncoming(index));

        const withVariationInfo = (aggregate: Aggregate | undefined, info: RowVariationInfo | undefined) =>
            aggregate && toVerificationValue(aggregate, info);
        const topLevelOnly = (list: Aggregate[] | null, infos: RowVariationInfo[]) =>
            list && list.filter((_, i) => !infos[i]?.parent);
        // Expose data to parent via ref
        useImperativeHandle(ref, () => ({
            getData: async (itemId?: string) => {
                if (itemId) {
                    const idx = aggregateIds.indexOf(itemId);
                    return idx >= 0 ? withVariationInfo(aggregates[idx], rowInfo[idx]) : undefined;
                }
                return topLevelOnly(aggregates, rowInfo);
            },
            getScrapedData: async (itemId?: string) => {
                if (itemId) {
                    const idx = scrapedDataIds.indexOf(itemId);
                    return idx >= 0 ? withVariationInfo(scrapedData?.[idx], scrapedRowInfo[idx]) : undefined;
                }
                return topLevelOnly(scrapedData, scrapedRowInfo);
            },
            getSnapshotData: async (itemId?: string) => {
                if (itemId) {
                    const idx = snapshotDataIds.indexOf(itemId);
                    return idx >= 0 ? withVariationInfo(snapshotData?.[idx], snapshotRowInfo[idx]) : undefined;
                }
                return topLevelOnly(snapshotData, snapshotRowInfo);
            },
            getVerificationRequests: async (verificationType: string): Promise<VerificationRequestPayload[] | null> => {
                // Editing an aggregate's PrimaryType/SubType/LinkedLicences changes its computed Id — that
                // can't be expressed as a single 'Edited' verification (which assumes the item's identity
                // is unchanged), so it must be saved as Removed(oldId) + Added(newId) instead.
                if (verificationType !== 'Edited' || editingIndex === null || !originalItem) {
                    return null;
                }

                const currentItem = aggregates[editingIndex];
                if (!currentItem) {
                    return null;
                }

                const [newId, oldId] = await waleApiClient.aggregateIds([currentItem, originalItem]);

                if (newId === oldId) {
                    return null; // no Id-affecting field changed — default single 'Edited' POST
                }

                // A variation's new Id is re-inserted into the same parent, so both requests carry the parent's Id
                const info = rowInfo[editingIndex];
                return [
                    {verificationType: 'Removed', itemId: oldId, snapshotData: withVariationInfo(originalItem, info)},
                    {verificationType: 'Added', itemId: newId, data: withVariationInfo(currentItem, info)}
                ];
            },
            onVerificationCancelled: () => {
                setIsWaitingForVerification(false);
            }
        }), [aggregates, scrapedData, snapshotData, aggregateIds, scrapedDataIds, snapshotDataIds, rowInfo, scrapedRowInfo, snapshotRowInfo, editingIndex, originalItem]);

        useEffect(() => {
            const fetchAggregates = async () => {
                if (!licence?.dmsFileId) return;

                setIsLoading(true);
                setError(null);
                try {
                    const licenceNumber = licence.licenceNumber?.value;
                    const scrapedRows = flattenWithVariations(licence.abstractionLimits?.aggregates, licenceNumber);
                    const scraped = scrapedRows.map(r => r.aggregate);
                    const scrapedInfo = scrapedRows.map(({parent, variationReasons, percentageSimilarity}) => ({parent, variationReasons, percentageSimilarity}));
                    setScrapedData(scraped.map(a => Aggregate.fromJS(a)));
                    setScrapedRowInfo(scrapedInfo);
                    setScrapedDataIds(scraped.length > 0 ? await waleApiClient.aggregateIds(scraped) : []);

                    if (scrapedView) {
                        setAggregates(scraped);
                        setRowInfo(scrapedInfo);
                    } else if (currentLicence) {
                        const currentRows = flattenWithVariations(currentLicence.abstractionLimits?.aggregates, licenceNumber);
                        const currentAggregates = currentRows.map(r => r.aggregate);
                        const currentInfo = currentRows.map(({parent, variationReasons, percentageSimilarity}) => ({parent, variationReasons, percentageSimilarity}));
                        setAggregates(currentAggregates);
                        setRowInfo(currentInfo);
                        setSnapshotData(currentAggregates.map(a => Aggregate.fromJS(a)));
                        setSnapshotRowInfo(currentInfo);
                        setSnapshotDataIds(currentAggregates.length > 0 ? await waleApiClient.aggregateIds(currentAggregates) : []);
                    }
                } catch (err) {
                    console.error("Error fetching aggregates:", err);
                    setError("Failed to load aggregates.");
                } finally {
                    setIsLoading(false);
                }
            };

            fetchAggregates();
        }, [licence?.dmsFileId, currentLicence, scrapedView]);

        // Debounced so editing PrimaryType/SubType/LinkedLicences doesn't fire a request per keystroke;
        // the request-sequence ref discards a stale response if a newer edit resolves first.
        useEffect(() => {
            if (aggregates.length === 0) {
                setAggregateIds([]);
                return;
            }

            const handle = setTimeout(async () => {
                const requestId = ++aggregateIdsRequestRef.current;
                try {
                    const ids = await waleApiClient.aggregateIds(aggregates);
                    if (requestId === aggregateIdsRequestRef.current) {
                        setAggregateIds(ids);
                    }
                } catch (err) {
                    console.error('Error computing aggregate ids:', err);
                }
            }, 350);

            return () => clearTimeout(handle);
        }, [aggregates]);

        const handleAddAggregate = () => {
            const newAggregate = new Aggregate({
                sourceLicenceNumber: licence?.licenceNumber?.value,
                sourceLicenceVersionId: licence?.licenceVersion?.licenceVersionId,
                primaryType: PrimaryType.NotSet,
                subType: NullableOfSubType.NotSet,
                linkedLicences: [],
                containedIn: [new ContainedInInformation({source: InformationSource.Document, sectionName: '', linkReason: ''})],
                points: [new Point({id: '', description: ''})],
                purposes: [new Purpose({id: '', description: ''})],
                limits: [new AbstractionLimit({points: [], purposes: []})]
            });
            const newList = [...aggregates, newAggregate];
            setFrozenOrder([...getSortedIndices(), newList.length - 1]);
            setAggregates(newList);
            setRowInfo(prev => [...prev, {}]);
            setEditingIndex(newList.length - 1);
            setIsAddingNew(true);
            setOriginalItem(null);
            setIsWaitingForVerification(false);
        };

        const handleUpdateAggregate = (index: number, updated: Aggregate) => {
            const newList = [...aggregates];
            newList[index] = updated;
            setAggregates(newList);
        };

        const handleRemoveAggregate = (index: number) => {
            const newList = aggregates.filter((_, i) => i !== index);
            setAggregates(newList);
            setRowInfo(prev => prev.filter((_, i) => i !== index));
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
                handleRemoveAggregate(editingIndex);
            } else if (originalItem) {
                const newList = [...aggregates];
                newList[editingIndex] = originalItem;
                setAggregates(newList);
                setEditingIndex(null);
                setOriginalItem(null);
            } else {
                setEditingIndex(null);
            }
            setIsAddingNew(false);
            setFrozenOrder(null);
        };

        const sourceLicence = scrapedView ? licence : currentLicence;

        const linkedLicenceOptions = (sourceLicence?.linkedLicences ?? [])
            .filter(ll => hasAnyOutgoingSections(ll.containedIn));

        // Aggregate points/purposes carry only ids; descriptions live on the licence's top-level lists.
        const pointDescriptions = new Map((sourceLicence?.points ?? [])
            .filter(p => p.id && p.description)
            .map(p => [p.id!.trim(), p.description!]));
        const purposeDescriptions = new Map((sourceLicence?.purposes ?? [])
            .filter(p => p.id && p.description)
            .map(p => [p.id!.trim(), p.description!]));

        return (
            <div className="aggregates-container" style={{padding: '8px'}}>
                <div className="aggregates-list">
                    {isLoading &&
                        <p style={{textAlign: 'center', padding: '20px', color: '#888'}}>Loading aggregates...</p>}
                    {error && <p style={{color: 'red', textAlign: 'center', padding: '20px'}}>{error}</p>}
                    {!isLoading && !error && aggregates.length === 0 && (
                        <div style={{textAlign: 'center', padding: '20px'}}>
                            <p style={{color: '#888', marginBottom: '16px'}}>No aggregates found.</p>
                            {noAggregatesVerification && (
                                <LicenceSectionVerificationInfo verification={noAggregatesVerification}/>
                            )}
                            {!scrapedView && (
                                <div style={{
                                    display: 'flex',
                                    flexDirection: 'column',
                                    alignItems: 'center',
                                    gap: '8px',
                                    marginTop: noAggregatesVerification ? '12px' : '0'
                                }}>
                                    <button
                                        disabled={!canConfirmNoAggregates}
                                        onClick={() => onItemVerificationRequested?.('ConfirmNone', NO_AGGREGATES_ITEM_ID)}
                                        style={{
                                            padding: '6px 20px',
                                            backgroundColor: getVerificationTypeBackgroundColor('Confirmed'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canConfirmNoAggregates ? 'pointer' : 'not-allowed',
                                            opacity: canConfirmNoAggregates ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Confirm No Aggregates
                                    </button>
                                    <button
                                        disabled={!canRequestNoAggregatesBusinessReview}
                                        onClick={() => onItemVerificationRequested?.('RequestBusinessReview', NO_AGGREGATES_ITEM_ID)}
                                        style={{
                                            padding: '6px 12px',
                                            backgroundColor: getVerificationTypeBackgroundColor('RequestBusinessReview'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canRequestNoAggregatesBusinessReview ? 'pointer' : 'not-allowed',
                                            opacity: canRequestNoAggregatesBusinessReview ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Request Business Review - No Aggregates
                                    </button>
                                    <button
                                        disabled={!canCompleteNoAggregatesBusinessReview}
                                        onClick={() => onItemVerificationRequested?.('CompleteBusinessReview', NO_AGGREGATES_ITEM_ID)}
                                        style={{
                                            padding: '6px 12px',
                                            backgroundColor: getVerificationTypeBackgroundColor('CompleteBusinessReview'),
                                            color: 'white',
                                            border: 'none',
                                            borderRadius: '4px',
                                            cursor: canCompleteNoAggregatesBusinessReview ? 'pointer' : 'not-allowed',
                                            opacity: canCompleteNoAggregatesBusinessReview ? 1 : 0.5,
                                            fontWeight: '600',
                                            fontSize: '0.85rem'
                                        }}
                                    >
                                        Complete Business Review - No Aggregates
                                    </button>
                                </div>
                            )}
                        </div>
                    )}
                    {!isLoading && !error && aggregates.length > 0 && noAggregatesVerification && (
                        <div style={{
                            marginBottom: '12px',
                            padding: '8px',
                            backgroundColor: '#f9f9f9',
                            borderRadius: '4px'
                        }}>
                            <LicenceSectionVerificationInfo verification={noAggregatesVerification}/>
                        </div>
                    )}
                    {!isLoading && !error && (editingIndex !== null && frozenOrder ? frozenOrder : getSortedIndices())
                        .map((index) => {
                            const aggregate = aggregates[index];
                            const itemId = aggregateIds[index];
                            
                            if (!!aggregate.sourceLicenceNumber
                                && aggregate.sourceLicenceNumber !== licence?.licenceNumber?.value) {
                                return false;
                            }
                            
                            return (
                                <AggregateItem
                                    key={index}
                                    aggregate={aggregate}
                                    itemId={itemId}
                                    parentAggregate={rowInfo[index]?.parent}
                                    variationReasons={rowInfo[index]?.variationReasons}
                                    percentageSimilarity={rowInfo[index]?.percentageSimilarity}
                                    linkedLicenceOptions={linkedLicenceOptions}
                                    pointDescriptions={pointDescriptions}
                                    purposeDescriptions={purposeDescriptions}
                                    isEditing={editingIndex === index && !isWaitingForVerification}
                                    isAddingNew={isAddingNew && editingIndex === index && !isWaitingForVerification}
                                    onUpdate={(updated) => handleUpdateAggregate(index, updated)}
                                    onRemove={() => handleRemoveAggregate(index)}
                                    onDiscard={handleDiscard}
                                    onJumpToPage={onJumpToPage}
                                    onVerify={() => onItemVerificationRequested?.('Confirm', itemId)}
                                    onReject={() => onItemVerificationRequested?.('Remove', itemId)}
                                    onRequestBusinessReview={() => onItemVerificationRequested?.('RequestBusinessReview', itemId)}
                                    onCompleteBusinessReview={() => onItemVerificationRequested?.('CompleteBusinessReview', itemId)}
                                    onOverride={async () => {
                                        if (editingIndex === index) {
                                            setIsWaitingForVerification(true);
                                            const [freshId] = await waleApiClient.aggregateIds([aggregates[index]]);
                                            onItemVerificationRequested?.(isAddingNew ? 'Added' : 'Edit', freshId);
                                        } else {
                                            setFrozenOrder(getSortedIndices());
                                            setEditingIndex(index);
                                            setIsAddingNew(false);
                                            setOriginalItem(Aggregate.fromJS(aggregate));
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
                </div>
                <div style={{marginTop: '16px'}}>
                    <p style={{color: '#888', marginBottom: '16px', textAlign: "center"}}> {hasIncomingAggregates
                        ? "Incoming aggregates:"
                        : "No Incoming aggregates"} </p>
                 
                        {!isLoading && !error && (editingIndex !== null && frozenOrder ? frozenOrder : getSortedIndices())
                            .map((index) => {
                                const aggregate = aggregates[index];
                                const itemId = aggregateIds[index];
                                if (!isShownAsIncoming(index)) {
                                    return false;
                                }

                                return (
                                    <AggregateItem
                                        key={index}
                                        aggregate={aggregate}
                                        itemId={itemId}
                                        linkedLicenceOptions={linkedLicenceOptions}
                                        pointDescriptions={pointDescriptions}
                                        purposeDescriptions={purposeDescriptions}
                                        isNotReadOnly={false}
                                        isEditing={false}
                                        isAddingNew={false}
                                        onUpdate={(updated) => handleUpdateAggregate(index, updated)}
                                        onRemove={() => handleRemoveAggregate(index)}
                                        onDiscard={handleDiscard}
                                        onJumpToPage={onJumpToPage}
                                        onVerify={() => onItemVerificationRequested?.('Confirm', itemId)}
                                        onReject={() => onItemVerificationRequested?.('Remove', itemId)}
                                        onRequestBusinessReview={() => onItemVerificationRequested?.('RequestBusinessReview', itemId)}
                                        onCompleteBusinessReview={() => onItemVerificationRequested?.('CompleteBusinessReview', itemId)}
                                        onOverride={async () => {
                                            if (editingIndex === index) {
                                                setIsWaitingForVerification(true);
                                                const [freshId] = await waleApiClient.aggregateIds([aggregates[index]]);
                                                onItemVerificationRequested?.(isAddingNew ? 'Added' : 'Edit', freshId);
                                            } else {
                                                setFrozenOrder(getSortedIndices());
                                                setEditingIndex(index);
                                                setIsAddingNew(false);
                                                setOriginalItem(Aggregate.fromJS(aggregate));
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
               
                </div>
                <div style={{marginTop: '16px', display: 'flex', justifyContent: 'center'}}>
                    {!scrapedView && (
                        <button
                            onClick={handleAddAggregate}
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
                            + Add Aggregate
                        </button>
                    )}
                </div>
            </div>
        );
    }
);
