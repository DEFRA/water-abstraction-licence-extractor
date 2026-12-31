using System.Linq;
using System.Text;
using Dapper;

namespace WALE.ProcessFile.Database.PostgreSQL.Helpers;

public static class ReadSqlHelper
{
    private static readonly string[] VerificationSections = ["Linked Licences", "Aggregates", "Definition of Year"];

    public static void AddSearchTermFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return;
        }

        sql.AppendLine(
            """
              AND search_text ILIKE '%' || @SearchTerm || '%'
            """);

        parameters.Add(
            "SearchTerm",
            searchTerm.Trim());
    }
    
    public static void AddStringFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string columnName,
        string parameterName,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        sql.AppendLine(
            $"  AND {columnName} = @{parameterName}");

        parameters.Add(
            parameterName,
            value.Trim());
    }
    
    public static void AddBooleanFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string columnName,
        string parameterName,
        bool? value)
    {
        if (!value.HasValue)
        {
            return;
        }

        sql.AppendLine(
            $"  AND {columnName} = @{parameterName}");

        parameters.Add(
            parameterName,
            value.Value);
    }
    
    public static void AddIntFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string columnName,
        string parameterName,
        int? value)
    {
        if (!value.HasValue)
        {
            return;
        }

        sql.AppendLine(
            $"  AND {columnName} = @{parameterName}");

        parameters.Add(
            parameterName,
            value.Value);
    }

    public static void AddCountEmptyFilter(
        StringBuilder sql,
        bool? empty,
        string countColumn)
    {
        if (!empty.HasValue)
        {
            return;
        }

        sql.AppendLine(
            empty.Value
                ? $"  AND {countColumn} = 0"
                : $"  AND {countColumn} > 0");
    }
    
    public static void AddAggregatesFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? aggregatesState)
    {
        if (string.IsNullOrEmpty(aggregatesState))
        {
            return;
        }
        
        var parts = aggregatesState.Split('_');
        var docAggregatesText = parts[0];
        var docAggregatesTextIsNull = docAggregatesText.Equals("null", StringComparison.OrdinalIgnoreCase);
        
        if (!docAggregatesTextIsNull)
        {
            var docAggregates = bool.Parse(docAggregatesText);
            var docAggregatesEmpty = !docAggregates;
            
            AddCountEmptyFilter(sql, docAggregatesEmpty, "aggregates_count");
        }

        var naldAggregatesText = parts[1];
        var naldAggregatesTextIsNull = naldAggregatesText.Equals("null", StringComparison.OrdinalIgnoreCase);

        if (!naldAggregatesTextIsNull)
        {
            var naldAggregates = bool.Parse(naldAggregatesText);

            sql.AppendLine(
                """
                  AND nald_aggregate = @NaldAggregate
                """);

            parameters.Add("NaldAggregate", naldAggregates);
        }
    }

    public static void AddAggregatePrimaryTypeFilter(
        StringBuilder sql,
        string? primaryTypeFilter)
    {
        switch (primaryTypeFilter)
        {
            case "InLicence":
                sql.AppendLine("  AND has_in_licence_aggregate AND NOT has_licence_to_licence_aggregate");
                break;
            case "LicenceToLicence":
                sql.AppendLine("  AND has_licence_to_licence_aggregate AND NOT has_in_licence_aggregate");
                break;
            case "Both":
                sql.AppendLine("  AND has_in_licence_aggregate AND has_licence_to_licence_aggregate");
                break;
        }
    }
    
    public static void AddIssueYearFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? issueYear)
    {
        if (!short.TryParse(issueYear, out var year))
        {
            return;
        }

        sql.AppendLine(
            """
              AND issue_year = @IssueYear
            """);

        parameters.Add("IssueYear", year);
    }
    
    public static void AddLinkedLicencesTypeFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? linkedLicencesType)
    {
        if (string.IsNullOrWhiteSpace(linkedLicencesType))
        {
            return;
        }
        
        
        const string naldStatusPrefix = "naldstatus";

        if (linkedLicencesType.StartsWith(
                naldStatusPrefix,
                StringComparison.OrdinalIgnoreCase))
        {
            var naldStatus = linkedLicencesType[naldStatusPrefix.Length..].Trim();

            if (string.IsNullOrWhiteSpace(naldStatus))
            {
                return;
            }

            parameters.Add(
                "NaldStatus",
                naldStatus);

            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                      AND lower(linked_licence.nald_status) =
                          lower(@NaldStatus)
                )
                """);

            return;
        }
        
        if (string.Equals(
                linkedLicencesType,
                "HasRecords",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                   
                )
                """);

            return;
        }
        
        if (string.Equals(
                linkedLicencesType,
                "NoDocument",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM licence_list_item licence
                          WHERE licence.licence_number = linked_licence.licence_number
                            AND licence.process_run_id = @ProcessRunId
                            AND licence.file_id IS NOT NULL
                            AND licence.scrape_status = 'Ok'
                      )
                )
                """);

            return;
        }

        if (string.Equals(
                linkedLicencesType,
                "NoRecords",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                """
                AND NOT EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                   
                )
                """);

            return;
        }

        if (string.Equals(
                linkedLicencesType,
                "ImplicitBackLink",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    INNER JOIN licence_list_item_link_location link_location
                        ON link_location.linked_licence_id =
                           linked_licence.linked_licence_id
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                    GROUP BY linked_licence.linked_licence_id
                    HAVING COUNT(*) = 1
                       AND COUNT(*) FILTER (
                           WHERE link_location.direction = 'Incoming'
                       ) = 1
                )
                """);

            return;
        }

        if (string.Equals(
                linkedLicencesType,
                "NaldOnly",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM licence_list_item_linked_licence linked_licence
                    INNER JOIN licence_list_item_link_location link_location
                        ON link_location.linked_licence_id =
                           linked_licence.linked_licence_id
                    WHERE linked_licence.licence_list_item_id =
                          licence_list_item.licence_list_item_id
                    GROUP BY linked_licence.linked_licence_id
                    HAVING COUNT(*) = COUNT(*) FILTER (
                        WHERE link_location.source = 'Nald'
                    )
                )
                """);

            return;
        }

        parameters.Add(
            "LinkedLicencesType",
            linkedLicencesType.Trim());

        sql.AppendLine(
            """
            AND EXISTS
            (
                SELECT 1
                FROM licence_list_item_linked_licence linked_licence
                INNER JOIN licence_list_item_link_location link_location
                    ON link_location.linked_licence_id =
                       linked_licence.linked_licence_id
                WHERE linked_licence.licence_list_item_id =
                      licence_list_item.licence_list_item_id
                  AND link_location.direction = 'Outgoing'
                  AND link_location.section_name =
                      @LinkedLicencesType
            )
            """);
    }
    
    public static void AddLicenceSetFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? shortLicenceSetId)
    {
        if (string.IsNullOrWhiteSpace(shortLicenceSetId))
        {
            return;
        }

        sql.AppendLine(
            """
              AND EXISTS (
                  SELECT 1
                  FROM licence_list_item_licence_set licence_set
                  WHERE licence_set.process_run_id =
                        licence_list_item.process_run_id
                    AND licence_set.licence_list_item_id =
                        licence_list_item.licence_list_item_id
                    AND licence_set.short_licence_set_id =
                        @ShortLicenceSetId
              )
            """);

        parameters.Add(
            "ShortLicenceSetId",
            shortLicenceSetId.Trim());
    }
    
    public static void AddVerificationTypeFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string? verificationType,
        string[]? verificationSections = null)
    {
        if (string.IsNullOrWhiteSpace(verificationType))
        {
            return;
        }

        var filteredVerificationSections = verificationSections?
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var sectionClause = string.Empty;

        if (filteredVerificationSections is { Length: > 0 })
        {
            sectionClause = "AND section.licence_section_name = ANY(@VerificationSections)";

            parameters.Add(
                "VerificationSections",
                filteredVerificationSections);
        }

        if (verificationType.Equals(
                "Flagged",
                StringComparison.OrdinalIgnoreCase))
        {
            var emptyFlagSections = VerificationSections
                .Where(x => filteredVerificationSections is not { Length: > 0 }
                            || filteredVerificationSections.Contains(x, StringComparer.OrdinalIgnoreCase))
                .ToArray();

            var emptySectionClause = string.Empty;

            if (emptyFlagSections.Length > 0)
            {
                emptySectionClause =
                    """
                    OR EXISTS (
                        SELECT 1
                        FROM unnest(@EmptyFlagSections) AS known_section(section_name)
                        WHERE licence_list_item.scrape_status = 'Ok'
                          AND NOT EXISTS (
                            SELECT 1
                            FROM licence_list_item_verification_section section
                            INNER JOIN licence_list_item_verification_item item
                                ON item.verification_section_id =
                                   section.verification_section_id
                            WHERE section.licence_list_item_id =
                                  licence_list_item.licence_list_item_id
                              AND section.licence_section_name =
                                  known_section.section_name
                        )
                    )
                    """;

                parameters.Add(
                    "EmptyFlagSections",
                    emptyFlagSections);
            }

            sql.AppendLine(
                $"""
                  AND (
                      EXISTS (
                          SELECT 1
                          FROM licence_list_item_verification_section section
                          INNER JOIN licence_list_item_verification_item item
                              ON item.verification_section_id =
                                 section.verification_section_id
                          WHERE section.licence_list_item_id =
                                licence_list_item.licence_list_item_id
                            AND item.is_flagged = true
                            {sectionClause}
                      )
                      {emptySectionClause}
                  )
                """);

            return;
        }
        
        if (verificationType.Equals(
                "NoVerifications",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                $"""
                  AND NOT EXISTS (
                      SELECT 1
                      FROM licence_list_item_verification_section section
                      INNER JOIN licence_list_item_verification_item item
                          ON item.verification_section_id =
                             section.verification_section_id
                      WHERE section.licence_list_item_id =
                            licence_list_item.licence_list_item_id
                        AND cardinality(item.verification_types) > 0
                        {sectionClause}
                  )
                """);

            return;
        }

        if (verificationType.Equals(
                "AllVerifications",
                StringComparison.OrdinalIgnoreCase))
        {
            sql.AppendLine(
                $"""
                  AND EXISTS (
                      SELECT 1
                      FROM licence_list_item_verification_section section
                      INNER JOIN licence_list_item_verification_item item
                          ON item.verification_section_id =
                             section.verification_section_id
                      WHERE section.licence_list_item_id =
                            licence_list_item.licence_list_item_id
                        AND cardinality(item.verification_types) > 0
                        {sectionClause}
                  )
                """);

            return;
        }

        sql.AppendLine(
            $"""
              AND EXISTS (
                  SELECT 1
                  FROM licence_list_item_verification_section section
                  INNER JOIN licence_list_item_verification_item item
                      ON item.verification_section_id =
                         section.verification_section_id
                  WHERE section.licence_list_item_id =
                        licence_list_item.licence_list_item_id
                    AND lower(item.current_verification_type) = lower(@VerificationType)
                    {sectionClause}
              )
            """);

        parameters.Add(
            "VerificationType",
            verificationType.Trim());
    }
    
    public static void AddLicenceNumbersFilter(
        StringBuilder sql,
        DynamicParameters parameters,
        string[]? licenceNumbers)
    {
        var filteredLicenceNumbers = licenceNumbers?
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (filteredLicenceNumbers is not { Length: > 0 })
        {
            return;
        }

        sql.AppendLine(
            """
              AND lower(licence_number) = ANY(@LicenceNumbers)
            """);

        parameters.Add(
            "LicenceNumbers",
            filteredLicenceNumbers
                .Select(x => x.ToLowerInvariant())
                .ToArray());
    }

    private const string LatestVerificationDateTimeUtc =
        """
        (SELECT max(v.created_date_time_utc)
           FROM licence_section_verification v
          WHERE v.licence_file_id = licence_list_item.file_id
            AND v.source_licence_number = licence_list_item.licence_number
            AND v.process_run_id <= licence_list_item.process_run_id
            AND v.deleted_date_time_utc IS NULL)
        """;

    public static void AddOrdering(
        StringBuilder sql,
        string? sortField,
        bool sortAscending)
    {
        var normalisedSortField = sortField?.Trim().ToLowerInvariant();

        var column = normalisedSortField switch
        {
            "filename" => "filename",
            "licencenumber" => "licence_number",
            "licenceholder" => "licence_holder",
            "limitscount" => "limits_count",
            "aggregatescount" => "aggregates_count",
            "ocr" => "ocr",
            "issuedate" => "issue_date",
            "issueyear" => "issue_year",
            "issuer" => "issuer",
            "regionid" => "region_id",
            "meansfound" => "means_found",
            "status" => "status",
            "purposescount" => "purposes_count",
            "pointscount" => "points_count",
            "linkedlicencescount" => "linked_licences_count",
            "licencesetscount" => "licence_sets_count",
            "verificationsectionscount" =>
                "verification_sections_count",
            "verificationitemscount" =>
                "verification_items_count",
            "latestlicencesectionverifications" =>
                LatestVerificationDateTimeUtc,
            _ => "licence_number"
        };

        var direction = sortAscending
            ? "ASC"
            : "DESC";

        // Unverified licences sort as the oldest: first ascending, last descending.
        if (normalisedSortField == "latestlicencesectionverifications")
        {
            direction += sortAscending
                ? " NULLS FIRST"
                : " NULLS LAST";
        }

        sql.AppendLine(
            $"""
             ORDER BY {column} {direction},
                      licence_number ASC
             """);
    }
}