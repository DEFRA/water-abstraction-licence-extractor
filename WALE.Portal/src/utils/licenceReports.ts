import {ScrapeStatus, type OutputListDataItem} from "../api/generated/apiClient.ts";

/// Nothing was read from a document, so the row only holds what is known from NALD and DMS.
export function wasNotRead(item: OutputListDataItem): boolean {
    return item.scrapeStatus === ScrapeStatus.NotScraped || item.scrapeStatus === ScrapeStatus.NotFound;
}

/// A skipped file has a matches result, recording why it was skipped, but nothing to report on.
export function hasReport(item: OutputListDataItem): boolean {
    return !!item.matchesResultId && !wasNotRead(item);
}
