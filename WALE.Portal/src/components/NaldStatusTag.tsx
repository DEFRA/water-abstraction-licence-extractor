import type React from "react";
import {NaldLicenceStatus} from "../api/generated/apiClient.ts";

interface NaldStatusTagProps {
    status?: NaldLicenceStatus;
    style?: React.CSSProperties;
}

export function NaldStatusTag({status, style}: NaldStatusTagProps) {
    const naldStatus = status ?? NaldLicenceStatus.Unknown;
    
    let backgroundColor = "red";
    if (naldStatus === NaldLicenceStatus.Live) {
        backgroundColor = "green";
    } else if (naldStatus === NaldLicenceStatus.Unknown) {
        backgroundColor = "darkorange";
    }

    return (
        <span style={{
            backgroundColor,
            color: "white",
            fontSize: "0.7em",
            padding: "2px 5px",
            borderRadius: "3px",
            marginLeft: "5px",
            verticalAlign: "middle",
            fontWeight: "bold",
            fontFamily: "sans-serif",
            ...style
        }}>
            {naldStatus}
        </span>
    );
}

export default NaldStatusTag;
