import {ScrapeStatus} from "../api/generated/apiClient.ts";

interface NotScrapedTagProps {
    scrapeStatus?: ScrapeStatus;
    status?: string;
    filename?: string;
}

/// The list otherwise holds only live licences, so the status is shown where it is not Live.
export function NotScrapedTag({scrapeStatus, status, filename}: NotScrapedTagProps) {
    const notFound = scrapeStatus === ScrapeStatus.NotFound;

    if (scrapeStatus !== ScrapeStatus.NotScraped && !notFound) {
        return null;
    }

    // Only a file this run tried to read has a filename here
    const reason = notFound
        ? "Referenced by another licence, but no document was found for it"
        : filename
        ? "Its document was skipped because it has too many pages or images"
        : "Referenced by another licence, but its own document was not scraped in this run";

    return (
        <div>
            <span title={reason} style={{
                backgroundColor: "dimgray",
                color: "white",
                fontSize: "0.7em",
                padding: "2px 5px",
                borderRadius: "3px",
                verticalAlign: "middle",
                fontWeight: "bold",
                fontFamily: "sans-serif",
                whiteSpace: "nowrap"
            }}>
                {notFound ? "Not found" : "Not scraped"}{status && status !== "Live" && !(notFound && status === "Not Found") ? ` \u00B7 ${status}` : ""}
            </span>
        </div>
    );
}

export default NotScrapedTag;
