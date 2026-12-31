using System.Text.Json;
using Dapper;
using Npgsql;
using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;
using WALE.ProcessFile.Database.PostgreSQL.Services;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;
using WRADI.Core.AbstractionLicence.Models.ProcessRunLicenceDisplay.DTOs;

namespace WRADI.Database.PostgreSQL.AbstractionLicence.Services;

public class PostgresAbstractionLicenceWriteService(INpgsqlDataSourceProvider dataSourceProvider)
    : IAbstractionLicenceDatabaseWriteService
{
    public async Task<int> SaveLicenceSetAsync(string licenceSetId, string shortLicenceSetId, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO licence_set (schema_licence_set_id, short_licence_set_id, process_run_id, date_time_utc) 
                           VALUES (@SchemaLicenceSetId, @ShortLicenceSetId, @ProcessRunId, @DateTimeUtc)
                           RETURNING licence_set_id
                           """;

        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new {
                SchemaLicenceSetId = licenceSetId,
                ShortLicenceSetId = shortLicenceSetId,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task DeleteLicenceSetsAsync(IReadOnlyCollection<int> licenceSetIds, int processRunId)
    {
        if (licenceSetIds.Count == 0)
        {
            return;
        }

        await using var connection = GetPostgresConnection();

        // One statement, so a set is never left without its licences, types or aggregates
        const string sql = """
                           WITH deleted AS (
                               DELETE FROM licence_set
                               WHERE licence_set_id = ANY(@LicenceSetIds)
                                 AND process_run_id = @ProcessRunId
                               RETURNING licence_set_id
                           ),
                           deleted_licences AS (
                               DELETE FROM licence_set_licence
                               WHERE licence_set_id IN (SELECT licence_set_id FROM deleted)
                           ),
                           deleted_types AS (
                               DELETE FROM licence_set_type
                               WHERE licence_set_id IN (SELECT licence_set_id FROM deleted)
                           )
                           DELETE FROM aggregate_set
                           WHERE licence_set_id IN (SELECT licence_set_id FROM deleted)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSetIds = licenceSetIds.ToArray(),
                ProcessRunId = processRunId
            });
    }

    public async Task UpdateLicenceAsync(
        int licenceId,
        string licenceData,
        Guid? fileId,
        int processRunId,
        string status,
        string? filename,
        string? permitNumber,
        string? licenceNumber,
        int matchesResultId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE licence
                           SET
                               filename = @Filename
                               ,permit_number = @PermitNumber
                               ,licence_number = @LicenceNumber
                               ,file_id = @FileId
                               ,status = @Status
                               ,data = @Data
                               ,matches_result_id = case when @MatchesResultId is null then matches_result_id else @MatchesResultId end
                           WHERE
                                licence_id = @LicenceId
                                AND process_run_id = @ProcessRunId
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                FileId = fileId,
                Filename = filename,
                PermitNumber = permitNumber,
                LicenceNumber = licenceNumber,
                LicenceId = licenceId,
                Data = licenceData,
                ProcessRunId = processRunId,
                Status = status,
                MatchesResultId = matchesResultId != 0 ? matchesResultId : (int?)null
            });
    }

    public async Task<int> SaveLicenceAsync(
        string? licenceNumber,
        int matchesResultId,
        string? filename,
        string status,
        string licenceData,
        Guid? fileId,
        string? permitNumber,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO licence (file_id, matches_result_id, licence_number, filename, status, data, process_run_id, permit_number, date_time_utc)
                           VALUES (@FileId, @MatchesResultId, @LicenceNumber, @filename, @Status, @Data, @ProcessRunId, @PermitNumber, @DateTimeUtc)
                           RETURNING licence_id
                           """;

        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new {
                FileId = fileId,
                MatchesResultId = matchesResultId,
                LicenceNumber = licenceNumber,
                Filename = filename,
                Status = status,
                Data = licenceData,
                ProcessRunId = processRunId,
                PermitNumber = permitNumber,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task UpdateLicenceSetLicenceAsync(LicenceSetLicence licenceSetLicence)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE
                                licence_set_licence
                           SET
                                licence_id = @LicenceId
                           WHERE
                                licence_set_id = @LicenceSetId
                                AND licence_number = @LicenceNumber
                                AND process_run_id = @ProcessRunId
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                licenceSetLicence.LicenceSetId,
                licenceSetLicence.LicenceId,
                licenceSetLicence.LicenceNumber,
                licenceSetLicence.ProcessRunId
            });
    }

    public async Task InsertLicenceSetLicenceAsync(int licenceSetId, int? licenceId, string? licenceNumber,
        string licenceVersionId,
        int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO licence_set_licence (licence_set_id, licence_id, licence_number, licence_version_id, process_run_id, date_time_utc) 
                           VALUES (@LicenceSetId, @LicenceId, @LicenceNumber, @LicenceVersionId, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSetId = licenceSetId,
                LicenceId = licenceId,
                LicenceNumber = licenceNumber ?? "UNKNOWN",
                LicenceVersionId = licenceVersionId,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task SaveLicenceSetTypeAsync(int licenceSetId, int licenceSetType, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO licence_set_type (licence_set_id, licence_set_type) 
                           VALUES (@LicenceSetId, @LicenceSetType)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSetId = licenceSetId,
                LicenceSetType = licenceSetType
            });
    }
    
    public async Task SaveLicenceFinderResultsAsync(List<LicenceFinderResult> results, string licenceType)
    {
        foreach (var result in results)
        {
            await SaveLicenceFinderResultAsync(result, licenceType);
        }
    }

    public async Task SaveVersionFilesToDownloadAsync(List<VersionFileToDownload> results, string licenceType)
    {
        foreach (var result in results)
        {
            await SaveVersionFileToDownloadAsync(result, licenceType);
        }
    }

    public async Task SaveVersionFilesAsync(List<VersionFile> results, string licenceType)
    {
        foreach (var result in results)
        {
            await SaveVersionFileAsync(result, licenceType);
        }
    }
    
    private async Task SaveVersionFileToDownloadAsync(VersionFileToDownload result, string licenceType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO version_files_to_download (
                                    permit_number,
                                    full_path,
                                    site_path,
                                    library_and_file_path,
                                    licence_type)
                               VALUES (
                                    @PermitNumber,
                                    @FullPath,
                                    @SitePath,
                                    @LibraryAndFilePath,
                                    @LicenceType)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                result.PermitNumber,
                result.FullPath,
                result.SitePath,
                result.LibraryAndFilePath,
                LicenceType = licenceType
            });
    }
    
    private async Task SaveVersionFileAsync(VersionFile result, string licenceType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO version_files (
                                    permit_number,
                                    full_path,
                                    site_path,
                                    library_and_file_path,
                                    region_id,
                                    file_name,
                                    file_id,
                                    file_size,
                                    licence_type)
                               VALUES (
                                    @PermitNumber,
                                    @FullPath,
                                    @SitePath,
                                    @LibraryAndFilePath,
                                    @RegionId,
                                    @FileName,
                                    @FileId,
                                    @FileSize,
                                    @LicenceType)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                result.PermitNumber,
                result.FullPath,
                result.SitePath,
                result.LibraryAndFilePath,
                result.RegionId,
                result.FileName,
                result.FileId,
                result.FileSize,
                LicenceType = licenceType
            });
    }

    public async Task ClearVersionFilesToDownloadAsync(string licenceType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM version_files_to_download
                            WHERE licence_type = @LicenceType;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceType = licenceType
            });
    }
    
    public async Task ClearVersionFilesAsync(string licenceType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM version_files
                            WHERE licence_type = @LicenceType;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceType = licenceType
            });
    }
    
    public async Task ClearLicenceFinderResultsAsync(string licenceType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           DELETE FROM licence_finder_result
                               WHERE licence_type = @LicenceType;
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceType = licenceType
            });
    }
    
    private async Task SaveLicenceFinderResultAsync(LicenceFinderResult result, string licenceType)
    {
        await using var connection = GetPostgresConnection();
        
        Console.WriteLine($"Saving for fileId: {result.FileId} - licence_finder_result: {licenceType}");

        var licenceTypeSanitised = licenceType.ToLower() switch
        {
            "abstraction" => "Abstraction",
            "impoundment" => "Impoundment",
            _ => throw new Exception($"Unknown licence type: {licenceType}")
        };

        var sql = @$"
                            INSERT INTO licence_finder_result (
                                    permit_number,
                                    dms_permit_number,
                                    file_url,
                                    rule_used,
                                    change_audit_action,
                                    license_number,
                                    document_date,
                                    signature_date,
                                    date_of_issue,
                                    other_reference,
                                    file_size,
                                    disclosure_status,
                                    region,
                                    nald_id,
                                    nald_issue_no,
                                    nald_increment_no,
                                    primary_template,
                                    secondary_template,
                                    number_of_pages,
                                    doi_signature_date_match,
                                    included_in_version_match,
                                    single_licence_in_version_match,
                                    version_match_file_url,
                                    duplicate_licence_in_version_match_result,
                                    nald_issue,
                                    file_id,
                                    file_id_status,
                                    file_id_status_change_date,
                                    is_water_company,
                                    folder_name_auto_correct,
                                    seen_in_dms_extract,
                                    we_have_downloaded,
                                    live_licence_found,
                                    licence_type)
                               VALUES (
                                    @PermitNumber,
                                    @DmsPermitNumber,
                                    @FileUrl,
                                    @RuleUsed,
                                    @ChangeAuditAction,
                                    @LicenseNumber,
                                    @DocumentDate,
                                    @SignatureDate,
                                    @DateOfIssue,
                                    @OtherReference,
                                    @FileSize,
                                    @DisclosureStatus,
                                    @Region,
                                    @NaldId,
                                    @NaldIssueNo,
                                    @NaldIncrementNo,
                                    @PrimaryTemplate,
                                    @SecondaryTemplate,
                                    @NumberOfPages,
                                    @DoiSignatureDateMatch,
                                    @IncludedInVersionMatch,
                                    @SingleLicenceInVersionMatch,
                                    @VersionMatchFileUrl,
                                    @DuplicateLicenceInVersionMatchResult,
                                    @NaldIssue,
                                    @FileId,
                                    @FileIdStatus,
                                    @FileIdStatusChangeDate,
                                    @IsWaterCompany,
                                    @FolderNameAutoCorrect,
                                    @SeenInDmsExtract,
                                    @WeHaveDownloaded,
                                    @LiveLicenceFound,
                                    '{licenceTypeSanitised}');";
        
        await ExecuteAsync(
            connection,
            sql,
            0,
            result);
    }

    public async Task SaveAggregateSetAsync(int licenceSetId, string? aggregateSetId, string data, int processRunId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO aggregate_set (licence_set_id, schema_aggregate_set_id, data, process_run_id, date_time_utc)
                           VALUES (@LicenceSetId, @SchemaAggregateSetId, @Data, @ProcessRunId, @DateTimeUtc)
                           """;

        await ExecuteAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSetId = licenceSetId,
                SchemaAggregateSetId = aggregateSetId,
                Data = data,
                ProcessRunId = processRunId,
                DateTimeUtc = DateTime.UtcNow
            });
    }
    
    public async Task<int> SaveLicenceSectionVerificationAsync(LicenceSectionVerification verification)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO licence_section_verification (licence_file_id, source_licence_number, process_run_id, licence_section_name, licence_section_scraped_value, licence_section_snapshot_value, licence_section_override_value, verification_type, licence_section_item_id, notes, created_date_time_utc)
                           VALUES (@LicenceFileId, @SourceLicenceNumber, @ProcessRunId, @LicenceSectionName, CAST(@LicenceSectionScrapedValue AS jsonb), CAST(@LicenceSectionSnapshotValue AS jsonb), CAST(@LicenceSectionOverrideValue AS jsonb), @VerificationType, @LicenceSectionItemId, @Notes, @CreatedDateTimeUtc)
                           RETURNING licence_section_verification_id
                           """;

        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                verification.LicenceFileId,
                verification.SourceLicenceNumber,
                verification.ProcessRunId,
                verification.LicenceSectionName,
                verification.LicenceSectionScrapedValue,
                verification.LicenceSectionSnapshotValue,
                verification.LicenceSectionOverrideValue,
                verification.VerificationType,
                verification.LicenceSectionItemId,
                verification.Notes,
                CreatedDateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<int> DeleteLicenceSectionVerificationAsync(int licenceSectionVerificationId)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           UPDATE licence_section_verification
                           SET deleted_date_time_utc = @DeletedDateTimeUtc
                           WHERE licence_section_verification_id = @LicenceSectionVerificationId
                             AND deleted_date_time_utc IS NULL
                           RETURNING licence_section_verification_id
                           """;

        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSectionVerificationId = licenceSectionVerificationId,
                DeletedDateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<int> DeleteLicenceSectionVerificationsAsync(IEnumerable<int> licenceSectionVerificationIds)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           WITH deleted AS (
                               UPDATE licence_section_verification
                               SET deleted_date_time_utc = @DeletedDateTimeUtc
                               WHERE licence_section_verification_id = ANY(@LicenceSectionVerificationIds)
                                 AND deleted_date_time_utc IS NULL
                               RETURNING licence_section_verification_id
                           )
                           SELECT COUNT(*)::int FROM deleted
                           """;

        return await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                LicenceSectionVerificationIds = licenceSectionVerificationIds.ToArray(),
                DeletedDateTimeUtc = DateTime.UtcNow
            });
    }

    public async Task<long> UpsertLicenceListItemAsync(
        UpsertLicenceListItem item,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        ValidateItem(item);

        await using var connection = GetPostgresConnection();
        await connection.OpenAsync(cancellationToken);
        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            var licenceListItemId =
                await UpsertLicenceListItemInternalAsync(
                    connection,
                    transaction,
                    item,
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return licenceListItemId;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
    
    public async Task<IReadOnlyCollection<long>>
        UpsertLicenceListItemManyAsync(
            IReadOnlyCollection<UpsertLicenceListItem> items,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            return [];
        }

        foreach (var item in items)
        {
            ValidateItem(item);
        }

        await using var connection = GetPostgresConnection();

        await connection.OpenAsync(cancellationToken);
        
        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        var savedIds = new List<long>(items.Count);

        try
        {
            foreach (var item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var licenceListItemId =
                    await UpsertLicenceListItemInternalAsync(
                        connection,
                        transaction,
                        item,
                        cancellationToken);

                savedIds.Add(licenceListItemId);
            }

            await transaction.CommitAsync(cancellationToken);

            return savedIds;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task AddDocumentNaldPurposeMapAsync(
        string documentDescription,
        NaldPurposeData naldPurpose,
        string matchType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO public.document_nald_purpose_map(
                                document_purpose,
                                nald_purpose_primary_category_code,
                                nald_purpose_secondary_category_code,
                                nald_purpose_use_code,
                                match_type)
                           VALUES (
                                   @DocumentPurpose,
                                   @NaldPurposePrimaryCategoryCode,
                                   @NaldPurposeSecondaryCategoryCode,
                                   @NaldPurposeUseCode,
                                   @MatchType);
                           """;

        await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                DocumentPurpose = documentDescription,
                NaldPurposePrimaryCategoryCode = naldPurpose.PrimaryCategoryCode,
                NaldPurposeSecondaryCategoryCode = naldPurpose.SecondaryCategoryCode,
                NaldPurposeUseCode = naldPurpose.UseCode,
                MatchType = matchType
            });
    }

    public async Task AddDocumentNaldPurposeMatchAsync(
        string licNo,
        string documentDescription,
        NaldPurposeData naldPurpose,
        string matchType)
    {
        await using var connection = GetPostgresConnection();
        const string sql = """
                           INSERT INTO public.document_nald_purpose_match(
                                lic_no,
                                document_purpose,
                                nald_purpose_primary_category_code,
                                nald_purpose_secondary_category_code,
                                nald_purpose_use_code,
                                match_type,
                                date_time_utc)
                           SELECT
                               @LicNo,
                               @DocumentPurpose,
                               @NaldPurposePrimaryCategoryCode,
                               @NaldPurposeSecondaryCategoryCode,
                               @NaldPurposeUseCode,
                               @MatchType,
                               @DateTimeUtc
                           WHERE
                           NOT EXISTS (
                                SELECT 1
                                FROM public.document_nald_purpose_match
                                WHERE
                                    lic_no = @LicNo
                                    AND document_purpose = @DocumentPurpose
                           );
                           """;

        await ExecuteScalarAsync(
            connection,
            sql,
            0,
            new
            {
                LicNo = licNo,
                DocumentPurpose = documentDescription,
                NaldPurposePrimaryCategoryCode = naldPurpose.PrimaryCategoryCode,
                NaldPurposeSecondaryCategoryCode = naldPurpose.SecondaryCategoryCode,
                NaldPurposeUseCode = naldPurpose.UseCode,
                MatchType = matchType,
                DateTimeUtc = DateTime.UtcNow
            });
    }

    public Task<int> CreateVerificationsBackupVersionAsync(IEnumerable<LicenceSectionVerification>  verifications)
    {
        throw new NotImplementedException();
    }

    public async Task<bool> ImportVerificationsAsync(IEnumerable<LicenceSectionVerification> verifications)
    {
        await using var connection = GetPostgresConnection();
        // Get backup version
      var versionNumber =  await GetBackupVersionNumber(connection);

        // Backup current Data set
        var savedBackupCount = await BackupCurrentDataSet(connection, versionNumber);
        
       // Validate Export
       var currentVerificationsCount = await GetCurrentVerificationCount(connection);

       if (savedBackupCount != currentVerificationsCount)
       {
           // rollback export and exit
           await DeleteBackedUpVersionData(connection, versionNumber);
           
           await DeleteBackupVersion(connection, versionNumber);
           
           throw new Exception("Import failed");
       }
       
       // Delete current data set
       await DeleteAllVerifications(connection);
       
       // Import verifications
       await BatchVerifications(verifications, connection);

       return true;
    }

    private async Task BatchVerifications(IEnumerable<LicenceSectionVerification> verifications, NpgsqlConnection connection)
    {
        const int batchSize = 100;
        const int maxRetries = 3;
        var licenceSectionVerifications = verifications.ToList();

        foreach (var batch in licenceSectionVerifications.Chunk(batchSize))
        {
            var attempt = 0;

            while (true)
            {
                try
                {
                    await ImportNewVerifications(connection, batch);

                    break;
                }
                catch (HttpRequestException ex)
                    when (attempt < maxRetries)
                {
                    attempt++;

                    var delay = TimeSpan.FromSeconds(
                        Math.Pow(2, attempt)
                    );

                    await Task.Delay(
                        delay);
                }
            }
        }
    }

    private static async Task ImportNewVerifications(NpgsqlConnection connection,
        IEnumerable<LicenceSectionVerification> verifications)
    {
        const string sql = """
                           INSERT INTO licence_section_verification
                           (
                               licence_file_id,
                               source_licence_number,
                               process_run_id,
                               licence_section_name,
                               verification_type,
                               created_date_time_utc,
                               licence_section_scraped_value,
                               licence_section_snapshot_value,
                               licence_section_override_value,
                               notes,
                               licence_section_item_id,
                               deleted_date_time_utc,
                               imported_date_time_utc,
                               imported_from_process_run_id,
                               import_notes
                           )
                           VALUES
                           (
                               @LicenceFileId,
                               @SourceLicenceNumber,
                               @ProcessRunId,
                               @LicenceSectionName,
                               @VerificationType,
                               @CreatedDateTimeUtc,
                               NULLIF(@LicenceSectionScrapedValue, '')::jsonb,
                               NULLIF(@LicenceSectionSnapshotValue, '')::jsonb,
                               NULLIF(@LicenceSectionOverrideValue, '')::jsonb,
                               @Notes,
                               @LicenceSectionItemId,
                               @DeletedDateTimeUtc,
                               @ImportedDateTimeUtc,
                               @ImportedFromProcessRunId,
                               @ImportNotes
                           );
                           """;

        await connection.ExecuteAsync(sql, verifications);
    }

    private static async Task DeleteAllVerifications(NpgsqlConnection connection)
    {
        await connection.ExecuteAsync(
            """
            DELETE FROM licence_section_verification;
            """);
    }

    private static async Task DeleteBackupVersion(NpgsqlConnection connection, int versionNumber)
    {
       await connection.ExecuteAsync(
            """
            DELETE FROM licence_section_verification_backup_version
            WHERE backup_version = @BackupVersion;
            """,
            new { BackupVersion = versionNumber });
    }

    private static async Task DeleteBackedUpVersionData(NpgsqlConnection connection, int versionNumber)
    {
        await connection.ExecuteAsync(
            """
            DELETE FROM licence_section_verification_backup
            WHERE backup_version = @BackupVersion;
            """,
            new { BackupVersion = versionNumber });
    }

    private static async Task<int> GetCurrentVerificationCount(NpgsqlConnection connection)
    {
        const string sql = """
                           SELECT COUNT(*)
                           FROM licence_section_verification;
                           """;

        return await connection.ExecuteScalarAsync<int>(sql);
    }

    private static async Task<int> BackupCurrentDataSet(NpgsqlConnection connection, int backupVersion)
    {
        const string sql = """
                           INSERT INTO licence_section_verification_backup
                           (
                               backup_version,
                               licence_section_verification_id,
                               licence_file_id,
                               process_run_id,
                               licence_section_name,
                               verification_type,
                               created_date_time_utc,
                               licence_section_scraped_value,
                               licence_section_override_value,
                               notes,
                               licence_section_item_id,
                               licence_section_snapshot_value,
                               deleted_date_time_utc,
                               imported_date_time_utc,
                               imported_from_process_run_id,
                               import_notes
                           )
                           SELECT
                               @BackupVersion,
                               licence_section_verification_id,
                               licence_file_id,
                               process_run_id,
                               licence_section_name,
                               verification_type,
                               created_date_time_utc,
                               licence_section_scraped_value,
                               licence_section_override_value,
                               notes,
                               licence_section_item_id,
                               licence_section_snapshot_value,
                               deleted_date_time_utc,
                               imported_date_time_utc,
                               imported_from_process_run_id,
                               import_notes
                           FROM licence_section_verification;
                           """;

        return await connection.ExecuteAsync(sql, new
        {
            BackupVersion = backupVersion
        });
    }

    private static async Task<int> GetBackupVersionNumber(NpgsqlConnection connection)
    {
        const string sql = """
                           INSERT INTO licence_section_verification_backup_version
                           DEFAULT VALUES
                           RETURNING backup_version;
                           """;

        return await connection.QuerySingleAsync<int>(sql);
    }

    private static async Task<long>
        UpsertLicenceListItemInternalAsync(
            NpgsqlConnection connection,
            NpgsqlTransaction transaction,
            UpsertLicenceListItem item,
            CancellationToken cancellationToken)
    {
        var summary = CreateSummary(item);

        var licenceListItemId =
            await UpsertParentAsync(
                connection,
                transaction,
                item,
                summary,
                cancellationToken);
        
        await ReplaceLinkedLicencesAsync(
            connection,
            transaction,
            licenceListItemId,
            item.LinkedLicences,
            cancellationToken);

        await ReplaceLicenceSetsAsync(
            connection,
            transaction,
            item.ProcessRunId,
            licenceListItemId,
            item.LicenceSets,
            cancellationToken);

        await ReplaceVerificationsAsync(
            connection,
            transaction,
            item.ProcessRunId,
            licenceListItemId,
            item.LicenceSectionVerifications,
            cancellationToken);

        return licenceListItemId;
    }

    private static async Task<long> UpsertParentAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        UpsertLicenceListItem item,
        LicenceListItemSummary summary,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO licence_list_item
            (
                process_run_id,
                file_id,
                licence_id,
                matches_result_id,
                filename,
                licence_number,
                licence_holder,
                limits_count,
                aggregates_count,
                aggregate_ids,
                aggregates,
                has_in_licence_aggregate,
                has_licence_to_licence_aggregate,
                nald_aggregate,
                ocr,
                issue_date,
                issue_year,
                nald_orig_signature_date,
                nald_signature_date,
                is_issue_date_flagged,
                issuer,
                region_id,
                means_found,
                status,
                scrape_status,
                purposes_count,
                points_count,
                purposes,
                points,
                linked_licences_count,
                licence_sets_count,
                verification_sections_count,
                verification_items_count,
                has_verifications,
                is_licence_number_flagged,
                licence_number_flag_reason,
                search_text,
                source_data,
                created_date_time_utc,
                updated_date_time_utc
            )
            VALUES
            (
                @ProcessRunId,
                @FileId,
                @LicenceId,
                @MatchesResultId,
                @Filename,
                @LicenceNumber,
                @LicenceHolder,
                @LimitsCount,
                @AggregatesCount,
                @AggregateIds,
                @Aggregates,
                @HasInLicenceAggregate,
                @HasLicenceToLicenceAggregate,
                @NaldAggregate,
                @Ocr,
                @IssueDate,
                @IssueYear,
                @NaldOrigSignatureDate,
                @NaldSignatureDate,
                @IsIssueDateFlagged,
                @Issuer,
                @RegionId,
                @MeansFound,
                @Status,
                @ScrapeStatus,
                @PurposesCount,
                @PointsCount,
                @Purposes,
                @Points,
                @LinkedLicencesCount,
                @LicenceSetsCount,
                @VerificationSectionsCount,
                @VerificationItemsCount,
                @HasVerifications,
                @IsLicenceNumberFlagged,
                @LicenceNumberFlagReason,
                @SearchText,
                CAST(@SourceData AS jsonb),
                NOW(),
                NOW()
            )
            ON CONFLICT
            (
                process_run_id,
                file_id,
                licence_number
            )
            DO UPDATE SET
                licence_id = @LicenceId,
                matches_result_id = @MatchesResultId,
                filename = EXCLUDED.filename,
                licence_holder = EXCLUDED.licence_holder,
                limits_count = EXCLUDED.limits_count,
                aggregates_count = EXCLUDED.aggregates_count,
                aggregate_ids = EXCLUDED.aggregate_ids,
                aggregates = EXCLUDED.aggregates,
                has_in_licence_aggregate = EXCLUDED.has_in_licence_aggregate,
                has_licence_to_licence_aggregate = EXCLUDED.has_licence_to_licence_aggregate,
                nald_aggregate = EXCLUDED.nald_aggregate,
                ocr = EXCLUDED.ocr,
                issue_date = EXCLUDED.issue_date,
                issue_year = EXCLUDED.issue_year,
                nald_orig_signature_date = EXCLUDED.nald_orig_signature_date,
                nald_signature_date = EXCLUDED.nald_signature_date,
                is_issue_date_flagged = EXCLUDED.is_issue_date_flagged,
                issuer = EXCLUDED.issuer,
                region_id = EXCLUDED.region_id,
                means_found = EXCLUDED.means_found,
                status = EXCLUDED.status,
                scrape_status = EXCLUDED.scrape_status,
                purposes_count = EXCLUDED.purposes_count,
                points_count = EXCLUDED.points_count,
                purposes = EXCLUDED.purposes,
                points = EXCLUDED.points,
                linked_licences_count =
                    EXCLUDED.linked_licences_count,
                licence_sets_count =
                    EXCLUDED.licence_sets_count,
                verification_sections_count =
                    EXCLUDED.verification_sections_count,
                verification_items_count =
                    EXCLUDED.verification_items_count,
                has_verifications =
                    EXCLUDED.has_verifications,
                is_licence_number_flagged =
                    EXCLUDED.is_licence_number_flagged,
                licence_number_flag_reason =
                    EXCLUDED.licence_number_flag_reason,
                search_text = EXCLUDED.search_text,
                source_data = EXCLUDED.source_data,
                updated_date_time_utc = NOW()
            RETURNING licence_list_item_id;
            """;

        var parameters = new
        {
            item.ProcessRunId,
            item.FileId,
            item.LicenceId,
            item.MatchesResultId,
            item.Filename,
            item.LicenceNumber,
            item.LicenceHolder,
            item.LimitsCount,
            item.AggregatesCount,
            item.AggregateIds,
            item.Aggregates,
            item.HasInLicenceAggregate,
            item.HasLicenceToLicenceAggregate,
            item.NaldAggregate,
            item.Ocr,
            IssueDate = ToDateTime(item.IssueDate),
            IssueYear = item.IssueDate?.Year,
            NaldOrigSignatureDate = ToDateTime(item.NaldOrigSignatureDate),
            NaldSignatureDate = ToDateTime(item.NaldSignatureDate),
            item.IsIssueDateFlagged,
            item.Issuer,
            item.RegionId,
            item.MeansFound,
            item.Status,
            ScrapeStatus = item.ScrapeStatus.ToString(),
            summary.PurposesCount,
            summary.PointsCount,
            item.Purposes,
            item.Points,
            summary.LinkedLicencesCount,
            summary.LicenceSetsCount,
            summary.VerificationSectionsCount,
            summary.VerificationItemsCount,
            summary.HasVerifications,
            item.IsLicenceNumberFlagged,
            item.LicenceNumberFlagReason,
            summary.SearchText,
            SourceData = NullIfWhiteSpace(item.SourceData)
        };

        return await connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
    }
    
    private static DateTime? ToDateTime(DateOnly? value)
    {
        return value?.ToDateTime(TimeOnly.MinValue);
    }

    private static DateTime ToDateTime(DateOnly value)
    {
        return value.ToDateTime(TimeOnly.MinValue);
    }
    
    private static async Task ReplaceLinkedLicencesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long licenceListItemId,
        IReadOnlyCollection<UpsertLinkedLicenceItem> linkedLicences,
        CancellationToken cancellationToken)
    {
        const string deleteSql =
            """
            DELETE FROM licence_list_item_linked_licence
            WHERE licence_list_item_id = @LicenceListItemId;
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                deleteSql,
                new
                {
                    LicenceListItemId = licenceListItemId
                },
                transaction,
                cancellationToken: cancellationToken));

        foreach (var linkedLicence in linkedLicences)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var linkedLicenceId =
                await InsertLinkedLicenceAsync(
                    connection,
                    transaction,
                    licenceListItemId,
                    linkedLicence,
                    cancellationToken);

            await InsertLinkLocationsAsync(
                connection,
                transaction,
                linkedLicenceId,
                linkedLicence.ContainedIn,
                cancellationToken);
        }
    }

    private static async Task<long> InsertLinkedLicenceAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long licenceListItemId,
        UpsertLinkedLicenceItem linkedLicence,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO licence_list_item_linked_licence
            (
                licence_list_item_id,
                licence_number,
                raw_scraped_licence_number,
                dms_permit_number,
                dms_path,
                dms_file_id,
                filename,
                licence_version_id,
                effective_date,
                expiry_date,
                issue_date,
                original_issue_date,
                issuer,
                nald_status,
                licence_type,
                region_id,
                condition_data,
                nald_revocation_date,
                nald_expiry_date,
                nald_orig_effective_date,
                nald_orig_signature_date,
                nald_signature_date,
                nald_effective_start_date,
                nald_effective_end_date,
                nald_issue_number,
                nald_increment_number,
                nald_update_reason,
                dms_file_id_status,
                dms_file_id_status_date_utc,
                licence_version_nald_status,
                source_data,
                is_because_of_aggregate
            )
            VALUES
            (
                @LicenceListItemId,
                @LicenceNumber,
                @RawScrapedLicenceNumber,
                @DmsPermitNumber,
                @DmsPath,
                @DmsFileId,
                @Filename,
                @LicenceVersionId,
                @EffectiveDate,
                @ExpiryDate,
                @IssueDate,
                @OriginalIssueDate,
                @Issuer,
                @NaldStatus,
                @LicenceType,
                @RegionId,
                CAST(@ConditionData AS jsonb),
                @NaldRevocationDate,
                @NaldExpiryDate,
                @NaldOrigEffectiveDate,
                @NaldOrigSignatureDate,
                @NaldSignatureDate,
                @NaldEffectiveStartDate,
                @NaldEffectiveEndDate,
                @NaldIssueNumber,
                @NaldIncrementNumber,
                @NaldUpdateReason,
              @DmsFileIdStatus,
             @DmsFileIdStatusDateUtc,
             @LicenceVersionNaldStatus,
               CAST(@SourceData AS jsonb),
             @IsBecauseOfAggregate
            )
            RETURNING linked_licence_id;
            """;

        var parameters = new
        {
            LicenceListItemId = licenceListItemId,
            linkedLicence.LicenceNumber,
            linkedLicence.RawScrapedLicenceNumber,
            linkedLicence.DmsPermitNumber,
            linkedLicence.DmsFileId,
            linkedLicence.Filename,
            linkedLicence.DmsPath,
            linkedLicence.LicenceVersionId,
            EffectiveDate = ToDateTime(linkedLicence.EffectiveDate),
            ExpiryDate = ToDateTime(linkedLicence.ExpiryDate),
            IssueDate = ToDateTime(linkedLicence.IssueDate),
            OriginalIssueDate = ToDateTime(linkedLicence.OriginalIssueDate),
            linkedLicence.Issuer,
            linkedLicence.NaldStatus,
            linkedLicence.LicenceType,
            linkedLicence.RegionId,
            ConditionData =
                NullIfWhiteSpace(linkedLicence.ConditionData),
            linkedLicence.NaldRevocationDate,
            linkedLicence.NaldExpiryDate,
            linkedLicence.NaldOrigEffectiveDate,
            linkedLicence.NaldOrigSignatureDate,
            linkedLicence.NaldSignatureDate,
            linkedLicence.NaldEffectiveStartDate,
            linkedLicence.NaldEffectiveEndDate,
            linkedLicence.NaldIssueNumber,
            linkedLicence.NaldIncrementNumber,
            linkedLicence.NaldUpdateReason,
            linkedLicence.DmsFileIdStatus,
            linkedLicence.DmsFileIdStatusDateUtc,
            linkedLicence.LicenceVersionNaldStatus,
            SourceData =
                NullIfWhiteSpace(linkedLicence.SourceData),
            linkedLicence.IsBecauseOfAggregate
        };

        return await connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task InsertLinkLocationsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long linkedLicenceId,
        IReadOnlyCollection<UpsertContainedInInformation> locations,
        CancellationToken cancellationToken)
    {
        var values = locations
            .Select(location => new
            {
                LinkedLicenceId = linkedLicenceId,
                location.Source,
                location.Direction,
                location.SectionName,
                location.LinkReason,
                location.LineNumber,
                location.PageNumber,
                location.AcinCode,
                location.SourceFields
            })
            .ToArray();

        if (values.Length == 0)
        {
            return;
        }

        const string sql =
            """
            INSERT INTO licence_list_item_link_location
            (
                linked_licence_id,
                source,
                direction,
                section_name,
                link_reason,
                line_number,
                page_number,
                acin_code,
                source_fields
            )
            VALUES
            (
                @LinkedLicenceId,
                @Source,
                @Direction,
                @SectionName,
                @LinkReason,
                @LineNumber,
                @PageNumber,
                @AcinCode,
                @SourceFields
            );
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                values,
                transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task ReplaceLicenceSetsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int processRunId,
        long licenceListItemId,
        IReadOnlyCollection<UpsertLicenceSetItem> licenceSets,
        CancellationToken cancellationToken)
    {
        const string deleteSql =
            """
            DELETE FROM licence_list_item_licence_set
            WHERE licence_list_item_id = @LicenceListItemId;
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                deleteSql,
                new
                {
                    LicenceListItemId = licenceListItemId
                },
                transaction,
                cancellationToken: cancellationToken));

        var distinctLicenceSets = licenceSets
            .Where(x =>
                !string.IsNullOrWhiteSpace(x.LicenceSetId))
            .GroupBy(
                x => x.LicenceSetId?.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .Where(x => x.Key != null)
            .Select(MergeLicenceSets!)
            .ToArray();

        foreach (var licenceSet in distinctLicenceSets)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var licenceSetRowId =
                await InsertLicenceSetAsync(
                    connection,
                    transaction,
                    processRunId,
                    licenceListItemId,
                    licenceSet,
                    cancellationToken);

            await InsertLicenceSetTypesAsync(
                connection,
                transaction,
                licenceSetRowId,
                [licenceSet.LicenceSetType!],
                cancellationToken);
            
            await InsertLicenceSetAggregateSetsAsync(
                connection,
                transaction,
                licenceSetRowId,
                licenceSet.AggregateSets ?? [],
                cancellationToken);
        }
    }
    private static UpsertLicenceSetItem MergeLicenceSets(
        IGrouping<string, UpsertLicenceSetItem> group)
    {
        return new UpsertLicenceSetItem
        {
            LicenceSetId = group.Key,
            ShortLicenceSetId = group
                .Select(x => x.ShortLicenceSetId)
                .FirstOrDefault(x =>
                    !string.IsNullOrWhiteSpace(x)),
            LicenceSetType = group
                .Select(x => x.LicenceSetType)
                .FirstOrDefault(x =>
                    !string.IsNullOrWhiteSpace(x)),
            AggregateSets = group
                .SelectMany(x => x.AggregateSets ?? [])
                .ToArray()
        };
    }
    
    
    private static async Task<long> InsertLicenceSetAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int processRunId,
        long licenceListItemId,
        UpsertLicenceSetItem licenceSet,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO licence_list_item_licence_set
            (
                process_run_id,
                licence_list_item_id,
                licence_set_id,
                short_licence_set_id,
                licence_set_type
            )
            VALUES
            (
                @ProcessRunId,
                @LicenceListItemId,
                @LicenceSetId,
                @ShortLicenceSetId,
                @LicenceSetType
            )
            RETURNING licence_list_item_licence_set_id;
            """;

        return await connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                sql,
                new
                {
                    ProcessRunId = processRunId,
                    LicenceListItemId = licenceListItemId,
                    licenceSet.LicenceSetId,
                    licenceSet.ShortLicenceSetId,
                    licenceSet.LicenceSetType
                },
                transaction,
                cancellationToken: cancellationToken));
    }
    
    private static async Task InsertLicenceSetAggregateSetsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long licenceSetRowId,
        IReadOnlyCollection<Aggregate> aggregates,
        CancellationToken cancellationToken)
    {
        if (aggregates.Count == 0)
        {
            return;
        }

        const string sql =
            """
            INSERT INTO licence_list_item_licence_set_aggregate_set
            (
                licence_list_item_licence_set_id,
                licence_list_item_licence_set_aggregate_set_id,
                data
            )
            VALUES
            (
                @LicenceListItemLicenceSetId,
                @LicenceListItemLicenceSetAggregateSetId,
                CAST(@Data AS jsonb)
            );
            """;

        foreach (var aggregate in aggregates)
        {
            var parameters = new
            {
                LicenceListItemLicenceSetId = licenceSetRowId,
                LicenceListItemLicenceSetAggregateSetId = aggregate.Id,
                Data = JsonSerializer.Serialize(aggregate, JsonHelper.GetSerializerOptions())
            };
            
            await connection.ExecuteAsync(
                new CommandDefinition(
                    sql,
                    parameters,
                    transaction,
                    cancellationToken: cancellationToken));
        }
    }

    private static async Task InsertLicenceSetTypesAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long licenceSetRowId,
        IReadOnlyCollection<string> licenceSetTypes,
        CancellationToken cancellationToken)
    {
        var values = licenceSetTypes
            .Distinct()
            .Select(type => new
            {
                LicenceListItemLicenceSetId = licenceSetRowId,
                LicenceSetType = type
            })
            .ToArray();

        if (values.Length == 0)
        {
            return;
        }

        const string sql =
            """
            INSERT INTO licence_list_item_licence_set_type
            (
                licence_list_item_licence_set_id,
                licence_set_type
            )
            VALUES
            (
                @LicenceListItemLicenceSetId,
                @LicenceSetType
            );
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                values,
                transaction,
                cancellationToken: cancellationToken));
    }
    
    private static async Task ReplaceVerificationsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int processRunId,
        long licenceListItemId,
        IReadOnlyCollection<LicenceSectionVerificationSummary> sections,
        CancellationToken cancellationToken)
    {
        const string deleteSql = """
                                 DELETE FROM licence_list_item_verification_section
                                 WHERE licence_list_item_id = @LicenceListItemId;
                                 """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                deleteSql,
                new
                {
                    LicenceListItemId = licenceListItemId
                },
                transaction,
                cancellationToken: cancellationToken));
        
        foreach (var section in sections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(section.LicenceSectionName))
            {
                continue;
            }

            var verificationSectionId =
                await UpsertVerificationSectionAsync(
                    connection,
                    transaction,
                    processRunId,
                    licenceListItemId,
                    section.LicenceSectionName,
                    cancellationToken);

            foreach (var item in section.LicenceSectionItems)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(item.LicenceSectionItemId))
                {
                    continue;
                }

                await UpsertVerificationItemAsync(
                    connection,
                    transaction,
                    verificationSectionId,
                    item,
                    cancellationToken);
            }
        }
    }
    private static Task<long> UpsertVerificationSectionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int processRunId,
        long licenceListItemId,
        string licenceSectionName,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO licence_list_item_verification_section
            (
                process_run_id,
                licence_list_item_id,
                licence_section_name
            )
            VALUES
            (
                @ProcessRunId,
                @LicenceListItemId,
                @LicenceSectionName
            )
            ON CONFLICT
            (
                licence_list_item_id,
                licence_section_name
            )
            DO UPDATE SET
                process_run_id = EXCLUDED.process_run_id
            RETURNING verification_section_id;
            """;

        return connection.ExecuteScalarAsync<long>(
            new CommandDefinition(
                sql,
                new
                {
                    ProcessRunId = processRunId,
                    LicenceListItemId = licenceListItemId,
                    LicenceSectionName =
                        licenceSectionName.Trim()
                },
                transaction,
                cancellationToken: cancellationToken));
    }
    
    private static Task UpsertVerificationItemAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long verificationSectionId,
        LicenceSectionItemSummary item,
        CancellationToken cancellationToken)
    {
        const string sql =
            """
            INSERT INTO licence_list_item_verification_item
            (
                verification_section_id,
                licence_section_item_id,
                verification_types,
                is_flagged,
                flag_reason,
             current_verification_type,
             verification_types_with_notes,
                display_value
            )
            VALUES
            (
                @VerificationSectionId,
                @LicenceSectionItemId,
                @VerificationTypes,
                @IsFlagged,
                @FlagReason,
             @CurrentVerificationType,
             @VerificationTypesWithNotes,
                @DisplayValue
            )
            ON CONFLICT
            (
                verification_section_id,
                licence_section_item_id
            )
            DO UPDATE SET
                verification_types =
                    EXCLUDED.verification_types,
                verification_types_with_notes =
                EXCLUDED.verification_types_with_notes,
                current_verification_type = 
                EXCLUDED.current_verification_type,
                is_flagged =
                    EXCLUDED.is_flagged,
                flag_reason =
                    EXCLUDED.flag_reason,
                display_value =
                    EXCLUDED.display_value;
            """;

        var verificationTypes =
            item.VerificationTypes
                .Where(x =>
                    !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToArray();

        var verificationTypesWithNotes =
            item.VerificationTypesWithNotes?
                .Where(x =>
                    !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(
                    StringComparer.OrdinalIgnoreCase)
                .ToArray() ?? [];
        
        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    VerificationSectionId =
                        verificationSectionId,

                    LicenceSectionItemId =
                        item.LicenceSectionItemId.Trim(),

                    VerificationTypes =
                        verificationTypes,

                    item.IsFlagged,

                    item.FlagReason,
                    
                    item.CurrentVerificationType,
                   
                    VerificationTypesWithNotes =
                        verificationTypesWithNotes,

                    item.DisplayValue
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static LicenceListItemSummary CreateSummary(
        UpsertLicenceListItem item)
    {
        var verificationSections = item
            .LicenceSectionVerifications
            .Where(x =>
                !string.IsNullOrWhiteSpace(
                    x.LicenceSectionName))
            .ToArray();

        var verificationItemsCount =
            verificationSections.Sum(
                section => section.LicenceSectionItems.Count(
                    itemSummary =>
                        !string.IsNullOrWhiteSpace(
                            itemSummary.LicenceSectionItemId)));

        var searchParts = new List<string?>
        {
            item.LicenceNumber,
        };
        
        searchParts.AddRange(
            item.LinkedLicences.SelectMany(linked => new[]
            {
                linked.LicenceNumber,
                linked.RawScrapedLicenceNumber,
            }));

        var searchText = string.Join(
            " ",
            searchParts
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim()));

        return new LicenceListItemSummary(
            PurposesCount: item.Purposes.Length,
            PointsCount: item.Points.Length,
            LinkedLicencesCount: item.LinkedLicences.Length,
            LicenceSetsCount: item.LicenceSets.Length,
            VerificationSectionsCount:
                verificationSections.Length,
            VerificationItemsCount:
                verificationItemsCount,
            HasVerifications:
                verificationItemsCount > 0,
            SearchText:
                searchText);
    }

    internal static void ValidateItem(
        UpsertLicenceListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.ProcessRunId <= 0)
        {
            throw new ArgumentException(
                "ProcessRunId must be greater than zero.",
                nameof(item));
        }

        // Most licences that were not scraped have no document, leaving the licence number as
        // the only thing that identifies the row.
        var wasNotRead = item.ScrapeStatus is ScrapeStatus.NotScraped or ScrapeStatus.NotFound;

        if (wasNotRead)
        {
            if (string.IsNullOrWhiteSpace(item.LicenceNumber))
            {
                throw new ArgumentException(
                    "LicenceNumber must not be empty when the licence was not scraped.",
                    nameof(item));
            }
        }
        else if (item.FileId == Guid.Empty)
        {
            throw new ArgumentException(
                "FileId must not be empty.",
                nameof(item));
        }

        if (!wasNotRead
            && string.IsNullOrWhiteSpace(item.Filename))
        {
            throw new ArgumentException(
                "Filename must not be empty.",
                nameof(item));
        }

        if (!string.IsNullOrWhiteSpace(item.SourceData))
        {
            try
            {
                using var document =
                    JsonDocument.Parse(item.SourceData);
            }
            catch (JsonException exception)
            {
                throw new ArgumentException(
                    "SourceData must contain valid JSON.",
                    nameof(item),
                    exception);
            }
        }
    }

    private static string? NullIfWhiteSpace(
        string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value;
    }

    private sealed record LicenceListItemSummary(
        int PurposesCount,
        int PointsCount,
        int LinkedLicencesCount,
        int LicenceSetsCount,
        int VerificationSectionsCount,
        int VerificationItemsCount,
        bool HasVerifications,
        string SearchText);
    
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