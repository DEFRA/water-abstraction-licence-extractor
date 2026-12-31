import { useState } from 'react';
import PageControls from './PageControls';

type PagingProps = {
    pageNumber: number;
    totalPages: number;
    totalLicences: number;
    pageSize: number;
    searchTerm: string;
    setPageNumber: (pageNumber: number) => void;
    setPageSize: (pageSize: number) => void;
    onApply: (searchTerm: string) => void;
    onClear: () => void;
};

export default function Paging({
                                   pageNumber,
                                   totalPages,
                                   totalLicences,
                                   pageSize,
                                   searchTerm,
                                   setPageNumber,
                                   setPageSize,
                                   onApply,
                                   onClear
                               }: PagingProps) {
    const [searchText, setSearchText] = useState(searchTerm);

    const handleSearchChange = (e: React.ChangeEvent<HTMLInputElement>) => {
        setSearchText(e.target.value);
    };

    const handleSearchKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
        if (e.key === 'Enter') {
            applyAll();
        }
    };

    const searchTooShort = searchText.trim().length > 0 && searchText.trim().length <= 3;

    const applyAll = () => {
        if (!searchTooShort) {
            onApply(searchText.trim());
        }
    };

    const clearAll = () => {
        setSearchText('');
        onClear();
    };
    

    return (
        <div
            style={{
                clear: 'both',
                display: 'grid',
                gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
                columnGap: '16px',
                alignItems: 'baseline',
                /// Fills its parent without widening it, so the table alone sets the width.
                width: 0,
                minWidth: '100%',
                margin: '10px 0'
            }}
        >
            <div>
                <label>
                    Search:{' '}
                    <input
                        type="text"
                        value={searchText}
                        onChange={handleSearchChange}
                        onKeyDown={handleSearchKeyDown}
                        placeholder="Search..."
                        style={{ width: '180px' }}
                    />
                </label>
                <button
                    type="button"
                    onClick={applyAll}
                    disabled={searchTooShort}
                    style={{ marginLeft: '8px' }}
                >
                    Apply
                </button>
                <button
                    type="button"
                    onClick={clearAll}
                    style={{ marginLeft: '8px' }}
                >
                    Clear All
                </button>
                {searchTooShort && (
                    <span style={{ marginLeft: '8px' }}>
                        Enter more than 3 characters
                    </span>
                )}
            </div>

            <div style={{ textAlign: 'center' }}>
                {totalLicences} licence(s) found
            </div>

            <PageControls
                pageNumber={pageNumber}
                totalPages={totalPages}
                pageSize={pageSize}
                setPageNumber={setPageNumber}
                setPageSize={setPageSize}
            />
        </div>
    );
}