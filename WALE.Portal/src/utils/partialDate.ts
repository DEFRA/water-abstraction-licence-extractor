import {PartialDate} from "../api/generated/apiClient.ts";

export const MONTH_NAMES = [
    'January', 'February', 'March', 'April', 'May', 'June',
    'July', 'August', 'September', 'October', 'November', 'December'
];

export const daysInMonth = (month?: number, year?: number): number => {
    if (!month || month < 1 || month > 12) return 31;
    return new Date(year ?? 2000, month, 0).getDate();
};

export const isValidDayForMonth = (day?: number, month?: number, year?: number): boolean =>
    day != null && month != null && month >= 1 && month <= 12 && day >= 1 && day <= daysInMonth(month, year);

export const formatPartialDate = (date?: PartialDate | null): string | undefined => {
    if (!date) return undefined;

    const parts = [
        date.day?.toString(),
        date.month != null ? (MONTH_NAMES[date.month - 1] ?? `month ${date.month}`) : undefined,
        date.year?.toString()
    ].filter(part => part != null);

    return parts.length > 0 ? parts.join(' ') : undefined;
};
