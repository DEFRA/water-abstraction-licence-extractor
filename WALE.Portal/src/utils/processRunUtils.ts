import {ProcessRun} from '../api/generated/apiClient';

export const DOCUMENT_TYPES: { key: string; label: string }[] = [
    {key: 'AbstractionLicence', label: 'Abstraction Licence'},
    {key: 'WrInspectionReport', label: 'Inspection Report'},
];

export function processRunDocumentType(run: ProcessRun) {
    return run.documentType ?? DOCUMENT_TYPES[0].key;
}

// filesProcessed counts the files the run took a stub lock on, so this is the work list it never
// reached at all.
export function unaccountedFiles(run: ProcessRun) {
    return (run.numberOfFiles ?? 0) - (run.filesProcessed ?? 0);
}

export function processRunFigures(run: ProcessRun) {
    const count = (n?: number) => (n ?? 0).toLocaleString();
    const plural = (n: number | undefined, noun: string) => n === 1 ? noun : `${noun}s`;

    const parts: string[] = [];

    // An abstraction licence run's work list has one entry per licence
    const requested = processRunDocumentType(run) === 'AbstractionLicence' ? run.numberOfFiles ?? 0 : 0;

    if (requested > 0 || (run.licenceCount ?? 0) > 0) {
        // Linked licences were read by following a link rather than requested, but licenceCount includes them
        const linked = run.linkedLicenceCount ?? 0;
        const scraped = (run.licenceCount ?? 0) - linked;
        const licences = `Scraped ${count(scraped)}`
            + (requested > 0 ? ` of ${count(requested)} requested ${plural(requested, 'licence')}`
                : ` ${plural(scraped, 'licence')}`)
            + (linked > 0 ? ` (with an additional ${count(linked)} also scraped)` : '');

        parts.push(run.liveLicenceCount === run.licenceCount
            ? licences
            : `${licences}, ${count(run.liveLicenceCount)} live`);
    }

    const outcomes = [`${count(run.filesSkipped)} skipped`, `${count(run.filesErrored)} ${plural(run.filesErrored, 'error')}`];

    if ((run.filesTransientErrored ?? 0) > 0) {
        outcomes.push(`${count(run.filesTransientErrored)} transient`);
    }

    if ((run.filesUnfinished ?? 0) > 0) {
        outcomes.push(`${count(run.filesUnfinished)} unfinished`);
    }

    if (unaccountedFiles(run) > 0) {
        outcomes.push(`${count(unaccountedFiles(run))} unaccounted`);
    }

    parts.push(outcomes.join(', '));

    // A document shared by several licences is counted once
    parts.push(`${count(run.distinctFilesProcessed)} ${plural(run.distinctFilesProcessed, 'file')}`);

    if (run.status && run.status !== 'Completed') {
        parts.push(run.status);
    }

    return parts.join('. ');
}
