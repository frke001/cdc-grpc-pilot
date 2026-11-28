using System.Text.Json;

namespace CdcGrpcPilot.Cdc;

public static class JsonPayloadAssert
{
    public static void ContainsExpected(JsonElement expected, JsonElement actual, string path = "$")
    {
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in expected.EnumerateObject())
                {
                    if (!actual.TryGetProperty(property.Name, out var child))
                    {
                        throw new InvalidOperationException($"{path}.{property.Name} is missing on the actual payload.");
                    }

                    ContainsExpected(property.Value, child, $"{path}.{property.Name}");
                }

                break;

            case JsonValueKind.Array:
                var expectedItems = expected.EnumerateArray().ToArray();
                var actualItems = actual.EnumerateArray().ToArray();
                if (actualItems.Length < expectedItems.Length)
                {
                    throw new InvalidOperationException($"{path} array is shorter than expected.");
                }

                for (var i = 0; i < expectedItems.Length; i++)
                {
                    ContainsExpected(expectedItems[i], actualItems[i], $"{path}[{i}]");
                }

                break;

            default:
                if (!JsonElement.DeepEquals(expected, actual))
                {
                    throw new InvalidOperationException($"{path}: expected {expected} but was {actual}.");
                }

                break;
        }
    }
}
