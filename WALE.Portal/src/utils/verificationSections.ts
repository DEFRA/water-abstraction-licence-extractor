import {compareAlphanumeric} from "./formatting.ts";
import type {OutputListDataItem} from "../api/generated/apiClient.ts";

export const VERIFICATION_SECTIONS: readonly string[] = ['Linked Licences', 'Aggregates', 'Definition of Year'];

export const SINGLE_ITEM_SECTIONS: readonly string[] = ['Definition of Year'];

export const isSingleItemSection = (sectionName: string | undefined): boolean =>
    !!sectionName && SINGLE_ITEM_SECTIONS.includes(sectionName);

export const isVerificationSectionEmpty = (item: OutputListDataItem, sectionName: string): boolean =>
    !(item.licenceSectionVerifications ?? [])
        .some(section => section.licenceSectionName === sectionName && (section.licenceSectionItems?.length ?? 0) > 0);

export const isVerificationSectionSelected = (
    sectionName: string | undefined,
    selectedSections?: string[]
): boolean => {
    if (!selectedSections || selectedSections.length === 0) {
        return true;
    }

    return !!sectionName && selectedSections.includes(sectionName);
};

export const getVerificationSectionsToDisplay = (
    presentSectionNames: (string | undefined)[],
    selectedSections?: string[]
): string[] => {
    const sections = selectedSections && selectedSections.length > 0
        ? selectedSections
        : [...VERIFICATION_SECTIONS, ...presentSectionNames.filter((name): name is string => !!name)];

    return [...new Set(sections)].sort(compareAlphanumeric);
};
