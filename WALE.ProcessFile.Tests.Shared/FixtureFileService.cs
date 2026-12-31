using WALE.ProcessFile.Core.Interfaces;
using WALE.ProcessFile.Services.AwsS3;

namespace WALE.ProcessFile.Tests.Shared;

/// The fixture PDFs are not in the repository, so a checkout alone cannot run the integration
/// tests. This serves whatever is in the local folder and fetches the rest from the store, which
/// needs credentials only until the folder has caught up.
public static class FixtureFileService
{
    public static IFileService For(string pdfFolder, FixtureStore store)
    {
        return new LocalFirstFileService(pdfFolder, Raw(store), store.Prefix);
    }

    /// The store alone, no local folder in front. A check that an upload happened has to ask the
    /// store: through the local-first service it would find the file on the machine that forgot.
    public static IFileService Raw(FixtureStore store)
    {
        return new AwsS3FileService(
            store.Region,
            store.Bucket,
            store.Bucket,
            store.Bucket,
            store.AccessKey,
            store.SecretKey,
            store.SessionToken);
    }

    /// A test that reads the fixture's path directly needs it on disk, and fetching is what puts
    /// it there. False when it is in neither place, so the caller keeps its own message.
    public static async Task<bool> TryEnsureLocalAsync(
        string pdfFolder,
        string fileName,
        FixtureStore store)
    {
        var path = Path.Combine(pdfFolder, fileName);

        if (File.Exists(path))
        {
            return true;
        }

        try
        {
            await using var stream = (await For(pdfFolder, store).GetFileAsStreamAsync(fileName, false)).Stream;
        }
        catch (FileNotFoundException)
        {
            return false;
        }

        return File.Exists(path);
    }
}
