using Google.Protobuf;
using Google.Protobuf.Reflection;
using CdcGrpcPilot.Inventory.Contracts;
using System.Text.Json;
using Grpc.Core;

namespace CdcGrpcPilot.Cdc;

/// <summary>
/// Unary methods and JSON codecs from the <b>consumer</b> proto (Ordering copy).
/// </summary>
public sealed class ConsumerSchema
{
    private static readonly JsonParser Parser = JsonParser.Default;

    private static readonly JsonFormatter Formatter = new(
        JsonFormatter.Settings.Default.WithPreserveProtoFieldNames(true).WithFormatDefaultValues(true));

    private readonly Dictionary<string, MethodDescriptor> _byFullPath;

    // Short names are usable only when they are unique. "GetProduct" rather than "/inventory.Inventory/GetProduct".
    private readonly Dictionary<string, MethodDescriptor> _byShortName;

    public ConsumerSchema(FileDescriptor file)
    {
        File = file;
        Service = file.Services.Count == 1
            ? file.Services[0]
            : file.Services.FirstOrDefault(s => s.Name == "Inventory") // TODO: Make more generic
              ?? throw new InvalidOperationException($"No Inventory service in '{file.Name}'.");

        _byFullPath = new(StringComparer.Ordinal);
        _byShortName = new(StringComparer.Ordinal);
        foreach (var method in Service.Methods)
        {
            if (method.IsClientStreaming || method.IsServerStreaming)
            {
                continue;
            }

            var path = FullPath(method);
            _byFullPath[path] = method;
            if (!_byShortName.TryAdd(method.Name, method))
            {
                _byShortName.Remove(method.Name);
            }
        }
    }

    public static ConsumerSchema FromGeneratedConsumerProto() =>
        new(GetProductRequest.Descriptor.File);

    public FileDescriptor File { get; }

    public ServiceDescriptor Service { get; }

    public string ServiceFullName => Service.FullName;

    public static string FullPath(MethodDescriptor method) =>
        $"/{method.Service.FullName}/{method.Name}";

    public MethodDescriptor RequireUnary(string rpc)
    {
        if (_byFullPath.TryGetValue(rpc, out var byPath))
        {
            return byPath;
        }

        if (!rpc.Contains('/', StringComparison.Ordinal) && _byShortName.TryGetValue(rpc, out var byName))
        {
            return byName;
        }

        if (!rpc.Contains('/', StringComparison.Ordinal) &&
            File.Services.SelectMany(s => s.Methods).Count(m => m.Name == rpc && !m.IsClientStreaming && !m.IsServerStreaming) > 1)
        {
            throw new InvalidOperationException(
                $"RPC '{rpc}' is ambiguous; use a full path '/package.Service/Method'.");
        }

        throw new InvalidOperationException(
            $"Unary RPC '{rpc}' is not in consumer proto service '{Service.FullName}'.");
    }

    public IMessage ParseRequest(MethodDescriptor method, JsonElement json) =>
        Parser.Parse(json.GetRawText(), method.InputType);

    public IMessage ParseResponse(MethodDescriptor method, JsonElement json) =>
        Parser.Parse(json.GetRawText(), method.OutputType);

    public IMessage ParseRequestBytes(MethodDescriptor method, byte[] payload) =>
        method.InputType.Parser.ParseFrom(payload);

    public IMessage ParseResponseBytes(MethodDescriptor method, byte[] payload) =>
        method.OutputType.Parser.ParseFrom(payload);

    public JsonElement Format(IMessage message) =>
        JsonSerializer.Deserialize<JsonElement>(Formatter.Format(message));

    public JsonElement Normalize(JsonElement json, MessageDescriptor descriptor) =>
        Format(Parser.Parse(json.GetRawText(), descriptor));

    public static string StatusName(StatusCode code) => code switch
    {
        StatusCode.OK => "OK",
        StatusCode.Cancelled => "CANCELLED",
        StatusCode.Unknown => "UNKNOWN",
        StatusCode.InvalidArgument => "INVALID_ARGUMENT",
        StatusCode.DeadlineExceeded => "DEADLINE_EXCEEDED",
        StatusCode.NotFound => "NOT_FOUND",
        StatusCode.AlreadyExists => "ALREADY_EXISTS",
        StatusCode.PermissionDenied => "PERMISSION_DENIED",
        StatusCode.ResourceExhausted => "RESOURCE_EXHAUSTED",
        StatusCode.FailedPrecondition => "FAILED_PRECONDITION",
        StatusCode.Aborted => "ABORTED",
        StatusCode.OutOfRange => "OUT_OF_RANGE",
        StatusCode.Unimplemented => "UNIMPLEMENTED",
        StatusCode.Internal => "INTERNAL",
        StatusCode.Unavailable => "UNAVAILABLE",
        StatusCode.DataLoss => "DATA_LOSS",
        StatusCode.Unauthenticated => "UNAUTHENTICATED",
        _ => code.ToString().ToUpperInvariant()
    };

    public static StatusCode ParseStatus(string status)
    {
        var compact = status.Replace("_", "", StringComparison.Ordinal);
        if (string.Equals(compact, "OK", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode.OK;
        }

        if (!Enum.TryParse<StatusCode>(compact, ignoreCase: true, out var code))
        {
            throw new InvalidOperationException($"Unknown gRPC status '{status}'.");
        }

        return code;
    }
}
