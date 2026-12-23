import {type ReactNode, useState } from 'react';
import { LicenceSectionVerification } from "../../api/generated/apiClient.ts";
import { getVerificationTypeColor } from "../../utils/verificationUtils.ts";
import { isSingleItemSection } from "../../utils/verificationSections.ts";
import { CollapsibleItem } from './CollapsibleItem';
import { waleApiClient } from "../../api/apiClient.ts";
import { DeleteConfirmModal } from './DeleteConfirmModal';

interface LicenceSectionVerificationHistoryProps {
    verification: LicenceSectionVerification;
    children: ReactNode;
    initialOpen?: boolean;
    canDelete?: boolean;
    onRefresh?: () => void;
    onDeleted?: () => void;
}

export function LicenceSectionVerificationHistory({ verification, children, initialOpen = false, canDelete = false, onRefresh, onDeleted }: LicenceSectionVerificationHistoryProps) {
    const [showDeleteConfirm, setShowDeleteConfirm] = useState(false);
    const [isDeleting, setIsDeleting] = useState(false);

    const verificationType = verification.verificationType || 'N/A';
    const notes = verification.notes;
    const date = verification.createdDateTimeUtc ? new Date(verification.createdDateTimeUtc).toLocaleDateString() : 'N/A';
    const dateTime = verification.createdDateTimeUtc ? new Date(verification.createdDateTimeUtc).toLocaleString() : 'N/A';
    const itemId = isSingleItemSection(verification.licenceSectionName) ? undefined : verification.licenceSectionItemId;

    const isDeleted = !!verification.deletedDateTimeUtc;
    const deletedLabel = isDeleted ? `Deleted ${new Date(verification.deletedDateTimeUtc!).toLocaleString()}` : null;

    const isImported = !!verification.importedDateTimeUtc;
    const importedDateTime = isImported ? new Date(verification.importedDateTimeUtc!).toLocaleString() : null;
    const verifiedAgainstProcessRunId = isImported
        ? verification.importedFromProcessRunId ?? verification.processRunId
        : verification.processRunId;

    const handleDelete = async () => {
        setIsDeleting(true);
        try {
            await waleApiClient.deleteLicenceSectionVerification(verification);
            setShowDeleteConfirm(false);
            onDeleted?.();
            onRefresh?.();
        } catch (error) {
            console.error('Error deleting verification:', error);
        } finally {
            setIsDeleting(false);
        }
    };

    return (
        <>
            <CollapsibleItem
                variant="item"
                defaultOpen={initialOpen}
                summary={
                    <h3 style={{ margin: 0, fontSize: '1.1rem' }}>
                        <span style={isDeleted ? { textDecoration: 'line-through' } : undefined}>
                            <span style={{ color: getVerificationTypeColor(verificationType) }}>{verificationType}</span>{verification.processRunId && (<> - PR {verification.processRunId}</>)}{itemId && (<> -  {itemId}</>)} - {date}
                        </span>
                        {isImported && (
                            <span style={{ marginLeft: '8px', color: '#666', fontStyle: 'italic' }}> Imported</span>
                        )}
                        {isDeleted && (
                            <span style={{ marginLeft: '8px', color: '#666', fontStyle: 'italic' }}> {deletedLabel}</span>
                        )}
                    </h3>
                }
                bodyOverlay={isDeleted ? (
                    <div style={{ position: 'absolute', inset: 0, backgroundColor: 'rgba(128,128,128,0.6)', pointerEvents: 'none' }} />
                ) : undefined}
            >
                {children}
                {verification.processRunId && (
                    <div
                        className="licence-section-footer"
                        style={{
                            marginTop: '10px',
                            paddingTop: '5px',
                            borderTop: '1px dashed #eee',
                            fontSize: '0.8rem',
                            color: '#666',
                            textAlign: 'right',
                            overflowWrap: 'anywhere'
                        }}
                    >
                        {notes && (<span>Notes: {notes}<br/></span>)}
                        Verified at: {dateTime}<br/>
                        Verified against process run: {verifiedAgainstProcessRunId}<br/>
                        {isImported && (
                            <>
                                Imported at: {importedDateTime}<br/>
                                Imported into process run: {verification.processRunId}<br/>
                                {verification.importNotes && (<>Import notes: {verification.importNotes}<br/></>)}
                            </>
                        )}
                    </div>
                )}
                {canDelete && !isDeleted && (
                    <div style={{ marginTop: '10px', textAlign: 'right' }}>
                        <button
                            onClick={() => setShowDeleteConfirm(true)}
                            style={{ padding: '4px 12px', backgroundColor: 'red', color: 'white', border: 'none', borderRadius: '4px', cursor: 'pointer', fontSize: '0.85rem' }}
                        >
                            Delete
                        </button>
                    </div>
                )}
            </CollapsibleItem>
            {showDeleteConfirm && (
                <DeleteConfirmModal
                    title="Delete Verification"
                    isDeleting={isDeleting}
                    onConfirm={handleDelete}
                    onCancel={() => setShowDeleteConfirm(false)}
                >
                    <p>Are you sure you want to delete this verification?</p>
                </DeleteConfirmModal>
            )}
        </>
    );
}
