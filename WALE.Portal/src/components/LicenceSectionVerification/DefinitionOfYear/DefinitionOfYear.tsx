import {useState, useImperativeHandle, forwardRef} from 'react';
import {
    type Licence,
    DefinitionOfYear as DefinitionOfYearModel,
    ContainedInInformation,
    InformationSource,
    LicenceSectionVerification,
    NullableOfAbstractionPeriodType
} from "../../../api/generated/apiClient.ts";
import {type ILicenceSectionBody, type LicenceSectionBodyProps} from "../LicenceSection";
import {DefinitionOfYearItem, DEFINITION_OF_YEAR_ITEM_ID, DEFINITION_OF_YEAR_SECTION_NAME} from "./DefinitionOfYearItem";
import {LicenceSectionVerificationInfo} from "../LicenceSectionVerificationInfo";
import {getVerificationTypeBackgroundColor} from "../../../utils/verificationUtils.ts";

interface DefinitionOfYearProps extends LicenceSectionBodyProps {
    licence?: Licence;
    currentLicence?: Licence | null;
    onJumpToPage?: (pageNumber: number) => void;
    scrapedView?: boolean;
    history?: LicenceSectionVerification[];
}

const copy = (value?: DefinitionOfYearModel | null) => value ? DefinitionOfYearModel.fromJS(value) : null;

const noneButtonStyle = (type: string, enabled: boolean) => ({
    padding: '6px 20px',
    backgroundColor: getVerificationTypeBackgroundColor(type),
    color: 'white',
    border: 'none',
    borderRadius: '4px',
    cursor: enabled ? 'pointer' : 'not-allowed',
    opacity: enabled ? 1 : 0.5,
    fontWeight: '600',
    fontSize: '0.85rem'
});

export const DefinitionOfYear = forwardRef<ILicenceSectionBody, DefinitionOfYearProps>(
    ({licence, currentLicence, onJumpToPage, onItemVerificationRequested, outputListDataItem, scrapedView, history}, ref) => {
        const [definitionOfYear, setDefinitionOfYear] = useState<DefinitionOfYearModel | null>(null);
        const [scrapedData, setScrapedData] = useState<DefinitionOfYearModel | null>(null);
        const [snapshotData, setSnapshotData] = useState<DefinitionOfYearModel | null>(null);

        const [isEditing, setIsEditing] = useState(false);
        const [isAddingNew, setIsAddingNew] = useState(false);
        const [isWaitingForVerification, setIsWaitingForVerification] = useState(false);

        const latestVerification = (history || [])
            .filter(v => v.licenceSectionName === DEFINITION_OF_YEAR_SECTION_NAME && v.licenceSectionItemId === DEFINITION_OF_YEAR_ITEM_ID)
            .sort((a, b) => {
                const dateA = a.createdDateTimeUtc ? new Date(a.createdDateTimeUtc).getTime() : 0;
                const dateB = b.createdDateTimeUtc ? new Date(b.createdDateTimeUtc).getTime() : 0;
                return dateB - dateA;
            })[0];

        const latestType = latestVerification?.verificationType;
        const canConfirmNone = latestType !== 'RequestBusinessReview';
        const canRequestBusinessReview = latestType !== 'RequestBusinessReview';
        const canCompleteBusinessReview = latestType !== 'CompleteBusinessReview';

        // There is only ever one Definition of Year, so the item id is ignored
        useImperativeHandle(ref, () => ({
            getData: async () => definitionOfYear ?? undefined,
            getScrapedData: async () => scrapedData ?? undefined,
            getSnapshotData: async () => snapshotData ?? undefined,
            onVerificationCancelled: () => {
                setIsWaitingForVerification(false);
            }
        }), [definitionOfYear, scrapedData, snapshotData]);

        // Re-derive the working copies whenever the source licences change (adjusting state during render)
        const [sources, setSources] = useState<[Licence | undefined, Licence | null | undefined, boolean | undefined] | null>(null);
        if (!sources || sources[0] !== licence || sources[1] !== currentLicence || sources[2] !== scrapedView) {
            setSources([licence, currentLicence, scrapedView]);

            const scraped = licence?.definitionOfYear;
            setScrapedData(copy(scraped));

            if (scrapedView) {
                setDefinitionOfYear(copy(scraped));
            } else if (currentLicence) {
                const current = currentLicence.definitionOfYear;
                setDefinitionOfYear(copy(current));
                setSnapshotData(copy(current));
            }
        }

        const handleAdd = () => {
            setDefinitionOfYear(new DefinitionOfYearModel({
                periodType: NullableOfAbstractionPeriodType.SetPeriod,
                startDate: '',
                endDate: '',
                inclusive: true,
                containedIn: [new ContainedInInformation({source: InformationSource.Document, sectionName: '', linkReason: ''})]
            }));
            setIsEditing(true);
            setIsAddingNew(true);
            setIsWaitingForVerification(false);
        };

        const handleDiscard = () => {
            setDefinitionOfYear(copy(snapshotData));
            setIsEditing(false);
            setIsAddingNew(false);
        };

        const handleOverride = () => {
            if (isEditing) {
                setIsWaitingForVerification(true);
                onItemVerificationRequested?.(isAddingNew ? 'Added' : 'Edit', DEFINITION_OF_YEAR_ITEM_ID);
            } else {
                setIsEditing(true);
                setIsAddingNew(false);
                setIsWaitingForVerification(false);
            }
        };

        if (!definitionOfYear) {
            return (
                <div style={{padding: '8px', textAlign: 'center'}}>
                    <p style={{color: '#888', marginBottom: '16px'}}>No definition of year found.</p>
                    {latestVerification && (
                        <LicenceSectionVerificationInfo verification={latestVerification}/>
                    )}
                    {!scrapedView && (
                        <div style={{
                            display: 'flex',
                            flexDirection: 'column',
                            alignItems: 'center',
                            gap: '8px',
                            marginTop: latestVerification ? '12px' : '0'
                        }}>
                            <button
                                disabled={!canConfirmNone}
                                onClick={() => onItemVerificationRequested?.('ConfirmNone', DEFINITION_OF_YEAR_ITEM_ID)}
                                style={noneButtonStyle('Confirmed', canConfirmNone)}
                            >
                                Confirm No Definition of Year
                            </button>
                            <button
                                disabled={!canRequestBusinessReview}
                                onClick={() => onItemVerificationRequested?.('RequestBusinessReview', DEFINITION_OF_YEAR_ITEM_ID)}
                                style={noneButtonStyle('RequestBusinessReview', canRequestBusinessReview)}
                            >
                                Request Business Review - No Definition of Year
                            </button>
                            <button
                                disabled={!canCompleteBusinessReview}
                                onClick={() => onItemVerificationRequested?.('CompleteBusinessReview', DEFINITION_OF_YEAR_ITEM_ID)}
                                style={noneButtonStyle('CompleteBusinessReview', canCompleteBusinessReview)}
                            >
                                Complete Business Review - No Definition of Year
                            </button>
                            <button
                                onClick={handleAdd}
                                style={{
                                    marginTop: '8px',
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
                                + Add Definition of Year
                            </button>
                        </div>
                    )}
                </div>
            );
        }

        return (
            <div style={{padding: '8px'}}>
                <DefinitionOfYearItem
                    definitionOfYear={definitionOfYear}
                    isEditing={isEditing && !isWaitingForVerification}
                    onUpdate={setDefinitionOfYear}
                    onDiscard={handleDiscard}
                    onJumpToPage={onJumpToPage}
                    onVerify={() => onItemVerificationRequested?.('Confirm', DEFINITION_OF_YEAR_ITEM_ID)}
                    onReject={() => onItemVerificationRequested?.('Remove', DEFINITION_OF_YEAR_ITEM_ID)}
                    onRequestBusinessReview={() => onItemVerificationRequested?.('RequestBusinessReview', DEFINITION_OF_YEAR_ITEM_ID)}
                    onCompleteBusinessReview={() => onItemVerificationRequested?.('CompleteBusinessReview', DEFINITION_OF_YEAR_ITEM_ID)}
                    onOverride={handleOverride}
                    outputListDataItem={outputListDataItem}
                    scrapedView={scrapedView}
                    history={history}
                />
            </div>
        );
    }
);
