import {ScrapeStatus, type OutputListDataItem} from "../api/generated/apiClient.ts";

/// A skipped file has a matches result, recording why it was skipped, but nothing to report on.
export function hasReport(item: OutputListDataItem): boolean {
    return !!item.matchesResultId && item.scrapeStatus !== ScrapeStatus.NotScraped;
}
