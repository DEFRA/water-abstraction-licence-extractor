import {ScrapeStatus} from "../api/generated/apiClient.ts";

interface NotScrapedTagProps {
    scrapeStatus?: ScrapeStatus;
    status?: string;
}

/// The list otherwise holds only live licences, so the status is shown where it is not Live.
export function NotScrapedTag({scrapeStatus, status}: NotScrapedTagProps) {
    if (scrapeStatus !== ScrapeStatus.NotScraped) {
        return null;
    }

    return (
        <div>
            <span title="Referenced by another licence, but its own document was not scraped in this run" style={{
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
