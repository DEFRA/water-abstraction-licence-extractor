import React from "react";
import {
    DefinitionOfYear,
    ContainedInInformation,
    InformationSource,
    LicenceSectionVerification,
    NullableOfAbstractionPeriodType,
    OutputListDataItem,
    PartialDate
} from "../../../api/generated/apiClient.ts";
import {daysInMonth, formatPartialDate, isValidDayForMonth, MONTH_NAMES} from "../../../utils/partialDate.ts";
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
const rawTextStyle: React.CSSProperties = {fontSize: '0.75rem', color: '#888', marginTop: '4px'};

type DateField = 'start' | 'end';

interface DayMonthSelectProps {
    label: string;
    date?: PartialDate;
    rawText?: string;
    error?: string;
    onChange: (date: PartialDate) => void;
}

const DayMonthSelect = ({label, date, rawText, error, onChange}: DayMonthSelectProps) => {
    const month = date?.month != null && date.month >= 1 && date.month <= 12 ? date.month : undefined;
    const dayCount = daysInMonth(month);
    const day = date?.day != null && date.day >= 1 && date.day <= dayCount ? date.day : undefined;
    const borderColor = error ? '#ff4d4f' : '#d9d9d9';

    const change = (nextDay?: number, nextMonth?: number) => {
        const maxDay = daysInMonth(nextMonth);
        onChange(new PartialDate({day: nextDay != null && nextDay <= maxDay ? nextDay : undefined, month: nextMonth}));
    };

    return (
        <div>
            <label style={labelStyle}>{label}:</label>
            <div style={{display: 'flex', gap: '6px'}}>
                <select value={day ?? ''} aria-label={`${label} day`}
                        onChange={(e) => change(e.target.value === '' ? undefined : Number(e.target.value), month)}
                        style={{...inputStyle, width: '70px', borderColor}}>
                    <option value="">Day</option>
                    {Array.from({length: dayCount}, (_, i) => i + 1).map(d => <option key={d} value={d}>{d}</option>)}
                </select>
                <select value={month ?? ''} aria-label={`${label} month`}
                        onChange={(e) => change(day, e.target.value === '' ? undefined : Number(e.target.value))}
                        style={{...inputStyle, borderColor}}>
                    <option value="">Month</option>
                    {MONTH_NAMES.map((name, i) => <option key={name} value={i + 1}>{name}</option>)}
                </select>
            </div>
            {rawText && <div style={rawTextStyle}>Licence text: '{rawText}'</div>}
            <ValidationError message={error}/>
        </div>
    );
};

const describeDate = (date?: PartialDate, rawText?: string): string => {
    const formatted = formatPartialDate(date);
    if (!formatted) return rawText || 'N/A';
    return rawText && rawText.trim().toLowerCase() !== formatted.toLowerCase() ? `${formatted} ('${rawText}')` : formatted;
};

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

    const handleDateChange = (field: DateField, date: PartialDate) => handleChange(field, date);

    const asDayAndMonth = (date?: PartialDate) =>
        date ? new PartialDate({day: date.day, month: date.month}) : undefined;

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
            const start = definitionOfYear.start;
            const end = definitionOfYear.end;
            if (!isValidDayForMonth(start?.day, start?.month)) newErrors.start = 'Start Date needs a day and month';
            if (!isValidDayForMonth(end?.day, end?.month)) newErrors.end = 'End Date needs a day and month';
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

        update({start: asDayAndMonth(definitionOfYear.start), end: asDayAndMonth(definitionOfYear.end)});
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
                        <DayMonthSelect label="Start Date" date={definitionOfYear.start}
                                        rawText={definitionOfYear.startDate} error={errors.start}
                                        onChange={(date) => handleDateChange('start', date)}/>
                        <DayMonthSelect label="End Date" date={definitionOfYear.end}
                                        rawText={definitionOfYear.endDate} error={errors.end}
                                        onChange={(date) => handleDateChange('end', date)}/>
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

    const startText = describeDate(definitionOfYear.start, definitionOfYear.startDate);
    const endText = describeDate(definitionOfYear.end, definitionOfYear.endDate);
    const isDateFlagged = definitionOfYear.isStartDateFlagged || definitionOfYear.isEndDateFlagged;

    // The verification flag already carries the date reason once the item has been verified
    const showDateFlag = isDateFlagged && !flaggedItem?.flagReason?.includes(definitionOfYear.dateFlagReason ?? '');

    const summary = (
        <div style={{fontSize: '0.9rem'}}>
            <strong>{startText} to {endText}</strong>
            {flaggedItem && ' 🚩'}
            {flaggedItem?.flagReason && <span> {flaggedItem.flagReason}</span>}
            {showDateFlag && <span> 🚩 {definitionOfYear.dateFlagReason}</span>}
        </div>
    );

    return (
        <CollapsibleItem summary={summary} defaultOpen={true}>
            <div style={{marginBottom: '8px', fontSize: '0.9rem'}}>
                <p style={{margin: '0 0 8px 0'}}><strong>Period Type:</strong> {definitionOfYear.periodType || 'N/A'}</p>
                <p style={{margin: '0 0 8px 0'}}>
                    <strong>Period:</strong> {startText} to {endText}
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
