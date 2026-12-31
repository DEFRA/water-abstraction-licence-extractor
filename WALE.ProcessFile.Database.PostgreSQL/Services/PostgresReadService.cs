using System.Text.Json;
using System.Text.Json.Serialization;
using Dapper;
using Npgsql;
using WALE.ProcessFile.Core.Constants;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;

namespace WALE.ProcessFile.Database.PostgreSQL.Services;

public class PostgresReadService(INpgsqlDataSourceProvider dataSourceProvider)
    : IDatabaseReadService
{
    public async Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync()
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               file_id,
                               dms_file_path,
                               process_run_id,
                               status,
                               status_date_utc
                           FROM sharepoint_fileid
                           """;

        var results = await QueryAsync<DmsFileIdInformation>(
            connection,
            sql,
            0,
            new { });

        return results.ToList();
    }

    public async Task<string?> GetNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT response 
                           FROM no_ocr_pages_metadata_cache 
                           WHERE file_id = @FileId
                             AND no_ocr_service_name = @NoOcrServiceName
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName
            });
    }

    public async Task<byte[]?> GetPageScreenshotThumbnailAsync(int pageNumber, Guid fileId, string noOcrServiceName)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data
                           FROM page_screenshot_thumbnail
                           WHERE file_id = @FileId
                               AND no_ocr_service_name = @NoOcrServiceName
                               AND page_number = @PageNumber
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<byte[]>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                NoOcrServiceName = noOcrServiceName,
                PageNumber = pageNumber
            });
    }
    
    public async Task<List<string>> GetDistinctIssuersAsync(int processRunId)
    {
        await using var connection = GetPostgresConnection();

        const string sql =
            """
            SELECT DISTINCT
                   data::jsonb -> 'licenceVersion' ->> 'issuer' AS issuer
            FROM licence
            WHERE process_run_id = @ProcessRunId
              AND status = 'Ok'
              AND NULLIF(
                    trim(data::jsonb -> 'licenceVersion' ->> 'issuer'),
                    ''
                  ) IS NOT NULL
            ORDER BY issuer;
            """;

        var issuers = await QueryAsync<string>(
            connection,
            sql,
            0,
            new
            {
                ProcessRunId = processRunId
            });

        return issuers.ToList();
    }

    public async Task<DmsFileData?> GetDmsFileDataAsync(string? licenceNumber)
    {
        await using var connection = GetPostgresConnection();
        
        var sql = """
                   SELECT
                       lfr.permit_number,
                       de.file_url as dmsPath,
                       concat(lower(lfr.permit_number), '__', lower(lfr.file_id), '.pdf') as destinationFileName,
                       uuid(de.file_id) as file_id
                   FROM public.licence_finder_result lfr
                   JOIN public.dms_extract de
                       ON lower(lfr.permit_number) like CONCAT(lower(de.permit_number), '%') -- TODO change this in future for performance (we shouldnt have to lower or use a partial match)
                       AND de.file_id = lfr.file_id
                       AND de.extract_type = @ExtractType
                   WHERE
                       lfr.license_number = @LicenceNumber
                   LIMIT 1;
               """;
        
        return await QueryFirstOrDefaultAsync<DmsFileData>(
            connection,
            sql,
            0,
            new { LicenceNumber = licenceNumber, ExtractType = DocumentTypes.AbstractionLicence });
    }
    
    public async Task<Dictionary<string, DmsFileData>> GetAllDmsFileDataAsync()
    {
        await using var connection = GetPostgresConnection();

        // Has to match on the same terms as GetDmsFileDataAsync
        const string sql = """
                           SELECT DISTINCT ON (lfr.license_number)
                               lfr.license_number,
                               lfr.permit_number,
                               de.file_url as dms_path,
                               concat(lower(lfr.permit_number), '__', lower(lfr.file_id), '.pdf') as destination_file_name,
                               uuid(de.file_id) as file_id
                           FROM public.licence_finder_result lfr
                           JOIN public.dms_extract de
                               ON lower(lfr.permit_number) like CONCAT(lower(de.permit_number), '%')
                               AND de.file_id = lfr.file_id
                               AND de.extract_type = @ExtractType
                           WHERE
                               lfr.license_number IS NOT NULL
                           ORDER BY
                               lfr.license_number;
                           """;

        var results = await QueryAsync<(
            string LicenceNumber,
            string PermitNumber,
            string DmsPath,
            string DestinationFileName,
            Guid FileId)>(
            connection,
            sql,
            0,
            new { ExtractType = DocumentTypes.AbstractionLicence });

        return results.ToDictionary(
            result => result.LicenceNumber,
            result => new DmsFileData
            {
                PermitNumber = result.PermitNumber,
                DmsPath = result.DmsPath,
                DestinationFileName = result.DestinationFileName,
                FileId = result.FileId
            });
    }

    public async Task<List<DmsFileIdInformation>> GetDmsFileIdInformationAsync(Guid fileId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               file_id,
                               dms_file_path,
                               process_run_id,
                               status,
                               status_date_utc
                           FROM sharepoint_fileid
                           WHERE file_id = @FileId
                           """;

        var results = await QueryAsync<DmsFileIdInformation>(
            connection,
            sql,
            0,
            new { FileId = fileId });

        return results.ToList();
    }
    
    public async Task<byte[]?> GetPageScreenshotAsync(int pageNumber, Guid fileId, string noOcrServiceName)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data
                           FROM page_screenshot
                           WHERE file_id = @FileId
                               AND no_ocr_service_name = @NoOcrServiceName
                               AND page_number = @PageNumber
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<byte[]>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                NoOcrServiceName = noOcrServiceName,
                PageNumber = pageNumber
            });
    }

    public async Task<Dictionary<int, string>?> GetNoOcrAllPagesTextLinesAsync(NoOcrServiceMetadataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();

        const string sql = """
                           SELECT
                                page_number
                                , data 
                           FROM no_ocr_page_text_cache
                           WHERE
                               file_id = @FileId
                               AND no_ocr_service_name = @NoOcrServiceName;
                           """;

        var results = await QueryAsync<(int, string)>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName
            });

        var resultList = results.ToList();
        if (resultList.Count == 0)
        {
            return null;
        }

        var returnDict = new Dictionary<int, string>();

        foreach (var (pageNumber, data) in resultList)
        {
            if (!returnDict.TryAdd(pageNumber, data))
            {
                // TODO some weird circumstance meant that certain (not all) pages were repeated
                // PROBABLY because of retry logic (might be limited to Ryan's machine)
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(PostgresReadService)} - Page number {pageNumber} is duplicated in {request.FileId}");
            }
        }

        return returnDict;
    }

    public async Task<string?> GetAllPagesTextAsync(Guid fileId, string noOcrServiceName)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM all_pages_text
                           WHERE file_id = @FileId
                             AND no_ocr_service_name = @NoOcrServiceName
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                NoOcrServiceName = noOcrServiceName
            });
    }

    /// Keeping only the longest image per page instead was tried and loses text where a page's
    /// images genuinely differ.
    public async Task<StoredDocumentText?> GetStoredDocumentTextAsync(Guid fileId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT source_service AS SourceService,
                                  format_version AS FormatVersion,
                                  text AS Text
                           FROM document_text
                           WHERE file_id = @FileId
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<StoredDocumentText>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId
            });
    }

    public async Task<List<OcrCachedPage>> GetOcrCachedPagesAsync(
        Guid fileId,
        string[] ocrServiceNamesByPreference)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           WITH chosen AS (
                               SELECT ocr_service_name
                               FROM ocr_image_text_cache
                               WHERE file_id = @FileId
                                 AND ocr_service_name = ANY(@Services)
                               GROUP BY ocr_service_name
                               ORDER BY array_position(@Services, ocr_service_name)
                               LIMIT 1
                           ),
                           deduplicated AS (
                               SELECT
                                   ocr_service_name AS OcrServiceName,
                                   page_number AS PageNumber,
                                   image_number AS ImageNumber,
                                   data AS Data,
                                   row_number() OVER (
                                       PARTITION BY page_number, md5(data)
                                       ORDER BY image_number) AS occurrence
                               FROM ocr_image_text_cache
                               WHERE file_id = @FileId
                                 AND ocr_service_name = (SELECT ocr_service_name FROM chosen)
                           )
                           SELECT OcrServiceName, PageNumber, ImageNumber, Data
                           FROM deduplicated
                           WHERE occurrence = 1
                           ORDER BY PageNumber, ImageNumber;
                           """;

        var rows = await QueryAsync<OcrCachedPage>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                Services = ocrServiceNamesByPreference
            });

        return rows.ToList();
    }

    public async Task<string?> GetNoOcrImagesMetadata(NoOcrServiceMetadataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT response 
                           FROM no_ocr_images_metadata_cache
                           WHERE file_id = @FileId 
                             AND no_ocr_service_name = @NoOcrServiceName
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName
            });
    }

    public async Task<Dictionary<string, string>> GetAllOcrTextAsync(OcrServiceAllTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();

        // DISTINCT ON matches GetOcrScreenshotTextAsync's newest-row-per-page ORDER BY.
        const string sql = """
                           SELECT 'i:' || page_number || ':' || image_number AS cache_key, data
                           FROM ocr_image_text_cache
                           WHERE file_id = @FileId
                             AND ocr_service_name = @OcrServiceName
                           UNION ALL
                           SELECT cache_key, data
                           FROM (
                               SELECT DISTINCT ON (page_number)
                                      's:' || page_number AS cache_key, data
                               FROM ocr_screenshot_text_cache
                               WHERE file_id = @FileId
                                 AND ocr_service_name = @OcrServiceName
                               ORDER BY page_number, date_time_utc DESC
                           ) newest_screenshot_per_page;
                           """;

        var rows = await QueryAsync<OcrTextCacheRow>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName
            });

        var allText = new Dictionary<string, string>();

        foreach (var row in rows)
        {
            if (row.CacheKey == null || row.Data == null)
            {
                continue;
            }

            allText[row.CacheKey] = row.Data;
        }

        return allText;
    }

    private sealed class OcrTextCacheRow
    {
        public string? CacheKey { get; set; }
        public string? Data { get; set; }
    }

    public async Task<string?> GetOcrImageTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM ocr_image_text_cache 
                           WHERE file_id = @FileId
                             AND ocr_service_name = @OcrServiceName
                             AND page_number = @PageNumber
                             AND image_number = @ImageNumber
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                request.PageNumber,
                request.ImageNumber
            });
    }

    public async Task<string?> GetOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM ocr_screenshot_text_cache 
                           WHERE file_id = @FileId
                             AND ocr_service_name = @OcrServiceName
                             AND page_number = @PageNumber
                           ORDER BY date_time_utc desc
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                request.PageNumber
            });
    }

    public async Task<string?> GetTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM ocr_temporary_image_text_cache 
                           WHERE file_id = @FileId
                             AND ocr_service_name = @OcrServiceName 
                             AND page_number = @PageNumber 
                             AND image_number = @ImageNumber
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                request.PageNumber,
                request.ImageNumber
            });
    }

    public async Task<string?> GetTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM ocr_temporary_screenshot_text_cache 
                           WHERE file_id = @FileId
                             AND ocr_service_name = @OcrServiceName
                             AND page_number = @PageNumber
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<string>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                request.PageNumber
            });
    }

    public async Task<byte[]?> GetImageBytesAsync(OcrServiceImageDataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT data 
                           FROM image_on_page 
                           WHERE file_id = @FileId
                             AND no_ocr_service_name = @NoOcrServiceName 
                             AND page_number = @PageNumber 
                             AND image_number = @ImageNumber 
                             AND extension = @Extension
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<byte[]>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName,
                request.PageNumber,
                request.ImageNumber,
                request.Extension
            });
    }

    public async Task<List<ImageDetails>>
        GetImagesAsync(OcrServiceImageDataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                                page_number
                                , image_number
                                , extension
                                , width
                                , height
                           FROM image_on_page 
                           WHERE
                               (file_id = @FileId or @FileId is null)
                                AND (page_number = @PageNumber or @PageNumber is null)
                           """;

        var results = await QueryAsync<ImageDetails>(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.PageNumber
            });

        return results.ToList();
    }

    public async Task<List<ProcessRun>> GetProcessRunsAsync()
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               process_run_id,
                               description,
                               name,
                               start_date_time_utc,
                               end_date_time_utc,
                               status,
                               document_type,
                               number_of_files,
                               success_count,
                               COALESCE(NULLIF(dispatched.dispatched, 0), files.distinct_documents)
                                   AS FilesProcessed,
                               COALESCE(NULLIF(dispatched.distinct_dispatched, 0), files.distinct_documents)
                                   AS DistinctFilesProcessed,
                               files.files_errored AS FilesErrored,
                               files.files_transient_errored AS FilesTransientErrored,
                               files.files_non_ok AS FilesNonOk,
                               files.files_skipped AS FilesSkipped,
                               files.files_unfinished AS FilesUnfinished,
                               licences.licence_count AS LicenceCount,
                               licences.live_licence_count AS LiveLicenceCount,
                               linked.linked_licence_count AS LinkedLicenceCount
                           FROM process_run
                           -- One scan per table rather than one per figure: a correlated subquery
                           -- per figure costs 3.5s over 85 runs, these two laterals 1.1s.
                           CROSS JOIN LATERAL (
                               SELECT
                                   -- Distinct, not COUNT(*): the duplicate-processing race puts
                                   -- two rows on one file.
                                   COUNT(DISTINCT file_id) AS distinct_documents,
                                   COUNT(*) FILTER (WHERE status = 'Error') AS files_errored,
                                   COUNT(*) FILTER (WHERE status = 'TransientError')
                                       AS files_transient_errored,
                                   -- Broader than Error and TransientError, because a file left
                                   -- InProgress is neither.
                                   COUNT(*) FILTER (WHERE status IS DISTINCT FROM 'Ok')
                                       AS files_non_ok,
                                   COUNT(*) FILTER (WHERE status = 'NotScraped')
                                       AS files_skipped,
                                   -- Counted rather than derived from files_non_ok, which would
                                   -- label a null status unfinished. Nulls occur.
                                   COUNT(*) FILTER (WHERE status = 'InProgress')
                                       AS files_unfinished
                               FROM matches_result
                               WHERE process_run_id = process_run.process_run_id
                           ) files
                           -- number_of_files counts work list entries, and a document shared by two
                           -- licence suffixes is two entries but one matches_result row, so
                           -- subtracting documents reports files that never went missing.
                           -- process_run_file holds a row per entry and is what
                           -- MarkProcessRunCompleteIfCompleteAsync compares against, so
                           -- number_of_files cannot change instead. The Cmd runner wrote none
                           -- before it recorded each file, so those runs count documents.
                           CROSS JOIN LATERAL (
                               SELECT
                                   COUNT(*) AS dispatched,
                                   COUNT(DISTINCT lower(left(right(file_name, 40), 36)))
                                       AS distinct_dispatched
                               FROM process_run_file
                               WHERE process_run_id = process_run.process_run_id
                           ) dispatched
                           CROSS JOIN LATERAL (
                               SELECT
                                   COUNT(*) AS licence_count,
                                   COUNT(*) FILTER (WHERE status = 'Live') AS live_licence_count
                               FROM licence_list_item
                               WHERE process_run_id = process_run.process_run_id
                                 AND scrape_status = 'Ok'
                           ) licences
                           -- Matched on the document id that ends each file name (id + ".pdf"), as a document
                           -- shared by two licence suffixes is only read under one of the names.
                           CROSS JOIN LATERAL (
                               SELECT COUNT(*) AS linked_licence_count
                               FROM licence_list_item item
                               LEFT JOIN (
                                   SELECT DISTINCT
                                       lower(left(right(file_name, 40), 36))
                                           AS file_id
                                   FROM process_run_file
                                   WHERE process_run_id = process_run.process_run_id
                               ) given ON given.file_id = item.file_id::text
                               WHERE item.process_run_id = process_run.process_run_id
                                 AND item.scrape_status = 'Ok'
                                 AND given.file_id IS NULL
                                 -- Without a file list there is nothing to tell them apart by
                                 AND dispatched.dispatched > 0
                           ) linked
                           WHERE end_date_time_utc IS NOT NULL;
                           """;

        return (await QueryAsync<ProcessRun>(
            connection,
            sql,
            0)).ToList();
    }

    public async Task<ProcessRun?> GetMostRecentProcessRunAsync(Guid fileId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT 
                               l.process_run_id, 
                               pr.description, 
                               pr.start_date_time_utc, 
                               pr.end_date_time_utc, 
                               pr.number_of_files 
                           FROM licence l
                           JOIN process_run pr
                               ON l.process_run_id = pr.process_run_id 
                           WHERE
                               file_id = @FileId 
                           ORDER BY
                               l.process_run_id DESC
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<ProcessRun>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId
            });
    }

    public async Task<ProcessRun?> GetMostRecentProcessRunAsync(int licenceId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT 
                               l.process_run_id, 
                               pr.description, 
                               pr.start_date_time_utc, 
                               pr.end_date_time_utc, 
                               pr.number_of_files 
                           FROM licence l
                           JOIN process_run pr
                               ON l.process_run_id = pr.process_run_id 
                           WHERE
                               licence_id = @LicenceId 
                           ORDER BY
                               l.process_run_id DESC
                           LIMIT 1;
                           """;

        return await QuerySingleOrDefaultAsync<ProcessRun>(
            connection,
            sql,
            0,
            new
            {
                LicenceId = licenceId
            });
    }

    public async Task<MatchesResult?> GetMatchesResult(int matchesResultId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               status,
                               data 
                           FROM matches_result 
                           WHERE
                               matches_result_id = @MatchesResultId
                           ORDER BY
                               process_run_id DESC
                           LIMIT 1;
                           """;

        var result = await QuerySingleOrDefaultAsync<(string? Status, string? Data)>(
            connection,
            sql,
            0,
            new
            {
                MatchesResultId = matchesResultId
            });

        var matchesResult = result.Data == null
            ? null
            : JsonSerializer.Deserialize<MatchesResult>(result.Data, GetSerializerOptions());

        if (matchesResult != null)
        {
            matchesResult.MatchesResultId = matchesResultId;
            matchesResult.Status = Enum.TryParse<ScrapeStatus>(result.Status, out var scrapeStatus)
                ? scrapeStatus
                : matchesResult.Status;
        }

        return matchesResult;
    }

    public async Task<MatchesResult?> GetMatchesResult(Guid fileId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT status, data
                           FROM matches_result
                           WHERE file_id = @FileId
                           ORDER BY process_run_id DESC
                           LIMIT 1;
                           """;

        var result = await QuerySingleOrDefaultAsync<(string? Status, string? Data)>(
            connection,
            sql,
            0,
            new { FileId = fileId });

        if (result.Data == null)
        {
            return null;
        }

        var matchesResult = JsonSerializer.Deserialize<MatchesResult>(result.Data, GetSerializerOptions());

        if (matchesResult != null)
        {
            matchesResult.Status = Enum.TryParse<ScrapeStatus>(result.Status, out var scrapeStatus)
                ? scrapeStatus
                : matchesResult.Status;
        }

        return matchesResult;
    }

    public async Task<MatchesResult?> GetMatchesResult(Guid fileId, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               matches_result_id,
                               status,
                               data 
                           FROM matches_result 
                           WHERE
                               file_id = @FileId
                                and process_run_id = @ProcessRunId
                           ORDER BY process_run_id DESC
                           LIMIT 1;
                           """;

        var result = await QuerySingleOrDefaultAsync<(int MatchesResultId, string? Status, string? Data)>(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                ProcessRunId = processRunId
            });

        var matchesResult = result.Data == null
            ? null
            : JsonSerializer.Deserialize<MatchesResult>(result.Data, GetSerializerOptions());

        if (matchesResult != null)
        {
            matchesResult.MatchesResultId = result.MatchesResultId;
            matchesResult.Status = Enum.TryParse<ScrapeStatus>(result.Status, out var scrapeStatus)
                ? scrapeStatus
                : matchesResult.Status;
        }

        return matchesResult;
    }
    
    public async Task<List<DmsExtract>> GetDmsExtractAsync(int skip, int take, string extractType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               site_collection,
                               library_name,
                               permit_number,
                               file_name,
                               file_size,
                               file_type,
                               customer_operator_name,
                               facility_name,
                               facility_address,
                               facility_address_postcode,
                               regime,
                               activity_class,
                               activity_sub_class,
                               type_of_permit,
                               catchment,
                               national_security,
                               disclosure_status,
                               document_date,
                               upload_date,
                               file_url,
                               other_reference,
                               modified_date,
                               file_id
                           FROM public.dms_extract
                           WHERE extract_type = @ExtractType
                           ORDER BY
                               site_collection,
                               library_name,
                               permit_number,
                               file_name
                           LIMIT @take
                           OFFSET @skip;
                           """;

        var results = await QueryAsync<DmsExtract>(
            connection,
            sql,
            0,
            new
            {
                Skip = skip,
                Take = take,
                ExtractType = extractType
            });

        return results.ToList();
    }

    public async Task<List<Override>> GetOverridesAsync()
    {
        await using var connection = GetPostgresConnection();

        // The NALD columns are aliased because the model drops the prefix. The licence finder
        // calls .Equals on these strings, so a null would throw a long way from its cause.
        const string sql = """
                           SELECT
                               COALESCE(permit_number, '') AS permit_number,
                               COALESCE(licence_reference, '') AS licence_reference,
                               COALESCE(file_url, '') AS file_url,
                               COALESCE(nald_issue_no, '') AS IssueNo,
                               NULLIF(nald_increment_no, '')::int AS IncrementNo,
                               COALESCE(override_type, '') AS override_type,
                               COALESCE(file_id, '') AS file_id
                           FROM public.override_master
                           ORDER BY permit_number
                           """;

        var results = await QueryAsync<Override>(
            connection,
            sql,
            0);

        return results.ToList();
    }

    public async Task<List<DmsFileReaderResult>> GetDmsFileReaderResultsAsync()
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               status,
                               error_message,
                               licence_number,
                               permit_number,
                               file_name,
                               original_file_name,
                               file_id,
                               date_of_issue,
                               number_of_pages,
                               primary_type,
                               secondary_type,
                               file_type,
                               confidence,
                               identified_by_rule,
                               matched_terms,
                               file_size
                           FROM public.dms_file_reader
                           """;

        var results = await QueryAsync<DmsFileReaderResult>(
            connection,
            sql,
            0);

        return results.ToList();
    }

    public async Task<string?> GetImportRunDateAsync(string dataSource)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           select date_time
                           from import_dates
                           where "data_source" = @DataSource
                           order by date_time desc
                           limit 1;
                           """;

        var result = await QuerySingleOrDefaultAsync<string?>(
            connection,
            sql,
            0,
            new
            {
                DataSource = dataSource
            });

        if (result == null)
        {
            return null;
        }

        return result;
    }
    
    public async Task<List<ProcessRun>> GetAllProcessRunsAsync()
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               process_run_id,
                               description,
                               name,
                               start_date_time_utc,
                               end_date_time_utc,
                               number_of_files,
                               status,
                               document_type
                           FROM process_run
                           """;

        return (await QueryAsync<ProcessRun>(
            connection,
            sql,
            0)).ToList();
    }
    
    public async Task<List<MatchResultSimple>> GetSimpleMatchResults(int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           select
                               file_id,
                               matches_result_id,
                               filename,
                               status
                           FROM public.matches_result
                           where
                               process_run_id = @ProcessRunId;
                           """;

        return (await QueryAsync<MatchResultSimple>(
            connection,
            sql,
            0,
            new
            {
                ProcessRunId = processRunId
            })).ToList();
    }

    // SaveErrorMatchesResultAsync writes the reason into data, never into the error column, which
    // is empty on all but 2 of 18,079 error rows.
    private const string FailureReason = """
                                         COALESCE(
                                             error,
                                             CASE
                                                 WHEN btrim(COALESCE(data, '')) LIKE '{%'
                                                 THEN data::json->>'error'
                                             END)
                                         """;

    // InProgress and null rows come back too: a file still holding a run lock is as absent from
    // the portal as a failed one, and the status is what tells them apart.
    private const string NonOkFilesWhere = $$"""
                                            WHERE
                                                process_run_id = @ProcessRunId
                                                AND status IS DISTINCT FROM 'Ok'
                                                AND (@Status::text IS NULL OR status = @Status::text)
                                                AND (@Exception::text IS NULL
                                                     OR split_part({{FailureReason}}, ':', 1)
                                                        = @Exception::text)
                                            """;

    public async Task<List<MatchResultError>> GetProcessRunNonOkFilesAsync(
        int processRunId,
        string? status,
        string? exception,
        int skip,
        int take)
    {
        await using var connection = GetPostgresConnection();
        const string sql = $$"""
                            SELECT
                                matches_result_id,
                                file_id,
                                filename,
                                status,
                                {{FailureReason}} AS error,
                                date_time_utc
                            FROM public.matches_result
                            {{NonOkFilesWhere}}
                            ORDER BY filename, matches_result_id
                            OFFSET @Skip
                            LIMIT @Take;
                            """;

        return (await QueryAsync<MatchResultError>(
            connection,
            sql,
            0,
            new
            {
                ProcessRunId = processRunId,
                Status = status,
                Exception = exception,
                Skip = skip,
                Take = take
            })).ToList();
    }

    public async Task<int> GetProcessRunNonOkFilesCountAsync(
        int processRunId,
        string? status,
        string? exception)
    {
        await using var connection = GetPostgresConnection();
        const string sql = $"""
                            SELECT COUNT(*)
                            FROM public.matches_result
                            {NonOkFilesWhere};
                            """;

        return await QuerySingleOrDefaultAsync<int>(
            connection,
            sql,
            0,
            new
            {
                ProcessRunId = processRunId,
                Status = status,
                Exception = exception
            });
    }

    // A file that produced nothing at all - not even an error row - so it appears in no failure
    // group and in no list of non-Ok files.
    //
    // Both tests are needed: a document linked to two licence suffixes is dispatched twice and
    // claimed once, so the second name has no row of its own and the name test alone reports
    // every shared document as missing. The id is matched by pattern rather than position
    // because licence files are permit__guid.pdf and WR51 files are wr51__token__guid.pdf.
    public async Task<List<string>> GetProcessRunFilesWithNoResultAsync(int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT prf.file_name
                           FROM public.process_run_file prf
                           WHERE prf.process_run_id = @ProcessRunId
                             AND NOT EXISTS (
                                 SELECT 1
                                 FROM public.matches_result mr
                                 WHERE mr.process_run_id = prf.process_run_id
                                   AND lower(mr.filename) = lower(prf.file_name)
                             )
                             AND NOT EXISTS (
                                 SELECT 1
                                 FROM public.matches_result mr
                                 WHERE mr.process_run_id = prf.process_run_id
                                   AND mr.file_id::text = substring(
                                       lower(prf.file_name)
                                       FROM '([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})')
                             )
                           ORDER BY prf.file_name
                           LIMIT 200;
                           """;

        return (await QueryAsync<string>(
            connection,
            sql,
            0,
            new { ProcessRunId = processRunId })).ToList();
    }

    public async Task<List<ProcessRunFailureGroup>> GetProcessRunFailureGroupsAsync(int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = $$"""
                            SELECT
                                split_part({{FailureReason}}, ':', 1) AS Exception,
                                COUNT(*) AS Files
                            FROM public.matches_result
                            WHERE process_run_id = @ProcessRunId
                              AND status IS DISTINCT FROM 'Ok'
                            GROUP BY 1
                            ORDER BY COUNT(*) DESC;
                            """;

        return (await QueryAsync<ProcessRunFailureGroup>(
            connection,
            sql,
            0,
            new { ProcessRunId = processRunId })).ToList();
    }

    // A run can be capped or filtered to a subset, and that is recorded only in its description,
    // so its own declared work list is the denominator rather than any external expectation.
    public async Task<ProcessRunFileCounts> GetProcessRunFileCountsAsync(int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           SELECT
                               pr.number_of_files AS Declared,
                               COALESCE(
                                   NULLIF((
                                       SELECT COUNT(*)
                                           FROM process_run_file
                                           WHERE process_run_id = pr.process_run_id
                                   ), 0),
                                   (
                                       SELECT COUNT(DISTINCT file_id)
                                           FROM matches_result
                                           WHERE process_run_id = pr.process_run_id
                                   )
                               ) AS Processed
                           FROM process_run pr
                           WHERE pr.process_run_id = @ProcessRunId;
                           """;

        return await QuerySingleOrDefaultAsync<ProcessRunFileCounts>(
            connection,
            sql,
            0,
            new { ProcessRunId = processRunId }) ?? new ProcessRunFileCounts();
    }

    private async Task<T?> QuerySingleOrDefaultAsync<T>(
        NpgsqlConnection connection,
        string sql,
        int retryNumber,
        object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            var result = await connection.QuerySingleOrDefaultAsync<T>(sql, param);
            var duration = DateTime.Now - dtStart;

            if (_showAllLogs || duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(PostgresReadService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
            }

            return result;
        }
        catch (NpgsqlException ex)
        {
            if (ex.InnerException is not EndOfStreamException)
            {
                throw;
            }

            if (retryNumber > RetryHelper.MaxRetries)
            {
                throw;
            }

            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresReadService)} - QuerySingleOrDefaultAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresReadService));
            return await QuerySingleOrDefaultAsync<T>(
                GetPostgresConnection(),
                sql,
                retryNumber + 1,
                param);
        }
    }
    
    private async Task<T?> QueryFirstOrDefaultAsync<T>(
        NpgsqlConnection connection,
        string sql,
        int retryNumber,
        object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            var result = await connection.QueryFirstOrDefaultAsync<T>(sql, param);
            var duration = DateTime.Now - dtStart;

            if (_showAllLogs || duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(PostgresReadService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
            }

            return result;
        }
        catch (NpgsqlException ex)
        {
            if (ex.InnerException is not EndOfStreamException)
            {
                throw;
            }

            if (retryNumber > RetryHelper.MaxRetries)
            {
                throw;
            }

            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresReadService)} - QueryFirstOrDefaultAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresReadService));
            return await QueryFirstOrDefaultAsync<T>(
                GetPostgresConnection(),
                sql,
                retryNumber + 1,
                param);
        }
    }

    private async Task<IEnumerable<T>> QueryAsync<T>(NpgsqlConnection connection, string sql, int retryNumber,
        object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            var result = await connection.QueryAsync<T>(sql, param);
            var duration = DateTime.Now - dtStart;

            if (_showAllLogs || duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine(
                    $"WARNING - {nameof(PostgresReadService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
            }

            return result;
        }
        catch (NpgsqlException ex)
        {
            if (ex.InnerException is not EndOfStreamException)
            {
                throw;
            }

            if (retryNumber > RetryHelper.MaxRetries)
            {
                throw;
            }

            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresReadService)} - QueryAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresReadService));
            return await QueryAsync<T>(
                GetPostgresConnection(),
                sql,
                retryNumber + 1,
                param);
        }
    }

    private NpgsqlConnection GetPostgresConnection()
    {
        var dtStart = DateTime.Now;

        var conn = dataSourceProvider.DataSource.CreateConnection();
        var duration = DateTime.Now - dtStart;

        if (_showAllLogs || duration.TotalSeconds > 1)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(PostgresReadService)} - CreateConnection took {duration.TotalMilliseconds}ms");
        }

        return conn;
    }
    
    // TODO move to a 'Core' layer
    private static JsonSerializerOptions GetSerializerOptions() =>
        new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters =
            {
                new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)
            }
        };

    private readonly bool _showAllLogs = false;
}