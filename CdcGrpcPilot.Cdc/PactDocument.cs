using System.Text.Json;
using System.Text.Json.Serialization;

namespace CdcGrpcPilot.Cdc;

public sealed class PactDocument
{
    [JsonPropertyName("consumer")]
    public string Consumer { get; init; } = "";

    [JsonPropertyName("provider")]
    public string Provider { get; init; } = "";

    [JsonPropertyName("specVersion")]
    public string SpecVersion { get; init; } = "1.0";

    [JsonPropertyName("schema")]
    public PactSchema Schema { get; init; } = new();

    [JsonPropertyName("interactions")]
    public List<PactInteraction> Interactions { get; init; } = [];
}

public sealed class PactSchema
{
    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("consumerProtoSha256")]
    public string ConsumerProtoSha256 { get; init; } = "";
}

public sealed class PactInteraction
{
    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    [JsonPropertyName("rpc")]
    public string Rpc { get; init; } = "";

    [JsonPropertyName("request")]
    public JsonElement Request { get; init; }

    [JsonPropertyName("expected")]
    public PactExpected Expected { get; init; } = new();

    [JsonIgnore]
    internal bool Consumed { get; set; }
}

public sealed class PactExpected
{
    [JsonPropertyName("status")]
    public string Status { get; init; } = "OK";

    [JsonPropertyName("response")]
    public JsonElement? Response { get; init; }
}

public static class PactJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static PactDocument Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Contract file '{path}' was not found. Run consumer contract tests first so the contract is generated.",
                path);
        }

        var document = JsonSerializer.Deserialize<PactDocument>(File.ReadAllText(path), Options)
            ?? throw new InvalidOperationException($"Could not parse contract '{path}'.");

        if (document.Interactions.Count == 0)
        {
            throw new InvalidOperationException($"Contract '{path}' has no interactions.");
        }

        return document;
    }

    public static void Save(string path, PactDocument document)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(document, Options);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }
}
