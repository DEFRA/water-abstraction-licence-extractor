import type {Totals} from '../utils/useTotals';
import { CumulativeFilterCounts } from '../api/generated/apiClient.ts'

interface LicencesTableFootersProps {
    totals: Totals;
    cumulativeTotals: CumulativeFilterCounts | undefined ;
}

export function LicencesTableFooters({ totals, cumulativeTotals }: LicencesTableFootersProps) {
    return (
        <>
            <tr style={{fontWeight: 'bold'}}>
                <td>Current Page Total</td>
                <td>{totals.licenceNumber}</td>
                <td className="default-hidden">{totals.licenceHolder}</td>
                <td>{totals.purposes}</td>
                <td>{totals.points}</td>
                <td>{totals.limitsCount}</td>
                <td>{totals.aggregatesCount}</td>
                <td>{totals.ocr}</td>
                <td>{totals.issueDate}</td>
                <td>{totals.issuer}</td>
                <td>{totals.regionName}</td>
                <td>{totals.meansFound}</td>
                <td>{totals.linkedLicences}</td>
                <td>{totals.licenceSets}</td>
                <td>{totals.licenceSectionVerifications}</td>
            </tr>
            <tr style={{fontWeight: 'bold'}}>
                <td>Total All</td>
                <td>{cumulativeTotals?.licenceNumbers}</td>
                <td className="default-hidden">{totals.licenceHolder}</td>
                <td>{cumulativeTotals?.purposes}</td>
                <td>{cumulativeTotals?.points}</td>
                <td>{cumulativeTotals?.absLimits}</td>
                <td>{cumulativeTotals?.aggregates}</td>
                <td>{cumulativeTotals?.ocr}</td>
                <td>{cumulativeTotals?.issueDates}</td>
                <td>{cumulativeTotals?.issuers}</td>
                <td>{cumulativeTotals?.regions}</td>
                <td>{cumulativeTotals?.meansOfAbs}</td>
                <td>{cumulativeTotals?.linkedLicences}</td>
                <td>{totals.licenceSets}</td>
                <td>{cumulativeTotals?.licenceSectionVerifications}</td>
            </tr>
            <tr>
                <td colSpan={16}></td>
                <td></td>
            </tr>
            <tr>
                <td colSpan={11}></td>
                <td style={{
                    fontWeight: 'normal', verticalAlign: 'top', fontSize: '10pt'
                }}>
                    <span style={{
                        color: 'var(--wale-link-in-limits)', fontWeight: 'bold'
                    }}>Blue</span> - Mentioned in limits<br/>
                    &nbsp;&nbsp;
                    <span style={{
                        color: 'var(--wale-link-in-limits)', fontWeight: 'bold', textDecoration: 'underline'
                    }}>+underlined</span> - File found<br/>
                    <span style={{
                        color: 'var(--wale-link-backlinked)', fontWeight: 'bold'
                    }}>Grey</span> - Back linked<br/>
                    &nbsp;&nbsp;
                    <span style={{
                        color: 'var(--wale-link-backlinked)', fontWeight: 'bold', textDecoration: 'underline'
                    }}>+underlined</span> - File found<br/>
                    <span style={{fontWeight: 'bold'}}>Black</span> - Mentioned<br/>
                    &nbsp;&nbsp;
                    <span style={{
                        fontWeight: 'bold', textDecoration: 'underline'
                    }}>+underlined</span> - File found
                </td>
                <td style={{fontWeight: 'normal', verticalAlign: 'top', fontSize: '10pt'}}>
                    <span style={{
                        fontWeight: 'bold',
                        textDecoration: 'underline',
                        color: 'var(--wale-set-limits)'
                    }}>Pink</span> - Grouped by abstraction limits<br/>
                    <span style={{
                        fontWeight: 'bold',
                        textDecoration: 'underline',
                        color: 'var(--wale-set-lineage)'
                    }}>Orange</span> - Grouped by Lineage<br/>
                    <span
                        style={{
                            fontWeight: 'bold',
                            textDecoration: 'underline',
                            color: 'var(--wale-set-single)'
                        }}>Green</span> - Single licence only<br/>
                    <span style={{fontWeight: 'bold', textDecoration: 'underline'}}>Black</span> - Other than limit or lineage<br/>
                    <span style={{
                        fontWeight: 'bold',
                        textDecoration: 'underline',
                        color: 'red'
                    }}>Red</span> - Unknown grouping
                </td>
                <td></td>
            </tr>
        </>
    );
}

export default LicencesTableFooters;