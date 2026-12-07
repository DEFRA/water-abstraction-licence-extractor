using System.Text.Json;
using WALE.ProcessFile.Core.Helpers;
using Xunit;

namespace WALE.ProcessFile.Core.Tests.UnitTests;

public class JsonHelperTests
{
    private enum Shape { RoundedCorner }

    private sealed class Payload
    {
        public Shape Shape { get; init; }
        public string? Present { get; init; }
        public string? Absent { get; init; }
    }

    [Fact]
    public void TheSerializerOptionsAreCompactCamelCaseAndOmitNulls()
    {
        var payload = new Payload { Shape = Shape.RoundedCorner, Present = "x" };

        var json = JsonSerializer.Serialize(payload, JsonHelper.GetSerializerOptions());

        Assert.Equal("""{"shape":"roundedCorner","present":"x"}""", json);
    }
}
