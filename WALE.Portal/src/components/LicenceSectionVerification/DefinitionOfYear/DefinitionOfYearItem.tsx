import React from "react";
import {
    DefinitionOfYear,
    ContainedInInformation,
    InformationSource,
    LicenceSectionVerification,
    NullableOfAbstractionPeriodType,
    OutputListDataItem
} from "../../../api/generated/apiClient.ts";
import {ValidationError} from "../ValidationError.tsx";
import {ContainedInList} from "../ContainedInList.tsx";
import {ContainedInEdit} from "../ContainedInEdit.tsx";
import {VerificationActions} from "../VerificationActions.tsx";
import {CollapsibleItem} from "../CollapsibleItem.tsx";
import {getFlaggedItem} from "../../../utils/verificationUtils.ts";

export const DEFINITION_OF_YEAR_SECTION_NAME = 'Definition of Year';

// A licence has at most one Definition of Year, so every verification of it shares this item id
export const DEFINITION_OF_YEAR_ITEM_ID = 'Definition of Year';

interface DefinitionOfYearItemProps {
    definitionOfYear?: DefinitionOfYear;
    isEditing?: boolean;
    onUpdate?: (updated: DefinitionOfYear) => void;
    onDiscard?: () => void;
    onJumpToPage?: (pageNumber: number) => void;
    onVerify?: () => void;
    onReject?: () => void;
    onOverride?: () => void;
    onRequestBusinessReview?: () => void;
    onCompleteBusinessReview?: () => void;
    outputListDataItem?: OutputListDataItem;
    scrapedView?: boolean;
    history?: LicenceSectionVerification[];
}

const labelStyle: React.CSSProperties = {display: 'block', fontSize: '0.75rem', marginBottom: '4px', fontWeight: 600};
const inputStyle: React.CSSProperties = {width: '100%', height: '30px', padding: '4px 8px', border: '1px solid #d9d9d9', borderRadius: '4px', boxSizing: 'border-box'};
const rowStyle: React.CSSProperties = {display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(180px, 1fr))', gap: '12px', alignItems: 'end'};
const cardStyle: React.CSSProperties = {marginBottom: '10px', padding: '10px', border: '1px solid #eee', borderRadius: '4px', backgroundColor: 'white'};
const addButtonStyle: React.CSSProperties = {padding: '4px 12px', fontSize: '0.8rem', backgroundColor: '#52c41a', color: 'white', border: 'none', borderRadius: '4px', cursor: 'pointer'};

export const DefinitionOfYearItem = ({
                                         definitionOfYear,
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
                                         history
                                     }: DefinitionOfYearItemProps) => {
    const [errors, setErrors] = React.useState<Record<string, string>>({});

    React.useEffect(() => {
        if (isEditing) {
            setErrors({});
        }
    }, [isEditing]);

    if (!definitionOfYear) {
        return null;
    }

    const containedIn = (definitionOfYear.containedIn ?? []) as ContainedInInformation[];
    const isSetPeriod = definitionOfYear.periodType === NullableOfAbstractionPeriodType.SetPeriod;

    const update = (changes: Partial<DefinitionOfYear>) =>
        onUpdate?.(new DefinitionOfYear({...definitionOfYear, ...changes}));

    const handleChange = <K extends keyof DefinitionOfYear>(field: K, value: DefinitionOfYear[K]) =>
        update({[field]: value} as Partial<DefinitionOfYear>);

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
    const handleContainedInChange = (index: number, field: keyof ContainedInInformation, value: unknown) => {
        const next = [...containedIn];
        next[index] = new ContainedInInformation({...next[index], [field]: value});
        update({containedIn: next});
    };
    const handleRemoveContainedIn = (index: number) =>
        update({containedIn: containedIn.filter((_, i) => i !== index)});

    const handleSave = () => {
        const newErrors: Record<string, string> = {};

        if (!definitionOfYear.periodType) {
            newErrors.periodType = 'Period Type is required';
        }
        if (isSetPeriod) {
            if (!definitionOfYear.startDate?.trim()) newErrors.startDate = 'Start Date is required';
            if (!definitionOfYear.endDate?.trim()) newErrors.endDate = 'End Date is required';
        }
        containedIn.forEach((section, idx) => {
            if (!section.sectionName || !section.sectionName.trim()) {
                newErrors[`containedIn_${idx}_sectionName`] = 'Section Name is required';
            }
        });

        setErrors(newErrors);
        if (Object.keys(newErrors).length > 0) {
            return;
        }

        onOverride?.();
    };

    const handleDiscardClick = (e: React.MouseEvent) => {
        e.preventDefault();
        setErrors({});
        onDiscard?.();
    };

    if (isEditing) {
        return (
            <div style={{padding: '16px', border: '1px solid #d9d9d9', borderRadius: '4px', marginBottom: '16px', backgroundColor: '#fafafa'}}>
                <div style={cardStyle}>
                    <div style={rowStyle}>
                        <div>
                            <label style={labelStyle}>Period Type:</label>
                            <select value={definitionOfYear.periodType ?? ''}
                                    onChange={(e) => handleChange('periodType', e.target.value === '' ? undefined : e.target.value as NullableOfAbstractionPeriodType)}
                                    style={{...inputStyle, borderColor: errors.periodType ? '#ff4d4f' : '#d9d9d9'}}>
                                <option value="">-- Select --</option>
                                {Object.values(NullableOfAbstractionPeriodType).map(v => <option key={v} value={v}>{v}</option>)}
                            </select>
                            <ValidationError message={errors.periodType}/>
                        </div>
                        <div>
                            <label style={labelStyle}>Start Date:</label>
                            <input type="text" value={definitionOfYear.startDate || ''}
                                   onChange={(e) => handleChange('startDate', e.target.value)}
                                   style={{...inputStyle, borderColor: errors.startDate ? '#ff4d4f' : '#d9d9d9'}}/>
                            <ValidationError message={errors.startDate}/>
                        </div>
                        <div>
                            <label style={labelStyle}>End Date:</label>
                            <input type="text" value={definitionOfYear.endDate || ''}
                                   onChange={(e) => handleChange('endDate', e.target.value)}
                                   style={{...inputStyle, borderColor: errors.endDate ? '#ff4d4f' : '#d9d9d9'}}/>
                            <ValidationError message={errors.endDate}/>
                        </div>
                        <div>
                            <label style={{fontSize: '0.75rem', height: '30px', display: 'flex', alignItems: 'center', cursor: 'pointer'}}>
                                <input type="checkbox" checked={!!definitionOfYear.inclusive}
                                       onChange={(e) => handleChange('inclusive', e.target.checked)}
                                       style={{marginRight: '6px'}}/>
                                Inclusive
                            </label>
                            <ValidationError message={undefined}/>
                        </div>
                    </div>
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
                        getFieldError={(idx, field) => field === 'sectionName' ? errors[`containedIn_${idx}_sectionName`] : undefined}
                    />
                </div>

                <div style={{display: 'flex', gap: '8px', marginTop: '24px', justifyContent: 'flex-end'}}>
                    <button
                        onClick={handleSave}
                        style={{padding: '6px 20px', backgroundColor: '#1890ff', color: 'white', border: 'none', borderRadius: '4px', cursor: 'pointer', fontWeight: '600'}}
                    >
                        Save
                    </button>
                    <button
                        onClick={handleDiscardClick}
                        style={{padding: '6px 20px', backgroundColor: '#f0f0f0', color: 'rgba(0, 0, 0, 0.85)', border: '1px solid #d9d9d9', borderRadius: '4px', cursor: 'pointer', fontWeight: '600'}}
                    >
                        Discard
                    </button>
                </div>
            </div>
        );
    }

    const flaggedItem = getFlaggedItem(outputListDataItem, DEFINITION_OF_YEAR_SECTION_NAME, DEFINITION_OF_YEAR_ITEM_ID);

    const summary = (
        <div style={{fontSize: '0.9rem'}}>
            <strong>{definitionOfYear.startDate || 'N/A'} to {definitionOfYear.endDate || 'N/A'}</strong>
            {flaggedItem && ' 🚩'}
            {flaggedItem?.flagReason && <span> {flaggedItem.flagReason}</span>}
        </div>
    );

    return (
        <CollapsibleItem summary={summary} defaultOpen={true}>
            <div style={{marginBottom: '8px', fontSize: '0.9rem'}}>
                <p style={{margin: '0 0 8px 0'}}><strong>Period Type:</strong> {definitionOfYear.periodType || 'N/A'}</p>
                <p style={{margin: '0 0 8px 0'}}>
                    <strong>Period:</strong> {definitionOfYear.startDate || 'N/A'} to {definitionOfYear.endDate || 'N/A'}
                    {definitionOfYear.inclusive ? ' (Inclusive)' : ' (Exclusive)'}
                </p>
            </div>
            <ContainedInList sections={containedIn} onJumpToPage={onJumpToPage}/>
            <VerificationActions
                scrapedView={scrapedView}
                history={history}
                licenceSectionName={DEFINITION_OF_YEAR_SECTION_NAME}
                itemId={DEFINITION_OF_YEAR_ITEM_ID}
                onVerify={onVerify}
                onReject={onReject}
                onOverride={onOverride}
                onRequestBusinessReview={onRequestBusinessReview}
                onCompleteBusinessReview={onCompleteBusinessReview}
            />
        </CollapsibleItem>
    );
};
