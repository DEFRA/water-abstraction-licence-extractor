import {useEffect, useState} from 'react';
import type {ProcessRunQuery} from "../class/ProcessRunQuery.tsx";

export interface PendingQuery {
    pendingQuery: ProcessRunQuery;
    setPendingQuery: React.Dispatch<React.SetStateAction<ProcessRunQuery>>;
    applyQuery: (queryToApply: ProcessRunQuery) => void;
    applyAll: (searchTerm: string) => void;
    clearAll: () => void;
}

/// Filters chosen but not yet applied, held by the page so that the buttons beside the search box
/// can apply and clear them along with the search.
export function usePendingQuery(
    query: ProcessRunQuery,
    setQuery: React.Dispatch<React.SetStateAction<ProcessRunQuery>>,
    setPageNumber: (pageNumber: number) => void
): PendingQuery {
    const [pendingQuery, setPendingQuery] = useState<ProcessRunQuery>(query);

    useEffect(() => {
        setPendingQuery(query);
    }, [query]);

    const applyQuery = (queryToApply: ProcessRunQuery) => {
        setPendingQuery(queryToApply);
        setPageNumber(1);
        setQuery(prev => ({
            ...prev,
            ...queryToApply,
            skip: 0
        }));
    };

    const applyAll = (searchTerm: string) => applyQuery({...pendingQuery, searchTerm});

    const clearAll = () => applyQuery({
        ...pendingQuery,
        searchTerm: '',
        purposesEmpty: undefined,
        pointsEmpty: undefined,
        limitsEmpty: undefined,
        aggregatesFilter: undefined,
        aggregatePrimaryTypeFilter: undefined,
        ocrScan: undefined,
        issueYear: undefined,
        issuer: undefined,
        regionId: undefined,
        meansFound: undefined,
        isLicenceNumberFlagged: undefined,
        isIssueDateFlagged: undefined,
        linkedLicencesType: undefined,
        ShortLicenceSetId: undefined,
        verificationType: undefined,
        verificationSections: undefined,
        scrapeStatus: undefined
    });

    return {pendingQuery, setPendingQuery, applyQuery, applyAll, clearAll};
}
