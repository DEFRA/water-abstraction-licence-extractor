import {ScrapeStatus} from "../api/generated/apiClient.ts";

interface NotScrapedTagProps {
    scrapeStatus?: ScrapeStatus;
    status?: string;
    filename?: string;
}

/// The list otherwise holds only live licences, so the status is shown where it is not Live.
export function NotScrapedTag({scrapeStatus, status, filename}: NotScrapedTagProps) {
    if (scrapeStatus !== ScrapeStatus.NotScraped) {
        return null;
    }

    // Only a file this run tried to read has a filename here
    const reason = filename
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
                Not scraped{status && status !== "Live" ? ` \u00B7 ${status}` : ""}
            </span>
        </div>
    );
}

export default NotScrapedTag;
