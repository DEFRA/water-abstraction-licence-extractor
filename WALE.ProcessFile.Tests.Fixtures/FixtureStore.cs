namespace WALE.ProcessFile.Tests.Fixtures;

/// Where a test project's fixtures live in object storage. Each project supplies its own, because
/// user secrets resolve against the calling assembly and cannot be read from here.
public sealed record FixtureStore(
    string Region,
    string Bucket,
    string Prefix,
    string? AccessKey,
    string? SecretKey,
    string? SessionToken);
