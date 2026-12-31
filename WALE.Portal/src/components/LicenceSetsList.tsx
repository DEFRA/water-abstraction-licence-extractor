import type {OutputListDataItem} from "../api/generated/apiClient.ts";
import LicenceSetsListItem from "./LicenceSetsListItem";
import {getLicenceSetTypeClass} from "../utils/licenceSetTypeUtils.ts";
import {hasReport} from "../utils/licenceReports.ts";

interface LicenceSetsListProps {
    item: OutputListDataItem;
    onOpenLicenceSetReport: (fileId: string, licenceId: number, matchesResultId: number, licenceSetId: string) => void;
    showSingles: boolean;
}

export function LicenceSetsList({item, onOpenLicenceSetReport, showSingles}: LicenceSetsListProps) {
    if (!item.licenceSets?.length) {
        return '--';
    }

    showSingles = true;
    let hasOnlySingles = item.licenceSets.every(ls => getLicenceSetTypeClass(ls.licenceSetType) == 'singleLicenceOnly');
    
    if (!showSingles && hasOnlySingles)
    {
        return '--';
    }
    
    return (<ul>
        {item.licenceSets.map((ls, index) => (
            <LicenceSetsListItem 
                key={index} 
                licenceSet={ls}
                fileId={item.fileId}
                licenceId={item.licenceId}
                matchesResultId={hasReport(item) ? item.matchesResultId : undefined}
                onOpenLicenceSetReport={onOpenLicenceSetReport}
            />
        ))}
    </ul>);
}

export default LicenceSetsList;