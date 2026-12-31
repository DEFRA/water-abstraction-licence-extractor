type PageControlsProps = {
    pageNumber: number;
    totalPages: number;
    pageSize: number;
    setPageNumber: (pageNumber: number) => void;
    setPageSize: (pageSize: number) => void;
    /// For the controls below the table, or the next page opens at its last row.
    scrollToTop?: boolean;
};

/// Shown beside the search box and again below the table.
export default function PageControls({
    pageNumber,
    totalPages,
    pageSize,
    setPageNumber,
    setPageSize,
    scrollToTop
}: PageControlsProps) {
    const pages = Array.from({ length: totalPages }, (_, index) => index + 1);

    const goToPage = (page: number) => {
        setPageNumber(page);

        if (scrollToTop) {
            window.scrollTo({top: 0});
        }
    };

    const handlePageSizeChange = (e: React.ChangeEvent<HTMLSelectElement>) => {
        const newPageSize = Number(e.target.value);

        setPageSize(newPageSize);
        goToPage(1);
    };

    if (totalPages <= 0) {
        return null;
    }

    return (
        <div
            style={{
                textAlign: 'right',
                /// Fills its parent without widening it, so the table alone sets the width.
                width: 0,
                minWidth: '100%'
            }}
        >
            Page {pageNumber} of {totalPages}&nbsp;&nbsp;&nbsp;

            <label>
                Page size:{' '}
                <select
                    value={pageSize}
                    onChange={handlePageSizeChange}
                    style={{ width: '60px' }}
                >
                    <option value={10}>10</option>
                    <option value={100}>100</option>
                    <option value={500}>500</option>
                    <option value={1000}>1000</option>
                </select>
            </label>

            &nbsp;&nbsp;&nbsp;

            {pageNumber > 1 && (
                <>
                    <a
                        href="#"
                        onClick={(e) => {
                            e.preventDefault();
                            goToPage(pageNumber - 1);
                        }}
                    >
                        Prev
                    </a>
                    {' | '}
                </>
            )}

            {pages.map((page) => (
                <span key={page}>
                    {page === pageNumber ? (
                        <strong>{page}</strong>
                    ) : (
                        <a
                            href="#"
                            onClick={(e) => {
                                e.preventDefault();
                                goToPage(page);
                            }}
                        >
                            {page}
                        </a>
                    )}
                    {' '}
                </span>
            ))}

            {totalPages > pageNumber && (
                <>
                    {' | '}
                    <a
                        href="#"
                        onClick={(e) => {
                            e.preventDefault();
                            goToPage(pageNumber + 1);
                        }}
                    >
                        Next
                    </a>
                </>
            )}
        </div>
    );
}
