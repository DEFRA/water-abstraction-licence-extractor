using System.Text.Json;
using Dapper;
using Npgsql;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Core.Models.Dms;
using WALE.ProcessFile.Core.Models.NoOcrService;
using WALE.ProcessFile.Core.Models.OcrService;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;

namespace WALE.ProcessFile.Database.PostgreSQL.Services;

public class PostgresWriteService(INpgsqlDataSourceProvider dataSourceProvider, JsonSerializerOptions? jsonSerializerOptions = null)
    : IDatabaseWriteService
{
    public async Task<ProcessRun> AddProcessRunAsync(ProcessRun processRun)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO process_run (description, start_date_time_utc, number_of_files, status, document_type)
                           VALUES (@Description, @StartDateTimeUtc, @NumberOfFiles, @Status, @DocumentType)
                           RETURNING process_run_id
                           """;

        processRun.ProcessRunId = await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                processRun.Description,
                processRun.StartDateTimeUtc,
                processRun.NumberOfFiles,
                processRun.Status,
                processRun.DocumentType
            });

        return processRun;
    }

    public async Task<ProcessRun> MarkProcessRunCompleteIfCompleteAsync(ProcessRun processRun)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE process_run pr
                           SET status = 'Completed',
                               end_date_time_utc = now()
                           WHERE pr.process_run_id = @ProcessRunId
                             AND pr.status <> 'Completed'
                             AND pr.number_of_files = (
                                 SELECT COUNT(*)
                                 FROM process_run_file prf
                                 WHERE prf.process_run_id = pr.process_run_id
                             )
                             AND NOT EXISTS (
                                 SELECT 1
                                 FROM process_run_file prf
                                 WHERE prf.process_run_id = pr.process_run_id
                                   AND prf.end_date_time_utc IS NULL
                             )
                           RETURNING pr.end_date_time_utc;
                           """;

      processRun.EndDateTimeUtc =  await ExecuteDateTimeScalarAsync(
            connection,
            sql,
            0,
            new
            {
                processRun.ProcessRunId,
            });
        
        return processRun;
    }

    public async Task<ProcessRunFile> AddProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO public.process_run_file 
                           (
                               process_run_id, 
                               file_name, 
                               start_date_time_utc
                           )
                           VALUES 
                           (
                               @ProcessRunId, 
                               @FileName, 
                               @UTCStartDateTime
                           )
                           ON CONFLICT (process_run_id, file_name) DO UPDATE
                               SET process_run_id = EXCLUDED.process_run_id
                           RETURNING process_run__file_id;
                           """;

        processRunFile.ProcessRunFileId = await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                processRunFile.ProcessRunId,
                processRunFile.FileName,
                UTCStartDateTime = DateTime.UtcNow
            });

        return processRunFile;
    }

    public async Task<ProcessRunFile> CompleteProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE process_run_file
                           SET
                               end_date_time_utc = @UTCEndDateTime
                           WHERE
                                process_run__file_id = @ProcessRunFileId
                           AND file_name = @FileName     
                           """;

        await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                processRunFile.FileName,
                processRunFile.ProcessRunFileId,
                UTCEndDateTime = DateTime.UtcNow
            });

        return processRunFile;
    }

    public async Task<ProcessRunFile> ReportErrorProcessRunFileAsync(ProcessRunFile processRunFile)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE process_run_file
                           SET
                               error_message = @ErrorMessage
                           WHERE
                                process_run__file_id = @ProcessRunFileId
                           AND file_name = @FileName     
                           """;

        await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                processRunFile.FileName,
                processRunFile.ProcessRunFileId,
                processRunFile.ErrorMessage
            });

        return processRunFile;
    }

    public async Task SaveMatchAsync(int matchesResultId, string? labelName, string? labelGroupName, string data)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO match (matches_result_id, label_name, label_group_name, data)
                           VALUES (@MatchesResultId, @LabelName, @LabelGroupName, @Data)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                MatchesResultId = matchesResultId,
                LabelName = labelName,
                LabelGroupName = labelGroupName,
                Data = data
            });
    }

    public async Task SaveMatchesAsync(
        int matchesResultId,
        IReadOnlyCollection<(string? LabelName, string? LabelGroupName, string Data)> matches)
    {
        if (matches.Count == 0)
        {
            return;
        }

        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO match (matches_result_id, label_name, label_group_name, data)
                           SELECT @MatchesResultId, m.label_name, m.label_group_name, m.data
                           FROM unnest(@LabelNames::text[], @LabelGroupNames::text[], @Data::text[])
                               AS m(label_name, label_group_name, data)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                MatchesResultId = matchesResultId,
                LabelNames = matches.Select(match => match.LabelName).ToArray(),
                LabelGroupNames = matches.Select(match => match.LabelGroupName).ToArray(),
                Data = matches.Select(match => match.Data).ToArray()
            });
    }

    public async Task<int> SaveStubMatchesResultAsync(string filename, Guid fileId, int processRunId, bool isUpdate = false)
    {
        await using var connection = GetPostgresConnection();

        string sql;

        if (isUpdate)
        {
            const string updateSql = """
               UPDATE matches_result
               SET
                    date_time_utc = @DateTimeUtc,
                    filename = @Filename,
                    data = @Data,
                    status = @Status
               WHERE
                    file_id = @FileId
                    AND process_run_id = @ProcessRunId;

               SELECT
                   matches_result_id
               FROM
                    matches_result
               WHERE
                    file_id = @FileId
                    AND process_run_id = @ProcessRunId;
               """;

            sql = updateSql;
        }
        else
        {
            const string insertSql = """
               INSERT INTO matches_result (file_id, filename, status, data, process_run_id, date_time_utc)
               VALUES (@FileId, @Filename, @Status, @Data, @ProcessRunId, @DateTimeUtc)
               RETURNING matches_result_id
               """;

            sql = insertSql;
        }

        const string status = nameof(ScrapeStatus.InProgress);
        var data = JsonSerializer.Serialize(new
        {
            Filename = filename,
            Status = status
        }, JsonHelper.GetSerializerOptions());
        
        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                Filename = filename,
                Status = status,
                Data = data,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<int> SaveErrorMatchesResultAsync(
        string filename,
        Guid fileId,
        int processRunId,
        string? error,
        bool isUpdate,
        ScrapeStatus status = ScrapeStatus.Error)
    {
        await using var connection = GetPostgresConnection();
        
        string sql;

        if (isUpdate)
        {
            const string updateSql = """
               UPDATE matches_result
               SET
                    date_time_utc = @DateTimeUtc,
                    error = @Error,
                    status = @Status
               WHERE
                    file_id = @FileId
                    AND process_run_id = @ProcessRunId;

               SELECT
                   matches_result_id
               FROM
                    matches_result
               WHERE
                    file_id = @FileId
                    AND process_run_id = @ProcessRunId;
               """;
            
            sql = updateSql;
        }
        else
        {
            const string insertSql = """
               INSERT INTO matches_result (file_id, status, data, error, process_run_id, date_time_utc)
               VALUES (@FileId, @status, @Data, @Error, @ProcessRunId, @DateTimeUtc)
               RETURNING matches_result_id
               """;
            
            sql = insertSql;            
        }

        var statusName = status.ToString();
        var data = JsonSerializer.Serialize(new
        {
            Filename = filename,
            Status = statusName,
            Error = error
        }, JsonHelper.GetSerializerOptions());
        
        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                Status = statusName,
                Data = data,
                Error = error,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<int> SaveMatchesResultAsync(string matchesResult, Guid fileId, int processRunId, bool isUpdate)
    {
        await using var connection = GetPostgresConnection();
        
        string sql;

        if (isUpdate)
        {
            const string updateSql = """
                               UPDATE matches_result
                               SET
                                    date_time_utc = @DateTimeUtc,
                                    data = @Data,
                                    status = @Status
                               WHERE
                                    file_id = @FileId
                                    AND process_run_id = @ProcessRunId;

                               SELECT
                                   matches_result_id
                               FROM
                                    matches_result
                               WHERE
                                    file_id = @FileId
                                    AND process_run_id = @ProcessRunId;
                               """;
            
            sql = updateSql;
        }
        else
        {
            const string insertSql = """
                                     INSERT INTO matches_result (file_id, status, data, process_run_id, date_time_utc)
                                     VALUES (@FileId, @status, @Data, @ProcessRunId, @DateTimeUtc)
                                     RETURNING matches_result_id
                                     """;
            
            sql = insertSql;            
        }

        
        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                Data = matchesResult,
                ProcessRunId = processRunId,
                Status = nameof(ScrapeStatus.Ok),
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<NoOcrServicePageCacheRequest> SaveNoOcrPageAsync(
        NoOcrServicePageCacheRequest request,
        string data,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO no_ocr_page_text_cache (file_id, page_number, no_ocr_service_name, data, process_run_id, date_time_utc)
                           VALUES (@FileId, @PageNumber, @NoOcrServiceName, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.PageNumber,
                request.NoOcrServiceName,
                Data = data,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
        
        return request;
    }

    public async Task SaveNoOcrImagesMetadata(NoOcrServiceMetadataCacheRequest request, string imagesMetadataStr,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO no_ocr_images_metadata_cache (file_id, no_ocr_service_name, response, date_time_utc, process_run_id)
                           VALUES (@FileId, @NoOcrServiceName, @Response, @DateTimeUtc, @ProcessRunId)
                           """;
        
        await ExecuteAsync(
            connection,
            sql,
            0,
        new
            {
                request.FileId,
                request.NoOcrServiceName,
                Response = imagesMetadataStr,
                DateTimeUtc = DateTime.UtcNow,
                ProcessRunId = processRunId
            });
    }

    public async Task<NoOcrServiceMetadataCacheRequest> SaveNoOcrPagesMetadata(
        NoOcrServiceMetadataCacheRequest request,
        string dataStr,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO no_ocr_pages_metadata_cache (file_id, no_ocr_service_name, response, date_time_utc, process_run_id) 
                           VALUES (@FileId, @NoOcrServiceName, @Response, @DateTimeUtc, @ProcessRunId)
                           """;
        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName,
                Response = dataStr,
                DateTimeUtc = DateTime.UtcNow,
                ProcessRunId = processRunId
            });
        
        return request;
    }

    public async Task DeleteNoOcrPagesMetadataAsync(NoOcrServiceMetadataCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM no_ocr_pages_metadata_cache
                           WHERE file_id = @FileId
                             AND no_ocr_service_name = @NoOcrServiceName;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.NoOcrServiceName
            });
    }

    public async Task SaveDocumentTextAsync(
        Guid fileId,
        string sourceService,
        int formatVersion,
        string text)
    {
        await using var connection = GetPostgresConnection();

        const string sql = """
                           INSERT INTO document_text
                               (file_id, source_service, format_version, text, date_time_utc)
                           VALUES
                               (@FileId, @SourceService, @FormatVersion, @Text, @DateTimeUtc)
                           ON CONFLICT (file_id) DO UPDATE SET
                               source_service = EXCLUDED.source_service,
                               format_version = EXCLUDED.format_version,
                               text = EXCLUDED.text,
                               date_time_utc = EXCLUDED.date_time_utc;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                SourceService = sourceService,
                FormatVersion = formatVersion,
                Text = text,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task SaveAllPagesTextAsync(
        string documentLinesStr,
        Guid fileId,
        string noOcrServiceName,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO all_pages_text (file_id, no_ocr_service_name, data, date_time_utc, process_run_id)
                           VALUES (@FileId, @NoOcrServiceName, @Data, @DateTimeUtc, @ProcessRunId)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                NoOcrServiceName = noOcrServiceName,
                Data = documentLinesStr,
                DateTimeUtc = DateTime.UtcNow,
                ProcessRunId = processRunId
            });
    }

    public async Task SaveImageOnPageMetadataAsync(
        int width,
        int height,
        Guid fileId,
        string noOcrServiceName,
        int imageNumber,
        int pageNumber,
        string extension,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO image_on_page (file_id, no_ocr_service_name, image_number, page_number, data, width, height, extension, date_time_utc, process_run_id)
                           VALUES (@FileId, @NoOcrServiceName, @ImageNumber, @PageNumber, @Data, @Width, @Height, @Extension, @DateTimeUtc, @ProcessRunId)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                NoOcrServiceName = noOcrServiceName,
                Data = Array.Empty<byte>(),
                Width = width,
                Height = height,
                ImageNumber = imageNumber,
                PageNumber = pageNumber,
                Extension = extension,
                DateTimeUtc = DateTime.UtcNow,
                ProcessRunId = processRunId
            });
    }

    public async Task SaveOcrImageTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO ocr_image_text_cache (file_id, ocr_service_name, image_number, page_number, data, process_run_id, date_time_utc)
                           VALUES (@FileId, @OcrServiceName, @ImageNumber, @PageNumber, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                Data = data,
                request.ImageNumber,
                request.PageNumber,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task SaveOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO ocr_screenshot_text_cache (file_id, ocr_service_name, page_number, data, process_run_id, date_time_utc) 
                           VALUES (@FileId, @OcrServiceName, @PageNumber, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                Data = data,
                request.PageNumber,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }
    
    public async Task SaveTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO ocr_temporary_image_text_cache (file_id, ocr_service_name, image_number, page_number, data, process_run_id, date_time_utc)
                           VALUES (@FileId, @OcrServiceName, @ImageNumber, @PageNumber, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                Data = data,
                request.ImageNumber,
                request.PageNumber,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task SaveTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request, string data, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO ocr_temporary_screenshot_text_cache (file_id, ocr_service_name, page_number, data, process_run_id, date_time_utc) 
                           VALUES (@FileId, @OcrServiceName, @PageNumber, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                Data = data,
                request.PageNumber,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task ClearCacheAsync()
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM all_pages_text;
                           DELETE FROM image_on_page;
                           DELETE FROM no_ocr_images_metadata_cache;
                           DELETE FROM no_ocr_pages_metadata_cache;
                           DELETE FROM no_ocr_page_text_cache;
                           DELETE FROM ocr_image_text_cache;
                           DELETE FROM ocr_screenshot_text_cache;
                           DELETE FROM page_screenshot;
                           DELETE FROM ocr_temporary_image_text_cache;
                           DELETE FROM ocr_temporary_screenshot_text_cache;
                           """;

        await ExecuteAsync(connection, sql, 0);
    }

    public async Task ClearCacheAsync(Guid fileId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM all_pages_text WHERE file_id = @FileId;
                           DELETE FROM image_on_page WHERE file_id = @FileId;
                           DELETE FROM no_ocr_images_metadata_cache WHERE file_id = @FileId;
                           DELETE FROM no_ocr_pages_metadata_cache WHERE file_id = @FileId;
                           DELETE FROM no_ocr_page_text_cache WHERE file_id = @FileId;
                           DELETE FROM ocr_image_text_cache WHERE file_id = @FileId;
                           DELETE FROM ocr_screenshot_text_cache WHERE file_id = @FileId;
                           DELETE FROM page_screenshot WHERE file_id = @FileId;
                           DELETE FROM ocr_temporary_image_text_cache WHERE file_id = @FileId;
                           DELETE FROM ocr_temporary_screenshot_text_cache WHERE file_id = @FileId;
                           """;
        
        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId
            });
    }

    public async Task UpdateProcessRunNameAsync(int processRunId, string? name)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE process_run
                           SET name = @Name
                           WHERE process_run_id = @ProcessRunId
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                ProcessRunId = processRunId,
                Name = name
            });
    }

    public async Task UpdateProcessRunAsync(ProcessRun processRun)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE process_run 
                           SET end_date_time_utc = @EndDateTimeUtc, Status = 'Completed',  success_count = @SuccessCount
                           WHERE process_run_id = @ProcessRunId
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                processRun.SuccessCount,
                processRun.ProcessRunId,
                processRun.EndDateTimeUtc
                
            });
    }
    
    public async Task SaveDmsFileReaderResultAsync(DmsFileReaderResult dmsFileReaderResult)
    {
        await using var connection = GetPostgresConnection();
        
        const string sql = @"
            INSERT INTO public.dms_file_reader (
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
                file_size)
            VALUES (
                @Status,
                @ErrorMessage,
                @LicenceNumber,
                @PermitNumber,
                @FileName,
                @OriginalFileName,
                @FileId,
                @DateOfIssue,
                @NumberOfPages,
                @PrimaryType,
                @SecondaryType,
                @FileType,
                @Confidence,
                @IdentifiedByRule,
                @MatchedTerms,
                @FileSize)";

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
        {
            dmsFileReaderResult.Status,
            dmsFileReaderResult.ErrorMessage,
            dmsFileReaderResult.LicenceNumber,
            dmsFileReaderResult.PermitNumber,
            dmsFileReaderResult.FileName,
            dmsFileReaderResult.OriginalFileName,
            dmsFileReaderResult.FileId,
            dmsFileReaderResult.DateOfIssue,
            dmsFileReaderResult.NumberOfPages,
            dmsFileReaderResult.PrimaryType,
            dmsFileReaderResult.SecondaryType,
            dmsFileReaderResult.FileType,
            dmsFileReaderResult.Confidence,
            dmsFileReaderResult.IdentifiedByRule,
            dmsFileReaderResult.MatchedTerms,
            dmsFileReaderResult.FileSize
        });
    }

    public async Task SaveImportRunDateAsync(string dataSource)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO import_dates (data_source, date_time)
                           VALUES (@DataSource, @DateTime)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                DataSource = dataSource,
                DateTime = DateTime.Now
            });
    }
    
    public async Task DeleteTemporaryOcrImageTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM ocr_temporary_image_text_cache
                           WHERE file_id = @FileId
                               AND ocr_service_name = @OcrServiceName 
                               AND page_number = @PageNumber 
                               AND image_number = @ImageNumber;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                request.FileId,
                request.OcrServiceName,
                request.ImageNumber,
                request.PageNumber
            });
    }

    public async Task DeleteTemporaryOcrScreenshotTextAsync(OcrServiceImageTextCacheRequest request)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM ocr_temporary_screenshot_text_cache
                           WHERE
                                file_id = @FileId
                                AND ocr_service_name = @OcrServiceName
                                AND page_number = @PageNumber
                           """;

        await ExecuteAsync(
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

    public async Task AddDmsFileIdInformationAsync(DmsFileIdInformation newDmsFileIdInformation)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO sharepoint_fileid (file_id, dms_file_path, process_run_id, status, status_date_utc) 
                           VALUES (@FileId, @DmsFilePath, @ProcessRunId, @Status, @StatusDateUtc);
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                newDmsFileIdInformation.FileId,
                newDmsFileIdInformation.DmsFilePath,
                newDmsFileIdInformation.ProcessRunId,
                newDmsFileIdInformation.Status,
                newDmsFileIdInformation.StatusDateUtc
            });
    }

    private async Task<DateTime> ExecuteDateTimeScalarAsync(NpgsqlConnection connection, string sql, int retryNumber, object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            var result = await connection.ExecuteScalarAsync<DateTime>(sql, param);
            var duration =  DateTime.Now - dtStart;

            if (duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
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
            
            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - ExecuteScalarAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresWriteService));
            return await ExecuteDateTimeScalarAsync(GetPostgresConnection(), sql, retryNumber + 1, param);
        }
    }
    private async Task<int> ExecuteScalarAsync(NpgsqlConnection connection, string sql, int retryNumber, object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            var result = await connection.ExecuteScalarAsync<int>(sql, param);
            var duration =  DateTime.Now - dtStart;

            if (duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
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
            
            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - ExecuteScalarAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresWriteService));
            return await ExecuteScalarAsync(GetPostgresConnection(), sql, retryNumber + 1, param);
        }
    }
    
    private async Task ExecuteAsync(NpgsqlConnection connection, string sql, int retryNumber, object? param = null)
    {
        try
        {
            var dtStart = DateTime.Now;
            var thisQueryNumber = NpgsqlDataSourceProvider.QueryNumber++;

            if (NpgsqlDataSourceProvider.AddDebugLogging)
            {
                NpgsqlDataSourceProvider.Queries.Add((thisQueryNumber, sql));
            }

            await connection.ExecuteAsync(sql, param);
            var duration =  DateTime.Now - dtStart;

            if (duration.TotalSeconds > 1)
            {
                ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - Query {thisQueryNumber} - {sql.Replace("\n", " ")} took {duration.TotalMilliseconds}ms");
            }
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
            
            ConsoleHelper.WriteLine($"WARNING - {nameof(PostgresWriteService)} - ExecuteAsync retrying");

            await RetryHelper.WaitWithMessageAsync(retryNumber, nameof(PostgresReadService));
            await ExecuteAsync(GetPostgresConnection(), sql, retryNumber + 1, param);
        }
    }
    
    private NpgsqlConnection GetPostgresConnection()
    {
        var dtStart = DateTime.Now;

        var conn = dataSourceProvider.DataSource.CreateConnection();
        var duration = DateTime.Now - dtStart;

        if (duration.TotalSeconds > 1)
        {
            ConsoleHelper.WriteLine(
                $"WARNING - {nameof(PostgresReadService)} - CreateConnection took {duration.TotalMilliseconds}ms");
        }

        return conn;
    }
}