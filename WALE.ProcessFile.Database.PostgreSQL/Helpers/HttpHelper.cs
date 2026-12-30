using System.Net.Http.Headers;
using System.Text.Json;
using RateLimiter;
using WALE.ProcessFile.Core.Helpers;

namespace WALE.ProcessFile.Database.PostgreSQL.Helpers;

public static class HttpHelper
{
    private static readonly Lock ConfigurationLock = new();

    private static int _maxRequestsPerSecond = 50;
    private static TimeLimiter? _rateLimiter;

    public static int MaxRequestsPerSecond => _maxRequestsPerSecond;

    public static void SetMaxRequestsPerSecond(int maxRequestsPerSecond)
    {
        if (maxRequestsPerSecond < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxRequestsPerSecond),
                maxRequestsPerSecond,
                "Requests per second must be at least 1");
        }

        lock (ConfigurationLock)
        {
            _maxRequestsPerSecond = maxRequestsPerSecond;
            _rateLimiter = null;
        }
    }

    /// Straight to UTF-8 bytes. Payloads here run to megabytes, and going via a string holds each one
    /// twice more, in UTF-16. Buffered rather than streamed so that a retry can send it again.
    public static HttpContent CreateJsonContent<T>(T value)
    {
        var content = new ByteArrayContent(
            JsonSerializer.SerializeToUtf8Bytes(value, JsonHelper.GetSerializerOptions()));

        content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");
        return content;
    }

    /// Reads the UTF-8 body as it is, without making a string of it first.
    public static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream, JsonHelper.GetSerializerOptions());
    }

    public static TimeLimiter RateLimiter
    {
        get
        {
            var limiter = _rateLimiter;

            if (limiter != null)
            {
                return limiter;
            }

            lock (ConfigurationLock)
            {
                return _rateLimiter ??= TimeLimiter.GetFromMaxCountByInterval(
                    _maxRequestsPerSecond,
                    TimeSpan.FromSeconds(1));
            }
        }
    }
}