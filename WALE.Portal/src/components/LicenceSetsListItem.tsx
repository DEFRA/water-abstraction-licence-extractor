import type {OutputListDataItemLicenceSet} from "../api/generated/apiClient.ts";
import {getLicenceSetTypeClass} from "../utils/licenceSetTypeUtils.ts";

interface LicenceSetsListItemProps {
    fileId: string | undefined;
    licenceId: number | undefined;
    matchesResultId: number | undefined;
    licenceSet: OutputListDataItemLicenceSet;
    onOpenLicenceSetReport: (fileId: string, licenceId: number, matchesResultId: number, licenceSetId: string) => void;
}

export function LicenceSetsListItem({fileId, licenceId, matchesResultId, licenceSet, onOpenLicenceSetReport}: LicenceSetsListItemProps) {
    let licenceSetId = licenceSet.licenceSetId;
    let shortLicenceSetId = licenceSet.shortLicenceSetId;

    const licenceSetType = getLicenceSetTypeClass(licenceSet.licenceSetType);

    let groupedByAbstractionLimits = licenceSetType === "licencesGroupedByAbstractionLimits";
    let singleLicenceOnly = licenceSetType === "singleLicenceOnly";
    let others = licenceSetType === "licencesGroupedByOtherThenLimitsAndLineage";
    let lineage = licenceSetType === "licencesGroupedByLineage";

    let color = groupedByAbstractionLimits ? "var(--wale-set-limits)" : "var(--wale-set-unknown)";

    if (singleLicenceOnly) {
        color = "var(--wale-set-single)";
    }

    if (others) {
        color = "var(--wale-set-other)"
    }

    if (lineage) {
        color = "var(--wale-set-lineage)"
    }

    return (
        <li className={licenceSetType}>
            <span className='lsId' title={licenceSetId + " " + licenceSetType}>
                <a
                    style={{color}}
                    href="#"
                    onClick={(e) => {
                        e.preventDefault();
                        onOpenLicenceSetReport(fileId!, licenceId!, matchesResultId!, licenceSetId!);
                    }}>
                    {shortLicenceSetId}
                </a>
            </span>
        </li>);
}

export default LicenceSetsListItem;