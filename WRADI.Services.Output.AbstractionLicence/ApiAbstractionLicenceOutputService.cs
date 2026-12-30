using System.Net;
using System.Text;
using System.Text.Json;
using WALE.ProcessFile.Core.Helpers;
using WALE.ProcessFile.Core.Models;
using WALE.ProcessFile.Database.PostgreSQL.Helpers;
using WRADI.Core.AbstractionLicence.Interfaces;
using WRADI.Core.AbstractionLicence.Models;

namespace WRADI.Services.Output.AbstractionLicence;

public class ApiAbstractionLicenceOutputService(HttpClient httpClient) : IAbstractionLicenceOutputService
{
    // Requests are rate limited, so work is sent in batches. The size cap keeps a batch well inside the
    // server's request limit, as a full batch of large licences would otherwise get a 413.
    private const int MaxBatchItems = 25;
    private const int MaxBatchCharacters = 4_000_000;
    private const int MaxConcurrentBatches = 8;

    public string? OutputFolder { get; set; }
    
    public async Task SaveLicenceSetsAsync(Dictionary<string, LicenceSet> licenceSets, Guid? fileId, int processRunId)
    {
        if (fileId == null)
        {
            return;
        }
        
        var path = "/Extractor/Licence/SaveLicenceSets";

        var json = JsonSerializer.Serialize(new
        {
            fileId,
            processRunId,
            licenceSets = JsonSerializer.Serialize(licenceSets, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public Task SaveLicenceSetAsync(LicenceSet licenceSet, int processRunId) =>
        SaveLicenceSetsAsync([licenceSet], processRunId);

    public async Task SaveLicenceSetsAsync(IReadOnlyList<LicenceSet> licenceSets, int processRunId)
    {
        const string path = "/Extractor/Licence/SaveLicenceSets";

        await Parallel.ForEachAsync(
            GetBatches(licenceSets.Select(WithLicenceReferencesOnly)),
            new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentBatches },
            async (batch, _) =>
            {
                // The endpoint takes a dictionary, but only reads its values
                var licenceSetsJson = $"{{{string.Join(',', batch.Select(item => $"\"{item.Index}\":{item.Json}"))}}}";

                var response = await PostAsync(path, new
                {
                    processRunId,
                    licenceSets = licenceSetsJson
                });

                response.EnsureSuccessStatusCode();
            });
    }

    /// <summary>
    /// A set is stored as references to its licences, which are saved separately, so their content isn't sent again.
    /// </summary>
    private static LicenceSet WithLicenceReferencesOnly(LicenceSet licenceSet) => new()
    {
        LicenceSetType = licenceSet.LicenceSetType,
        AggregateSets = licenceSet.AggregateSets,
        Licences = licenceSet.Licences
            .Select(licence => new Licence
            {
                LicenceNumber = licence.LicenceNumber,
                LicenceVersion = licence.LicenceVersion,
                NoneSchemaData = licence.NoneSchemaData
                    .Where(kvp => kvp.Key == "licenceId")
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
            })
            .ToArray()
    };

    /// <summary>
    /// Serialises as it is enumerated, so only the batches in flight are held in memory.
    /// </summary>
    private static IEnumerable<List<(int Index, string Json)>> GetBatches<T>(IEnumerable<T> items)
    {
        var batch = new List<(int Index, string Json)>();
        var batchCharacters = 0;
        var index = 0;

        foreach (var item in items)
        {
            var json = JsonSerializer.Serialize(item, JsonHelper.GetSerializerOptions());

            if (batch.Count == MaxBatchItems
                || (batch.Count > 0 && batchCharacters + json.Length > MaxBatchCharacters))
            {
                yield return batch;

                batch = [];
                batchCharacters = 0;
            }

            batch.Add((index++, json));
            batchCharacters += json.Length;
        }

        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    private Task<HttpResponseMessage> PostAsync(string path, object request)
    {
        var json = JsonSerializer.Serialize(request, JsonHelper.GetSerializerOptions());
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");

        return HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
    }

    public async Task ReplaceLicenceSetsAsync(
        LicenceSet licenceSet,
        IReadOnlyCollection<string> replacedLicenceSetIds,
        int processRunId)
    {
        const string path = "/Extractor/Licence/ReplaceLicenceSets";

        var json = JsonSerializer.Serialize(new
        {
            processRunId,
            replacedLicenceSetIds,
            licenceSet = JsonSerializer.Serialize(licenceSet, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());

        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
    }

    public async Task<int> SaveLicenceAsync(Licence licence, int processRunId)
    {
        var path = "/Extractor/Licence/Save";

        var json = JsonSerializer.Serialize(new
        {
            fileId = licence.DmsFileId,
            processRunId,
            licence = JsonSerializer.Serialize(licence, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();
        
        var content = await response.Content.ReadAsStringAsync();
        return int.Parse(content);
    }

    public async Task<IReadOnlyList<int>> SaveLicencesAsync(IReadOnlyList<Licence> licences, int processRunId)
    {
        const string path = "/Extractor/Licence/SaveLicences";
        var licenceIds = new int[licences.Count];

        await Parallel.ForEachAsync(
            GetBatches(licences),
            new ParallelOptions { MaxDegreeOfParallelism = MaxConcurrentBatches },
            async (batch, _) =>
            {
                var response = await PostAsync(path, new
                {
                    processRunId,
                    licences = batch.Select(item => item.Json)
                });

                // An API deployed before this endpoint existed
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    foreach (var (index, _) in batch)
                    {
                        licenceIds[index] = await SaveLicenceAsync(licences[index], processRunId);
                    }

                    return;
                }

                response.EnsureSuccessStatusCode();

                var batchIds = JsonSerializer.Deserialize<int[]>(await response.Content.ReadAsStringAsync())!;

                if (batchIds.Length != batch.Count)
                {
                    throw new InvalidOperationException(
                        $"Saved {batch.Count} licences but got {batchIds.Length} ids back");
                }

                for (var idx = 0; idx < batch.Count; idx++)
                {
                    licenceIds[batch[idx].Index] = batchIds[idx];
                }
            });

        return licenceIds;
    }

    public async Task UpdateLicenceAsync(Licence licence, int licenceId, int processRunId)
    {
        var path = "/Extractor/Licence/Update";

        var json = JsonSerializer.Serialize(new
        {
            licenceId,
            processRunId,
            licence = JsonSerializer.Serialize(licence, JsonHelper.GetSerializerOptions())
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        
        response.EnsureSuccessStatusCode();
    }
    
    public Task SaveListDataAsync(List<OutputListDataItem> listData, int processRunId)
    {
        throw new NotImplementedException();
    }

    public async Task FinishProcessRunAsync(ProcessRun processRun)
    {
        var path = "/Extractor/ProcessRun/Finish";

        var json = JsonSerializer.Serialize(new
        {
            processRun.ProcessRunId
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        processRun.EndDateTimeUtc = DateTime.Parse(content);
    }

    public async Task UpdateProcessRunByLicenceNumbersAsync(int processRunId, string[] licenceNumbers)
    {
        var path =
            $"/BFF/ProcessRuns/UpdateProcessRunByLicenceNumbers/{processRunId}";

        var json = JsonSerializer.Serialize(
            licenceNumbers,
            JsonHelper.GetSerializerOptions());

        using var httpContent = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await HttpHelper.RateLimiter.Enqueue(
            () => httpClient.PostAsync(
                new Uri(httpClient.BaseAddress!, path),
                httpContent));

        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateLicenceListProcessRunAsync(int processRunId)
    {
        var path = $"/BFF/ProcessRuns/UpdateLicenceListProcessRun/{processRunId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        response.EnsureSuccessStatusCode();
    }

    public async Task<List<DocumentNaldPurposeMap>> GetDocumentNaldPurposeMapAsync()
    {
        var path = "/Extractor/NaldData/GetDocumentNaldPurposeMap";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        
        var content = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<List<DocumentNaldPurposeMap>>(
            content,
            JsonHelper.GetSerializerOptions())!;
    }

    public async Task AddDocumentNaldPurposeMapAsync(
        string documentDescription,
        NaldPurposeData naldPurpose,
        string matchType)
    {
        var path = "/Extractor/NaldData/AddDocumentNaldPurposeMap";

        var json = JsonSerializer.Serialize(
            new
            {
                DocumentDescription = documentDescription,
                NaldPurpose = naldPurpose,
                MatchType = matchType
            },
            JsonHelper.GetSerializerOptions());

        using var httpContent = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await HttpHelper.RateLimiter.Enqueue(
            () => httpClient.PostAsync(
                new Uri(httpClient.BaseAddress!, path),
                httpContent));

        response.EnsureSuccessStatusCode();
    }

    public async Task AddDocumentNaldPurposeMatchAsync(
        string licNo,
        string documentDescription,
        NaldPurposeData naldPurpose,
        string matchType)
    {
        var path = "/Extractor/NaldData/AddDocumentNaldPurposeMatch";

        var json = JsonSerializer.Serialize(
            new
            {
                LicNo = licNo,
                DocumentDescription = documentDescription,
                NaldPurpose = naldPurpose,
                MatchType = matchType
            },
            JsonHelper.GetSerializerOptions());

        using var httpContent = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await HttpHelper.RateLimiter.Enqueue(
            () => httpClient.PostAsync(
                new Uri(httpClient.BaseAddress!, path),
                httpContent));

        response.EnsureSuccessStatusCode();
    }

    public async Task<Dictionary<Guid, string>> GetThumbnailPathsAsync(int processRunId)
    {
        var path = "/Extractor/Images/GeneratePresignedUrls";
        var fileIds = await GetFileIdsAsync(processRunId);

        ConsoleHelper.WriteLine($"{fileIds.Count} need setting");

        var requestBodyJson = JsonSerializer.Serialize(new
        {
            fileIds,
            templateUrl = "thumbnail_{0}.jpg"
        }, JsonHelper.GetSerializerOptions());
        
        var httpContent = new StringContent(requestBodyJson, Encoding.UTF8, "application/json");
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.PostAsync(new Uri(httpClient.BaseAddress!, path), httpContent));
        
        var responseContent = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<Dictionary<Guid, string>>(responseContent)!;
    }

    public async Task<List<Licence>> GetLicencesAsync(int processRunId, int skip, int take)
    {
        var path = $"/Extractor/Licence/GetAll?processRunId={processRunId}&skip={skip}&take={take}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        var content = await response.Content.ReadAsStringAsync();

        if (string.IsNullOrEmpty(content))
        {
            throw new NullReferenceException("Get all licences returned null");
        }

        return JsonSerializer.Deserialize<List<Licence>>(content, JsonHelper.GetSerializerOptions())!;
    }

    public Task<List<Licence>> GetLicencesSearchAsync(int processRunId, ProcessRunQuery processRunQuery)
    {
        throw new NotImplementedException();
    }
    
    public Task<Dictionary<string, LicenceSet>> GetLicenceSetsAsync(
        int processRunId,
        List<Licence> licences)
    {
        throw new NotImplementedException();
    }

    public async Task<Dictionary<string, LicenceSet>> GetProcessRunLicenceSetsAsync(
        int processRunId)
    {
        var path = $"/BFF/ProcessRuns/GetProcessRunLicenceSets?processRunId={processRunId}";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        var licenceSets = JsonSerializer.Deserialize<Dictionary<string, LicenceSet>>(content, JsonHelper.GetSerializerOptions());
        
        if (licenceSets == null)
        {
            throw new FileNotFoundException("Could not load licenceSets");
        }
        
        return licenceSets;
    }

    public Task<List<LicenceSet>> GetLicenceSetsAsync(int licenceId)
    {
        throw new NotImplementedException();
    }
    
    public Task<List<LicenceSet>> GetLicenceSetsAsync(Guid fileId)
    {
        throw new NotImplementedException();
    }

    public async Task<Licence?> GetLicenceAsync(int licenceId, bool applyVerifications = false)
    {
        var path = $"/Extractor/Licence/GetByLicenceId?licenceId={licenceId}&applyVerifications={applyVerifications}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        var content = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();

        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        return JsonSerializer.Deserialize<Licence>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<Licence?> GetLicenceAsync(Guid fileId, int processRunId, bool applyVerifications = false)
    {
        var path = $"/Extractor/Licence/GetByFileId?fileId={fileId}&processRunId={processRunId}&applyVerifications={applyVerifications}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        var content = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();

        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        return JsonSerializer.Deserialize<Licence>(content, JsonHelper.GetSerializerOptions())!;
    }

    public async Task<Licence?> GetLicenceAsync(string licenceNumber, int processRunId, bool applyVerifications = false)
    {
        var path = $"/Extractor/Licence/GetByLicenceNumber?licenceNumber={licenceNumber}&processRunId={processRunId}&applyVerifications={applyVerifications}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        var content = await response.Content.ReadAsStringAsync();

        response.EnsureSuccessStatusCode();

        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        return JsonSerializer.Deserialize<Licence>(content, JsonHelper.GetSerializerOptions())!;
    }

    public Task<LinkedLicence[]?> GetLinkedLicencesAsync(string permitNumber)
    {
        throw new NotImplementedException();
    }

    public async Task<IEnumerable<LicenceSectionVerification>> GetLicenceSectionVerificationsAsync(Guid licenceFileId, string sourceLicenceNumber)
    {
        var path = $"/BFF/FileData/LicenceSectionVerifications?licenceFileId={licenceFileId}&sourceLicenceNumber={Uri.EscapeDataString(sourceLicenceNumber)}";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        var licenceSectionVerifications = JsonSerializer.Deserialize<IEnumerable<LicenceSectionVerification>>(content, JsonHelper.GetSerializerOptions());
        
        if (licenceSectionVerifications == null)
        {
            throw new FileNotFoundException("Could not load licenceSectionVerifications");
        }
        
        return licenceSectionVerifications;
    }

    public async Task<IEnumerable<LicenceSectionVerification>> GetAllVerificationsAsync(int maxProcessRunId)
    {
        var path = $"/BFF/FileData/GetLatestLicenceSectionVerifications";
        
        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(new Uri(httpClient.BaseAddress!, path)));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();

        var licenceSectionVerifications = JsonSerializer.Deserialize<IEnumerable<LicenceSectionVerification>>(content, JsonHelper.GetSerializerOptions());
        
        if (licenceSectionVerifications == null)
        {
            throw new FileNotFoundException("Could not load licenceSectionVerifications");
        }
        
        return licenceSectionVerifications;
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetExportVerificationsAsync(int skip, int take)
    {
        throw new NotImplementedException();
    }

    public Task<VerificationBackupVersion> GetCurrentVerificationsBackupVersionAsync()
    {
        throw new NotImplementedException();
    }

    public Task<int> GetCurrentVerificationsCountAsync()
    {
        throw new NotImplementedException();
    }

    public Task<int> GetCurrentBackupVerificationsCountAsync()
    {
        throw new NotImplementedException();
    }

    public Task<IEnumerable<LicenceSectionVerification>> GetVerificationsBackupVersionAsync(int versionNumber)
    {
        throw new NotImplementedException();
    }

    public Task<int> CreateVerificationsBackupVersionAsync(IEnumerable<LicenceSectionVerification> verifications)
    {
        throw new NotImplementedException();
    }

    public Task<bool> ImportVerificationsAsync(IEnumerable<LicenceSectionVerification> verifications)
    {
        throw new NotImplementedException();
    }

    public
        Task<Dictionary<string, LicenceVerificationLookups>> GetVerificationLookupsBySectionNameAsync(int maxProcessRunId)
    {
        throw new NotImplementedException();
    }

    public Task<int> SaveLicenceSectionVerificationAsync(LicenceSectionVerification verification)
    {
        throw new NotImplementedException();
    }

    public Task<int> DeleteLicenceSectionVerificationAsync(int licenceSectionVerificationId)
    {
        throw new NotImplementedException();
    }

    public Task<int> DeleteLicenceSectionVerificationsAsync(IEnumerable<int> licenceSectionVerificationIds)
    {
        throw new NotImplementedException();
    }

    public async Task<int> GetTotalLicenceCountAsync(int processRunId, ProcessRunQuery processRunQuery)
    {
        var path = $"/BFF/ProcessRuns/GetTotalLicenceCount?processRunId={processRunId}";

        var response = await HttpHelper.RateLimiter.Enqueue(() =>
            httpClient.GetAsync(path));
        var content = await response.Content.ReadAsStringAsync();
            
        if (string.IsNullOrEmpty(content))
        {
            throw new NullReferenceException("Total licence count returned null");
        }

        return JsonSerializer.Deserialize<int>(content, JsonHelper.GetSerializerOptions())!;
    }

    public Task<List<string>> GetDistinctIssuersAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public Task<List<int>> GetDistinctRegionIdsAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public Task<List<string>> GetDistinctIssueDatesAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public Task<Dictionary<Guid, List<LicenceFileMapEntry>>> GetLicenceFileIdsAsync(int processRunId)
    {
        throw new NotImplementedException();
    }

    public Task<Dictionary<int, string>> GetLicenceNumberFlagReasonsAsync(int processRunId)
    {
        throw new NotImplementedException();
    }
    
    private async Task<List<Guid>> GetFileIdsAsync(int processRunId)
    {
        var fileIds = new List<Guid>();
        var loopLicences = new List<Licence>();
        
        const int licencesToTake = 10;
        var first = true;
        var loopIdx = 0;
        
        while (first || loopLicences.Count == licencesToTake)
        {
            first = false;
            var startAt = loopIdx++ * licencesToTake;
            
            loopLicences = await GetLicencesAsync(processRunId, startAt, licencesToTake);
            var loopFileIds = loopLicences
                .Select(l => l.DmsFileId)
                .Where(fid => fid != null)
                .Select(fid => fid!.Value);
            
            fileIds.AddRange(loopFileIds);
        }
        
        var uniqueFileIds = fileIds
            .Distinct()
            .ToList();

        return uniqueFileIds;
    }
}