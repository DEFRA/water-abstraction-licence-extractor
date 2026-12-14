using WALE.ProcessFile.Core.Enums;
using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Core.Models;

namespace WALE.ProcessFile.Services.Services;

/// Serves a file from a local folder, fetching it from <paramref name="remote"/> and keeping it
/// when the folder does not hold it yet. Listings are the union of both sides, so a caller that
/// enumerates and then reads sees everything available rather than only what it has already
/// fetched - a folder scan on a machine that has never run before would otherwise find nothing.
/// <paramref name="remotePrefix"/> is applied to the remote key only - the local folder keeps its
/// own flat layout - so a store shared with other things can keep these under one prefix.
public class LocalFirstFileService(string folderPath, IFileService remote, string remotePrefix = "")
    : IFileService
{
    private readonly LocalFileService _local = new(folderPath);

    public string IngressFolderPath { get; set; } = folderPath;

    public string AssetsFolderPath { get; set; } = folderPath;

    public async Task<List<string>> GetAllFilesAsync()
    {
        return await MergeWithRemoteAsync(
            await _local.GetAllFilesAsync(),
            () => remote.GetFileNamesWithPrefixAsync(remotePrefix, StorageFolder.Ingress));
    }

    public Task<List<FileMetadata>> GetAllFilesWithMetadataAsync(string startAfter, int take) =>
        _local.GetAllFilesWithMetadataAsync(startAfter, take);

    public async Task<List<string>> GetFileNamesWithPrefixAsync(string prefix, StorageFolder folder)
    {
        return await MergeWithRemoteAsync(
            await _local.GetFileNamesWithPrefixAsync(prefix, folder),
            () => remote.GetFileNamesWithPrefixAsync(RemoteKey(prefix), folder));
    }

    public async Task<Stream?> GetFileAsStreamAsync(string filename, bool readIntoMemory)
    {
        await EnsureLocalCopyAsync(filename);
        return await _local.GetFileAsStreamAsync(filename, readIntoMemory);
    }

    public async Task<byte[]> GetFileAsBytesAsync(string filename, int chunkIndex, int chunkSize)
    {
        await EnsureLocalCopyAsync(filename);
        return await _local.GetFileAsBytesAsync(filename, chunkIndex, chunkSize);
    }

    public Task UploadFileAsStreamAsync(string filename, Stream stream, string contentType, StorageFolder folder) =>
        _local.UploadFileAsStreamAsync(filename, stream, contentType, folder);

    public Task<string?> UploadFileChunkAsync(
        string filename,
        Stream stream,
        int chunkIndex,
        int totalChunks,
        string? uploadId = null) =>
        _local.UploadFileChunkAsync(filename, stream, chunkIndex, totalChunks, uploadId);

    public Task DeleteAsync(string filename) => _local.DeleteAsync(filename);

    public async Task<bool> ExistsAsync(string filename, StorageFolder folder)
    {
        return File.Exists(LocalPath(filename))
               || await remote.ExistsAsync(RemoteKey(filename), folder);
    }

    public Task RenameAsync(string originalFilename, string newFilename) =>
        _local.RenameAsync(originalFilename, newFilename);

    public Task CopyAsync(string filename, string destinationBucketName) =>
        _local.CopyAsync(filename, destinationBucketName);

    public Task<string> GetPresignedUrlAsync(string filename, StorageFolder folder) =>
        _local.GetPresignedUrlAsync(filename, folder);

    public string GetHttpsUrl(string filename, StorageFolder folder) =>
        _local.GetHttpsUrl(filename, folder);

    // LocalFileService joins its folder and filename without a separator, so the folder has to
    // carry its own trailing slash. Matching that here keeps the two pointed at the same file.
    private string LocalPath(string filename) => $"{IngressFolderPath}{filename}";

    private string RemoteKey(string filename) => $"{remotePrefix}{filename}";

    // The remote answers with its own keys, so the prefix comes back off before the two sides are
    // compared - a caller asked about names in the local folder's terms and gets them back that way.
    private async Task<List<string>> MergeWithRemoteAsync(
        List<string> local,
        Func<Task<List<string>>> listRemote)
    {
        List<string> remoteKeys;

        try
        {
            remoteKeys = await listRemote();
        }
        catch (Exception)
        {
            // An unreachable remote leaves the local folder as the answer rather than failing a
            // listing outright: a populated machine can still work offline.
            return local;
        }

        var names = new HashSet<string>(local, StringComparer.Ordinal);

        foreach (var key in remoteKeys)
        {
            var name = key.StartsWith(remotePrefix, StringComparison.Ordinal)
                ? key[remotePrefix.Length..]
                : key;

            if (name.Length > 0)
            {
                names.Add(name);
            }
        }

        return names.ToList();
    }

    private async Task EnsureLocalCopyAsync(string filename)
    {
        var path = LocalPath(filename);

        if (File.Exists(path))
        {
            return;
        }

        await using var source = await remote.GetFileAsStreamAsync(
            RemoteKey(filename),
            readIntoMemory: false);

        if (source == null)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? IngressFolderPath);

        // Written alongside and moved into place, so a run interrupted mid-download cannot leave a
        // truncated file that later runs then treat as the fixture.
        var partial = $"{path}.{Guid.NewGuid():N}.partial";

        try
        {
            await using (var destination = new FileStream(
                             partial,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None))
            {
                await source.CopyToAsync(destination);
            }

            File.Move(partial, path, overwrite: false);
        }
        catch (IOException)
        {
            // Another run fetched the same file first, which is the outcome either way.
            if (!File.Exists(path))
            {
                throw;
            }
        }
        finally
        {
            if (File.Exists(partial))
            {
                File.Delete(partial);
            }
        }
    }
}
