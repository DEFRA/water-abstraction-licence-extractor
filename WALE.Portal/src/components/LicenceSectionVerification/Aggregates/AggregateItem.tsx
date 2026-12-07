import React from "react";
import {
    Aggregate,
    ContainedInInformation,
    AbstractionLimit,
    Point,
    Purpose,
    TimePeriod,
    TimeCutoff,
    PrimaryType,
    NullableOfSubType,
    LimitPeriodType,
    NullableOfCutoffType,
    InformationSource,
    LicenceSectionVerification,
    LinkedLicence,
    OutputListDataItem,
    AggregateDifferenceReason
} from "../../../api/generated/apiClient.ts";
import {ValidationError} from "../ValidationError.tsx";
import {ContainedInList} from "../ContainedInList.tsx";
import {ContainedInEdit} from "../ContainedInEdit.tsx";
import {VerificationActions} from "../VerificationActions.tsx";
import {CollapsibleItem} from "../CollapsibleItem.tsx";
import {getFlaggedItem, groupLinkedLicencesByFollowOn} from "../../../utils/verificationUtils.ts";
import {useFileIdMap} from "../../../utils/useFileIdMap.tsx";
import {VarTag} from "../../VarTag.tsx";

interface AggregateItemProps {
    aggregate?: Aggregate;
    itemId?: string;
    isEditing?: boolean;
    isAddingNew?: boolean;
    onUpdate?: (updated: Aggregate) => void;
    onRemove?: () => void;
    onDiscard?: () => void;
    onJumpToPage?: (pageNumber: number) => void;
    onVerify?: () => void;
    onReject?: () => void;
    onOverride?: () => void;
    onRequestBusinessReview?: () => void;
    onCompleteBusinessReview?: () => void;
    onOpenReport?: (fileId: string, licenceId: number, matchesResultId: number) => void;
    outputListDataItem?: OutputListDataItem;
    scrapedView?: boolean;
    history?: LicenceSectionVerification[];
    linkedLicenceOptions?: LinkedLicence[];
    pointDescriptions?: Map<string, string>;
    purposeDescriptions?: Map<string, string>;
    isNotReadOnly?: boolean;
    // Set when this aggregate is a variation nested in another licence's aggregate
    parentAggregate?: Aggregate;
    variationReasons?: AggregateDifferenceReason[];
    percentageSimilarity?: number;
}

const UNRECOGNISED_LINKED_LICENCE_MESSAGE = "This licence number is not in the document's current Linked Licences list";
const NO_LINKED_LICENCE_OPTIONS_MESSAGE = 'A Linked Licence must be added in the Linked Licences section before it can be added to an Aggregate';

const labelStyle: React.CSSProperties = {display: 'block', fontSize: '0.75rem', marginBottom: '4px', fontWeight: 600};
const topLevelLabelStyle: React.CSSProperties = {display: 'block', fontSize: '0.9rem', marginBottom: '4px', fontWeight: 600};
const inputStyle: React.CSSProperties = {width: '100%', height: '30px', padding: '4px 8px', border: '1px solid #d9d9d9', borderRadius: '4px', boxSizing: 'border-box'};
const rowStyle: React.CSSProperties = {display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(180px, 1fr))', gap: '12px', alignItems: 'end'};
const cardStyle: React.CSSProperties = {marginBottom: '10px', padding: '10px', border: '1px solid #eee', borderRadius: '4px', backgroundColor: 'white'};
const addButtonStyle: React.CSSProperties = {padding: '4px 12px', fontSize: '0.8rem', backgroundColor: '#52c41a', color: 'white', border: 'none', borderRadius: '4px', cursor: 'pointer'};
const removeButtonStyle: React.CSSProperties = {height: '30px', padding: '4px 8px', fontSize: '0.75rem', backgroundColor: '#ff7875', color: 'white', border: 'none', borderRadius: '4px', cursor: 'pointer', boxSizing: 'border-box'};
const lookupDescriptionStyle: React.CSSProperties = {margin: '6px 0 0 0', fontSize: '0.8rem', color: '#555'};
const removeButtonDisabledStyle: React.CSSProperties = {...removeButtonStyle, backgroundColor: '#f5f5f5', color: 'rgba(0, 0, 0, 0.25)', border: '1px solid #d9d9d9', cursor: 'not-allowed'};
const addButtonDisabledStyle: React.CSSProperties = {...addButtonStyle, backgroundColor: '#f5f5f5', color: 'rgba(0, 0, 0, 0.25)', border: '1px solid #d9d9d9', cursor: 'not-allowed'};

// e.g. DifferentOrderOnly -> "Different order only"
const toWords = (value?: string) => value
    ? value.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/ ([A-Z])/g, (_, c: string) => ` ${c.toLowerCase()}`)
    : 'Unknown';

const LIMIT_UNITS_OPTIONS = [
    'megalitres', 'litres', 'thousand cubic metres', 'cubic metres',
    'megagallons', 'thousand gallons', 'million gallons', 'gallons'
];

export const AggregateItem = ({
                                   aggregate: aggregateProp,
                                   itemId,
                                   isEditing,
                                   onUpdate,
                                   onDiscard,
                                   onJumpToPage,
                                   onVerify,
                                   onReject,
                                   onOverride,
                                   onRequestBusinessReview,
                                   onCompleteBusinessReview,
                                   outputListDataItem,
                                   scrapedView,
                                   history,
                                   linkedLicenceOptions,
                                   pointDescriptions,
                                   purposeDescriptions,
                                  isNotReadOnly = true,
                                   parentAggregate,
                                   variationReasons,
                                   percentageSimilarity,
                                   onOpenReport,
                               }: AggregateItemProps) => {
    const {getFileId, getLicenceId, getMatchesResultId} = useFileIdMap();
    const [errors, setErrors] = React.useState<Record<string, string>>({});
    const [showTimePeriod, setShowTimePeriod] = React.useState<boolean>(!!aggregateProp?.timePeriod);
    const [showTimeCutoff, setShowTimeCutoff] = React.useState<boolean>(!!aggregateProp?.timeCutoff);
    const aggregate = aggregateProp;

    // AggregateItem is not remounted between edit sessions (stable key={index} in Aggregates.tsx's
    // list, and discard restores data into the same slot), so plain useState initializers only run
    // once. Re-derive the show/hide toggles — and clear stale errors — every time editing (re)starts.
    React.useEffect(() => {
        if (isEditing) {
            setShowTimePeriod(!!aggregate?.timePeriod);
            setShowTimeCutoff(!!aggregate?.timeCutoff);
            setErrors({});
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [isEditing]);

    if (!aggregate) {
        return null;
    }

    const limits = (aggregate.limits ?? []) as AbstractionLimit[];
    const containedIn = (aggregate.containedIn ?? []) as ContainedInInformation[];
    const points = (aggregate.points ?? []) as Point[];
    const purposes = (aggregate.purposes ?? []) as Purpose[];
    const linkedLicences = aggregate.linkedLicences ?? [];
    const linkedLicenceOptionNumbers = (linkedLicenceOptions ?? [])
        .map(ll => ll.licenceNumber)
        .filter((n): n is string => !!n);
    const isLinkedLicenceUnrecognised = (licenceNumber: string) =>
        !!licenceNumber && !linkedLicenceOptionNumbers.includes(licenceNumber);
    const lookupPointDescription = (id?: string) => pointDescriptions?.get(id?.trim() ?? '');
    const lookupPurposeDescription = (id?: string) => purposeDescriptions?.get(id?.trim() ?? '');

    const update = (changes: Partial<Aggregate>) => {
        if (onUpdate) {
            onUpdate(new Aggregate({...aggregate, ...changes}));
        }
    };

    const handleChange = (field: keyof Aggregate, value: any) => update({[field]: value} as Partial<Aggregate>);

    const parentLicenceNumber = parentAggregate?.sourceLicenceNumber;
    const parentFileId = getFileId(parentLicenceNumber);
    const parentLicenceId = getLicenceId(parentLicenceNumber);
    const parentMatchesResultId = getMatchesResultId(parentLicenceNumber);
    const variationDetails = parentAggregate && (
        <div style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}>
            <p style={{margin: '0 0 8px 0'}}>
                <strong>Variation of:</strong>{' '}
                {parentFileId && parentLicenceId !== undefined && parentMatchesResultId !== undefined ? (
                    <a href="#" title={`Open ${parentLicenceNumber}`} onClick={(e) => {
                        e.preventDefault();
                        onOpenReport?.(parentFileId, parentLicenceId, parentMatchesResultId);
                    }}>{parentAggregate.id || 'N/A'}</a>
                ) : (
                    parentAggregate.id || 'N/A'
                )}
                {parentLicenceNumber && ` (${parentLicenceNumber})`}
            </p>
            {percentageSimilarity != null && (
                <p style={{margin: '0 0 8px 0'}}><strong>Similarity:</strong> {percentageSimilarity}%</p>
            )}
            <strong>Variation reasons:</strong>
            {variationReasons && variationReasons.length > 0 ? (
                <ul style={{margin: '4px 0 0 0', paddingLeft: '20px'}}>
                    {variationReasons.map((reason, reasonIdx) => (
                        <li key={reasonIdx}>
                            {toWords(reason.name)}
                            {(reason.detail ?? []).length > 0 && (
                                <ul style={{paddingLeft: '16px', color: '#555'}}>
                                    {reason.detail!.map((detail, detailIdx) => <li key={detailIdx}>{detail}</li>)}
                                </ul>
                            )}
                        </li>
                    ))}
                </ul>
            ) : ' N/A'}
        </div>
    );

    // --- Linked Licences (string[], affects Id) ---
    const isLicenceToLicence = aggregate.primaryType === PrimaryType.LicenceToLicence;
    const handleAddLinkedLicence = () => update({linkedLicences: [...linkedLicences, '']});
    const handleLinkedLicenceChange = (index: number, value: string) => {
        const next = [...linkedLicences];
        next[index] = value;
        update({linkedLicences: next});
    };
    const handleRemoveLinkedLicence = (index: number) =>
        update({linkedLicences: linkedLicences.filter((_, i) => i !== index)});

    // --- ContainedIn ---
    const handleAddContainedIn = () => {
        setErrors({});
        const newSection = new ContainedInInformation({
            source: InformationSource.Document,
            sectionName: '',
            linkReason: ''
        });
        update({containedIn: [...containedIn, newSection]});
    };
    const handleContainedInChange = (index: number, field: keyof ContainedInInformation, value: any) => {
        const next = [...containedIn];
        next[index] = new ContainedInInformation({...next[index], [field]: value});
        update({containedIn: next});
    };
    const handleRemoveContainedIn = (index: number) =>
        update({containedIn: containedIn.filter((_, i) => i !== index)});

    // --- Points (top-level) ---
    const handleAddPoint = () => update({points: [...points, new Point({id: '', description: ''})]});
    const handlePointChange = (index: number, field: keyof Point, value: any) => {
        const next = [...points];
        next[index] = new Point({...next[index], [field]: value});
        update({points: next});
    };
    const handleRemovePoint = (index: number) => update({points: points.filter((_, i) => i !== index)});

    // --- Purposes (top-level) ---
    const handleAddPurpose = () => update({purposes: [...purposes, new Purpose({id: '', description: ''})]});
    const handlePurposeChange = (index: number, field: keyof Purpose, value: any) => {
        const next = [...purposes];
        next[index] = new Purpose({...next[index], [field]: value});
        update({purposes: next});
    };
    const handleRemovePurpose = (index: number) => update({purposes: purposes.filter((_, i) => i !== index)});

    // --- Limits (each with its own nested points/purposes) ---
    const handleAddLimit = () => update({
        limits: [...limits, new AbstractionLimit({points: [], purposes: []})]
    });
    const handleLimitChange = (index: number, field: keyof AbstractionLimit, value: any) => {
        const next = [...limits];
        next[index] = new AbstractionLimit({...next[index], [field]: value});
        update({limits: next});
    };
    const handleRemoveLimit = (index: number) => update({limits: limits.filter((_, i) => i !== index)});

    // --- TimePeriod / TimeCutoff ---
    const handleTimePeriodChange = (field: keyof TimePeriod, value: any) =>
        update({timePeriod: new TimePeriod({...aggregate.timePeriod, [field]: value})});
    const handleTimeCutoffChange = (field: keyof TimeCutoff, value: any) =>
        update({timeCutoff: new TimeCutoff({...aggregate.timeCutoff, [field]: value})});

    const handleShowTimePeriodToggle = (checked: boolean) => {
        setShowTimePeriod(checked);
        if (checked && !aggregate.timePeriod) {
            update({timePeriod: new TimePeriod({startDate: '', endDate: '', inclusive: false})});
        }
        // unchecking: don't touch aggregate.timePeriod here — only nulled at save time in handleEdit
    };
    const handleShowTimeCutoffToggle = (checked: boolean) => {
        setShowTimeCutoff(checked);
        if (checked && !aggregate.timeCutoff) {
            update({timeCutoff: new TimeCutoff({cutoffType: NullableOfCutoffType.NotApplicable, date: ''})});
        }
        // unchecking: don't touch aggregate.timeCutoff here — only nulled at save time in handleEdit
    };

    const handleEdit = () => {
        const newErrors: Record<string, string> = {};

        if (!aggregate.primaryType || aggregate.primaryType === PrimaryType.NotSet) {
            newErrors.primaryType = 'Primary Type is required';
        }
        // Sub Type is optional — not validated.

        if (aggregate.primaryType === PrimaryType.LicenceToLicence && linkedLicences.length === 0) {
            newErrors.linkedLicences = 'At least one Linked Licence is required when Primary Type is LicenceToLicence';
        }
        linkedLicences.forEach((ll, idx) => {
            if (!ll || !ll.trim()) newErrors[`linkedLicence_${idx}`] = 'Linked Licence cannot be empty';
        });

        if (showTimePeriod) {
            if (!aggregate.timePeriod?.startDate) newErrors.timePeriodStartDate = 'Start Date is required';
            if (!aggregate.timePeriod?.endDate) newErrors.timePeriodEndDate = 'End Date is required';
        }
        if (showTimeCutoff) {
            if (!aggregate.timeCutoff?.cutoffType) newErrors.timeCutoffType = 'Cutoff Type is required';
            if (!aggregate.timeCutoff?.date) newErrors.timeCutoffDate = 'Date is required';
        }

        limits.forEach((limit, idx) => {
            if (!limit.periodType) newErrors[`limit_${idx}_periodType`] = 'Period Type is required';
            if (limit.value === undefined || limit.value === null || Number.isNaN(limit.value)) {
                newErrors[`limit_${idx}_value`] = 'Value is required';
            }
            if (!limit.units) newErrors[`limit_${idx}_units`] = 'Units is required';
        });

        containedIn.forEach((section, idx) => {
            if (!section.sectionName || !section.sectionName.trim()) {
                newErrors[`containedIn_${idx}_sectionName`] = 'Section Name is required';
            }
        });

        points.forEach((point, idx) => {
            if (!(point.id?.trim() || point.altId?.trim() || point.description?.trim())) {
                newErrors[`point_${idx}`] = 'At least one of Id, AltId or Description is required';
            }
        });

        purposes.forEach((purpose, idx) => {
            if (!(purpose.id?.trim() || purpose.description?.trim())) {
                newErrors[`purpose_${idx}`] = 'At least one of Id or Description is required';
            }
        });

        setErrors(newErrors);
        if (Object.keys(newErrors).length > 0) {
            return;
        }

        // Null out hidden groups only now, at save time — never reactively on uncheck,
        // which would lose data if the user re-checks the box before saving.
        if (!showTimePeriod || !showTimeCutoff) {
            update({
                ...(!showTimePeriod ? {timePeriod: undefined} : {}),
                ...(!showTimeCutoff ? {timeCutoff: undefined} : {}),
            });
        }

        if (onOverride) {
            onOverride();
        }
    };

    const handleDiscardClick = (e: React.MouseEvent) => {
        e.preventDefault();
        setErrors({});
        if (onDiscard) {
            onDiscard();
        }
    };

    if (isEditing) {
        return (
            <div className="aggregate-item-edit" style={{
                padding: '16px',
                border: '1px solid #d9d9d9',
                borderRadius: '4px',
                marginBottom: '16px',
                backgroundColor: '#fafafa'
            }}>
                <p style={{margin: '0 0 16px 0', fontSize: '0.85rem', color: '#555'}}>
                    <strong>Source Licence:</strong> {aggregate.sourceLicenceNumber || 'N/A'} (version {aggregate.sourceLicenceVersionId || 'N/A'})
                </p>
                {variationDetails}

                <div style={rowStyle}>
                    <div>
                        <label style={topLevelLabelStyle}>Primary Type:</label>
                        <select
                            value={aggregate.primaryType ?? PrimaryType.NotSet}
                            onChange={(e) => handleChange('primaryType', e.target.value as PrimaryType)}
                            style={{...inputStyle, borderColor: errors.primaryType ? '#ff4d4f' : '#d9d9d9'}}
                        >
                            {Object.values(PrimaryType).map(v => <option key={v} value={v}>{v}</option>)}
                        </select>
                        <ValidationError message={errors.primaryType}/>
                    </div>
                    <div>
                        <label style={topLevelLabelStyle}>Sub Type:</label>
                        <select
                            value={aggregate.subType ?? NullableOfSubType.NotSet}
                            onChange={(e) => handleChange('subType', e.target.value as NullableOfSubType)}
                            style={{...inputStyle, borderColor: errors.subType ? '#ff4d4f' : '#d9d9d9'}}
                        >
                            {Object.values(NullableOfSubType).map(v => <option key={v} value={v}>{v}</option>)}
                        </select>
                        <ValidationError message={errors.subType}/>
                    </div>
                </div>

                <div style={{...rowStyle, marginTop: '12px'}}>
                    <div>
                        <label style={topLevelLabelStyle}>Document Identifier:</label>
                        <input type="text" value={aggregate.documentIdentifier || ''}
                               onChange={(e) => handleChange('documentIdentifier', e.target.value)}
                               style={inputStyle}/>
                    </div>
                </div>

                <div style={{marginTop: '12px'}}>
                    <label style={topLevelLabelStyle}>Description:</label>
                    <textarea value={aggregate.description || ''}
                              onChange={(e) => handleChange('description', e.target.value)}
                              rows={3}
                              style={{...inputStyle, width: '100%', boxSizing: 'border-box', resize: 'vertical'}}/>
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Linked Licences:</strong>
                        <button onClick={handleAddLinkedLicence} disabled={!isLicenceToLicence}
                                style={isLicenceToLicence ? addButtonStyle : addButtonDisabledStyle}>+ Add Linked Licence</button>
                    </div>
                    {isLicenceToLicence && linkedLicenceOptionNumbers.length === 0 && (
                        <ValidationError message={NO_LINKED_LICENCE_OPTIONS_MESSAGE} style={{color: '#faad14'}}/>
                    )}
                    {linkedLicences.length === 0 && <p style={{fontSize: '0.8rem', color: '#888'}}>None</p>}
                    <ValidationError message={errors.linkedLicences}/>
                    {linkedLicences.map((ll, idx) => {
                        const unrecognised = isLinkedLicenceUnrecognised(ll);
                        return (
                            <div key={idx} style={cardStyle}>
                                <div style={{display: 'flex', gap: '8px', alignItems: 'end'}}>
                                    <div style={{flex: 1}}>
                                        <label style={labelStyle}>Licence Number:</label>
                                        <div style={{display: 'flex', alignItems: 'center', gap: '6px'}}>
                                            <select value={ll}
                                                    onChange={(e) => handleLinkedLicenceChange(idx, e.target.value)}
                                                    style={{
                                                        ...inputStyle,
                                                        borderColor: errors[`linkedLicence_${idx}`]
                                                            ? '#ff4d4f'
                                                            : unrecognised ? '#faad14' : '#d9d9d9'
                                                    }}>
                                                <option value="">-- Select --</option>
                                                {unrecognised && <option value={ll}>{ll}</option>}
                                                {linkedLicenceOptionNumbers.map(number => (
                                                    <option key={number} value={number}>{number}</option>
                                                ))}
                                            </select>
                                            {unrecognised && (
                                                <span title={UNRECOGNISED_LINKED_LICENCE_MESSAGE}
                                                      style={{fontSize: '1rem', cursor: 'help'}}>⚠️</span>
                                            )}
                                        </div>
                                    </div>
                                    <button onClick={() => handleRemoveLinkedLicence(idx)} style={removeButtonStyle}>Remove</button>
                                </div>
                                <ValidationError
                                    message={errors[`linkedLicence_${idx}`] || (unrecognised ? UNRECOGNISED_LINKED_LICENCE_MESSAGE : undefined)}
                                    style={!errors[`linkedLicence_${idx}`] && unrecognised ? {color: '#faad14'} : undefined}
                                />
                            </div>
                        );
                    })}
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Time Period:</strong>
                        <label style={{fontSize: '0.8rem', display: 'flex', alignItems: 'center', cursor: 'pointer'}}>
                            <input type="checkbox" checked={showTimePeriod}
                                   onChange={(e) => handleShowTimePeriodToggle(e.target.checked)}
                                   style={{marginRight: '6px'}}/>
                            Include Time Period
                        </label>
                    </div>
                    {showTimePeriod && (
                        <div style={cardStyle}>
                            <div style={rowStyle}>
                                <div>
                                    <label style={labelStyle}>Start Date:</label>
                                    <input type="text" value={aggregate.timePeriod?.startDate || ''}
                                           onChange={(e) => handleTimePeriodChange('startDate', e.target.value)}
                                           style={{...inputStyle, borderColor: errors.timePeriodStartDate ? '#ff4d4f' : '#d9d9d9'}}/>
                                    <ValidationError message={errors.timePeriodStartDate}/>
                                </div>
                                <div>
                                    <label style={labelStyle}>End Date:</label>
                                    <input type="text" value={aggregate.timePeriod?.endDate || ''}
                                           onChange={(e) => handleTimePeriodChange('endDate', e.target.value)}
                                           style={{...inputStyle, borderColor: errors.timePeriodEndDate ? '#ff4d4f' : '#d9d9d9'}}/>
                                    <ValidationError message={errors.timePeriodEndDate}/>
                                </div>
                                <div>
                                    <label style={{fontSize: '0.75rem', height: '30px', display: 'flex', alignItems: 'center', cursor: 'pointer'}}>
                                        <input type="checkbox" checked={!!aggregate.timePeriod?.inclusive}
                                               onChange={(e) => handleTimePeriodChange('inclusive', e.target.checked)}
                                               style={{marginRight: '6px'}}/>
                                        Inclusive
                                    </label>
                                    <ValidationError message={undefined}/>
                                </div>
                            </div>
                        </div>
                    )}
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Time Cutoff:</strong>
                        <label style={{fontSize: '0.8rem', display: 'flex', alignItems: 'center', cursor: 'pointer'}}>
                            <input type="checkbox" checked={showTimeCutoff}
                                   onChange={(e) => handleShowTimeCutoffToggle(e.target.checked)}
                                   style={{marginRight: '6px'}}/>
                            Include Time Cutoff
                        </label>
                    </div>
                    {showTimeCutoff && (
                        <div style={cardStyle}>
                            <div style={rowStyle}>
                                <div>
                                    <label style={labelStyle}>Cutoff Type:</label>
                                    <select value={aggregate.timeCutoff?.cutoffType ?? NullableOfCutoffType.NotApplicable}
                                            onChange={(e) => handleTimeCutoffChange('cutoffType', e.target.value as NullableOfCutoffType)}
                                            style={{...inputStyle, borderColor: errors.timeCutoffType ? '#ff4d4f' : '#d9d9d9'}}>
                                        {Object.values(NullableOfCutoffType).map(v => <option key={v} value={v}>{v}</option>)}
                                    </select>
                                    <ValidationError message={errors.timeCutoffType}/>
                                </div>
                                <div>
                                    <label style={labelStyle}>Date:</label>
                                    <input type="text" value={aggregate.timeCutoff?.date || ''}
                                           onChange={(e) => handleTimeCutoffChange('date', e.target.value)}
                                           style={{...inputStyle, borderColor: errors.timeCutoffDate ? '#ff4d4f' : '#d9d9d9'}}/>
                                    <ValidationError message={errors.timeCutoffDate}/>
                                </div>
                            </div>
                        </div>
                    )}
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Contained In:</strong>
                        <button onClick={handleAddContainedIn} style={addButtonStyle}>+ Add Section</button>
                    </div>
                    {containedIn.length === 0 && <p style={{fontSize: '0.8rem', color: '#888'}}>None</p>}
                    <ContainedInEdit
                        sections={containedIn}
                        onChange={handleContainedInChange}
                        onRemove={handleRemoveContainedIn}
                        onJumpToPage={onJumpToPage}
                        canRemove={() => containedIn.length > 1}
                        getFieldError={(idx, field) => field === 'sectionName' ? errors[`containedIn_${idx}_sectionName`] : undefined}
                    />
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Points:</strong>
                        <button onClick={handleAddPoint} style={addButtonStyle}>+ Add Point</button>
                    </div>
                    {points.length === 0 && <p style={{fontSize: '0.8rem', color: '#888'}}>None</p>}
                    {points.map((point, idx) => (
                        <div key={idx} style={cardStyle}>
                            <div style={{display: 'flex', gap: '8px', alignItems: 'end'}}>
                                <div style={{flex: '0 0 100px'}}>
                                    <label style={labelStyle}>Document Identifier:</label>
                                    <input type="text" value={point.id || ''}
                                           onChange={(e) => handlePointChange(idx, 'id', e.target.value)} style={inputStyle}/>
                                </div>
                                <div style={{flex: '0 0 100px'}}>
                                    <label style={labelStyle}>Alt Id:</label>
                                    <input type="text" value={point.altId || ''}
                                           onChange={(e) => handlePointChange(idx, 'altId', e.target.value)} style={inputStyle}/>
                                </div>
                                <div style={{flex: 1}}>
                                    <label style={labelStyle}>Description:</label>
                                    <input type="text" value={point.description || ''}
                                           onChange={(e) => handlePointChange(idx, 'description', e.target.value)} style={inputStyle}/>
                                </div>
                                <button onClick={() => handleRemovePoint(idx)} disabled={points.length <= 1}
                                        style={points.length <= 1 ? removeButtonDisabledStyle : removeButtonStyle}>Remove</button>
                            </div>
                            {lookupPointDescription(point.id) && (
                                <p style={lookupDescriptionStyle}>
                                    <strong>Value:</strong> {lookupPointDescription(point.id)}
                                </p>
                            )}
                            <ValidationError message={errors[`point_${idx}`]}/>
                        </div>
                    ))}
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Purposes:</strong>
                        <button onClick={handleAddPurpose} style={addButtonStyle}>+ Add Purpose</button>
                    </div>
                    {purposes.length === 0 && <p style={{fontSize: '0.8rem', color: '#888'}}>None</p>}
                    {purposes.map((purpose, idx) => (
                        <div key={idx} style={cardStyle}>
                            <div style={{display: 'flex', gap: '8px', alignItems: 'end'}}>
                                <div style={{flex: '0 0 100px'}}>
                                    <label style={labelStyle}>Document Identifier:</label>
                                    <input type="text" value={purpose.id || ''}
                                           onChange={(e) => handlePurposeChange(idx, 'id', e.target.value)} style={inputStyle}/>
                                </div>
                                <div style={{flex: 1}}>
                                    <label style={labelStyle}>Description:</label>
                                    <input type="text" value={purpose.description || ''}
                                           onChange={(e) => handlePurposeChange(idx, 'description', e.target.value)} style={inputStyle}/>
                                </div>
                                <button onClick={() => handleRemovePurpose(idx)} disabled={purposes.length <= 1}
                                        style={purposes.length <= 1 ? removeButtonDisabledStyle : removeButtonStyle}>Remove</button>
                            </div>
                            {lookupPurposeDescription(purpose.id) && (
                                <p style={lookupDescriptionStyle}>
                                    <strong>Value:</strong> {lookupPurposeDescription(purpose.id)}
                                </p>
                            )}
                            <ValidationError message={errors[`purpose_${idx}`]}/>
                        </div>
                    ))}
                </div>

                <div style={{marginTop: '16px'}}>
                    <div style={{display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: '8px'}}>
                        <strong style={{fontSize: '0.9rem'}}>Limits:</strong>
                        <button onClick={handleAddLimit} style={addButtonStyle}>+ Add Limit</button>
                    </div>
                    {limits.length === 0 && <p style={{fontSize: '0.8rem', color: '#888'}}>None</p>}
                    {limits.map((limit, limitIdx) => {
                        return (
                            <div key={limitIdx} style={cardStyle}>
                                <div style={{display: 'flex', gap: '12px', alignItems: 'end', flexWrap: 'nowrap'}}>
                                    <div style={{flex: 1, minWidth: 0}}>
                                        <label style={labelStyle}>Value:</label>
                                        <input type="number" value={limit.value ?? ''}
                                               onChange={(e) => handleLimitChange(limitIdx, 'value', e.target.value === '' ? undefined : Number(e.target.value))}
                                               style={{...inputStyle, borderColor: errors[`limit_${limitIdx}_value`] ? '#ff4d4f' : '#d9d9d9'}}/>
                                        <ValidationError message={errors[`limit_${limitIdx}_value`]}/>
                                    </div>
                                    <div style={{flex: 1, minWidth: 0}}>
                                        <label style={labelStyle}>Units:</label>
                                        <select value={limit.units || ''}
                                                onChange={(e) => handleLimitChange(limitIdx, 'units', e.target.value || undefined)}
                                                style={{...inputStyle, borderColor: errors[`limit_${limitIdx}_units`] ? '#ff4d4f' : '#d9d9d9'}}>
                                            <option value="">-- Select --</option>
                                            {LIMIT_UNITS_OPTIONS.map(u => <option key={u} value={u}>{u}</option>)}
                                        </select>
                                        <ValidationError message={errors[`limit_${limitIdx}_units`]}/>
                                    </div>
                                    <div style={{flex: 1, minWidth: 0}}>
                                        <label style={labelStyle}>Period Type:</label>
                                        <select value={limit.periodType ?? ''}
                                                onChange={(e) => handleLimitChange(limitIdx, 'periodType', e.target.value === '' ? undefined : e.target.value as LimitPeriodType)}
                                                style={{...inputStyle, borderColor: errors[`limit_${limitIdx}_periodType`] ? '#ff4d4f' : '#d9d9d9'}}>
                                            <option value="">-- Select --</option>
                                            {Object.values(LimitPeriodType).filter(v => v !== LimitPeriodType.InTotal).map(v => <option key={v} value={v}>{v}</option>)}
                                        </select>
                                        <ValidationError message={errors[`limit_${limitIdx}_periodType`]}/>
                                    </div>
                                    <div style={{flex: '0 0 auto'}}>
                                        <button onClick={() => handleRemoveLimit(limitIdx)} disabled={limits.length <= 1}
                                                style={{...(limits.length <= 1 ? removeButtonDisabledStyle : removeButtonStyle), whiteSpace: 'nowrap'}}>Remove</button>
                                        <ValidationError message={undefined}/>
                                    </div>
                                </div>
                            </div>
                        );
                    })}
                </div>

                <div style={{display: 'flex', gap: '8px', marginTop: '24px', justifyContent: 'flex-end'}}>
                    <button
                        onClick={handleEdit}
                        style={{
                            padding: '6px 20px',
                            backgroundColor: '#1890ff',
                            color: 'white',
                            border: 'none',
                            borderRadius: '4px',
                            cursor: 'pointer',
                            fontWeight: '600'
                        }}
                    >
                        Save
                    </button>
                    <button
                        onClick={handleDiscardClick}
                        style={{
                            padding: '6px 20px',
                            backgroundColor: '#f0f0f0',
                            color: 'rgba(0, 0, 0, 0.85)',
                            border: '1px solid #d9d9d9',
                            borderRadius: '4px',
                            cursor: 'pointer',
                            fontWeight: '600'
                        }}
                    >
                        Discard
                    </button>
                </div>
            </div>
        );
    }

    const flaggedItem = getFlaggedItem(outputListDataItem, 'Aggregates', itemId);

    const summary = (
        <div style={{fontSize: '0.9rem'}}>
            <strong>{aggregate.id || 'N/A'}</strong>
            <VarTag parentAggregateId={parentAggregate?.id}/>
            {flaggedItem && ' 🚩'}
            {flaggedItem?.flagReason && <span> {flaggedItem.flagReason}</span>}
        </div>
    );

    return (
        <CollapsibleItem summary={summary}>
            {variationDetails}
            <div style={{marginBottom: '8px'}}>
                <p style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}><strong>Id:</strong> {aggregate.id || 'N/A'}</p>
                <p style={{margin: '0 0 8px 0', fontSize: '0.9rem', display: 'flex', gap: '24px'}}>
                    <span><strong>Primary Type:</strong> {aggregate.primaryType || 'N/A'}</span>
                    <span><strong>Sub Type:</strong> {aggregate.subType || 'N/A'}</span>
                </p>
                <p style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}><strong>Document Identifier:</strong> {aggregate.documentIdentifier || 'N/A'}</p>
                <p style={{margin: 0, fontSize: '0.9rem', whiteSpace: 'pre-wrap'}}><strong>Description:</strong> {aggregate.description || 'N/A'}</p>
            </div>
            {linkedLicences.length > 0 && (
                <div style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}>
                    <strong>Linked Licences:</strong>
                    {groupLinkedLicencesByFollowOn(linkedLicences, linkedLicenceOptions ?? []).map((group, groupIdx) => (
                        <div key={groupIdx}>
                            {group.map((stage, stageIdx) => (
                                <React.Fragment key={stageIdx}>
                                    {stageIdx > 0 && ' -> '}
                                    {stage.map((entry, entryIdx) => {
                                        const unrecognised = isLinkedLicenceUnrecognised(entry.licenceNumber);
                                        return (
                                            <React.Fragment key={entry.licenceNumber}>
                                                {entryIdx > 0 && ', '}
                                                <span title={unrecognised ? UNRECOGNISED_LINKED_LICENCE_MESSAGE : undefined}
                                                      style={unrecognised ? {
                                                          display: 'inline-block',
                                                          border: '1px solid #faad14',
                                                          borderRadius: '4px',
                                                          padding: '0 4px',
                                                          cursor: 'help'
                                                      } : undefined}>
                                                    <span style={entry.isScraped ? {textDecoration: 'underline'} : undefined}>
                                                        {entry.licenceNumber}
                                                    </span>
                                                    {unrecognised ? ' ⚠️' : ''}
                                                </span>
                                            </React.Fragment>
                                        );
                                    })}
                                </React.Fragment>
                            ))}
                        </div>
                    ))}
                </div>
            )}
            {aggregate.timePeriod && (
                <p style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}>
                    <strong>Time Period:</strong> {aggregate.timePeriod.startDate || 'N/A'} to {aggregate.timePeriod.endDate || 'N/A'}
                    {aggregate.timePeriod.inclusive ? ' (Inclusive)' : ' (Exclusive)'}
                </p>
            )}
            {aggregate.timeCutoff && (
                <p style={{margin: '0 0 8px 0', fontSize: '0.9rem'}}>
                    <strong>Time Cutoff:</strong> {aggregate.timeCutoff.cutoffType || 'N/A'}
                    {aggregate.timeCutoff.date ? ` ${aggregate.timeCutoff.date}` : ''}
                </p>
            )}
            {limits.length > 0 && (
                <div style={{marginTop: '12px', fontSize: '0.9rem'}}>
                    <strong style={{display: 'block', marginBottom: '8px'}}>Limits:</strong>
                    <ul style={{margin: 0, padding: 0, listStyle: 'none'}}>
                        {limits.map((limit, idx) => (
                            <li key={idx} style={{marginBottom: '8px', padding: '8px', backgroundColor: '#f9f9f9', borderRadius: '4px'}}>
                                <div style={{display: 'flex', flexWrap: 'wrap', gap: '8px 16px', alignItems: 'center'}}>
                                    <div><strong>Value:</strong> {limit.value ?? 'N/A'}</div>
                                    <div><strong>Units:</strong> {limit.units || 'N/A'}</div>
                                    <div><strong>Period Type:</strong> {limit.periodType || 'N/A'}</div>
                                    {limit.isAverage && (
                                        <div><strong>Average Period:</strong> {limit.averagePeriod ?? 'N/A'}</div>
                                    )}
                                    {limit.implicitLimit && (
                                        <div><strong>Implicit Limit:</strong> Yes</div>
                                    )}
                                    {limit.valueAdditionalText && (
                                        <div><strong>Additional Text:</strong> {limit.valueAdditionalText}</div>
                                    )}
                                </div>
                            </li>
                        ))}
                    </ul>
                </div>
            )}
            {points.length > 0 && (
                <div style={{marginTop: '12px', fontSize: '0.9rem'}}>
                    <strong style={{display: 'block', marginBottom: '8px'}}>Points:</strong>
                    <ul style={{margin: 0, padding: 0, listStyle: 'none'}}>
                        {points.map((point, idx) => (
                            <li key={idx} style={{marginBottom: '4px', padding: '6px 8px', backgroundColor: '#f9f9f9', borderRadius: '4px'}}>
                                {[point.id, point.altId, point.description?.trim() || lookupPointDescription(point.id)].filter(v => v && v.trim()).join(' / ') || 'N/A'}
                            </li>
                        ))}
                    </ul>
                </div>
            )}
            {purposes.length > 0 && (
                <div style={{marginTop: '12px', fontSize: '0.9rem'}}>
                    <strong style={{display: 'block', marginBottom: '8px'}}>Purposes:</strong>
                    <ul style={{margin: 0, padding: 0, listStyle: 'none'}}>
                        {purposes.map((purpose, idx) => (
                            <li key={idx} style={{marginBottom: '4px', padding: '6px 8px', backgroundColor: '#f9f9f9', borderRadius: '4px'}}>
                                {[purpose.id, purpose.description?.trim() || lookupPurposeDescription(purpose.id)].filter(v => v && v.trim()).join(' / ') || 'N/A'}
                            </li>
                        ))}
                    </ul>
                </div>
            )}
            <ContainedInList sections={containedIn} onJumpToPage={onJumpToPage}/>
            {isNotReadOnly && ( 
            <VerificationActions
                scrapedView={scrapedView}
                history={history}
                licenceSectionName="Aggregates"
                itemId={itemId}
                onVerify={onVerify}
                onReject={onReject}
                onOverride={onOverride}
                onRequestBusinessReview={onRequestBusinessReview}
                onCompleteBusinessReview={onCompleteBusinessReview}
            />
                )}
        </CollapsibleItem>
    );
};
