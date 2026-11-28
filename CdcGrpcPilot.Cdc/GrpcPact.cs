using System.Text.Json;
using Grpc.Core;

namespace CdcGrpcPilot.Cdc;

/// <summary>
/// Pact-style DSL plus mock host. Consumer tests point <c>GrpcChannel.ForAddress(MockUri)</c> here.
/// </summary>
public sealed class GrpcPact : IAsyncDisposable
{
    private readonly CdcOptions _options;
    private readonly ConsumerSchema _schema;
    private readonly GrpcMockServer _server;
    private bool _writeAttempted;

    public GrpcPact() : this(new CdcOptions(), ConsumerSchema.FromGeneratedConsumerProto())
    {
    }

    public GrpcPact(CdcOptions options, ConsumerSchema schema)
    {
        _options = options;
        _schema = schema;
        _server = new GrpcMockServer(schema);
    }

    public ConsumerSchema Schema => _schema;

    public CdcOptions Options => _options;

    public Uri MockUri => _server.Uri;

    public async Task StartAsync() => await _server.StartAsync();

    public InteractionBuilder UponReceiving(string description) => new(this, description);

    internal void Register(PactInteraction interaction) => _server.Add(interaction);

    internal JsonElement ParseAndNormalizeRequest(string rpc, JsonElement json)
    {
        var method = _schema.RequireUnary(rpc);
        _ = _schema.ParseRequest(method, json);
        return json;
    }

    internal JsonElement ParseAndNormalizeResponse(string rpc, JsonElement json)
    {
        var method = _schema.RequireUnary(rpc);
        _ = _schema.ParseResponse(method, json);
        return json;
    }

    public void WritePactIfComplete()
    {
        if (_writeAttempted)
        {
            return;
        }

        _writeAttempted = true;
        var interactions = _server.Snapshot();
        var leftover = interactions.Where(i => !i.Consumed).Select(i => i.Description).ToArray();
        if (leftover.Length > 0)
        {
            throw new InvalidOperationException(
                "Contract interactions were never matched by a consumer call: " + string.Join(", ", leftover));
        }

        var document = new PactDocument
        {
            Consumer = _options.Consumer,
            Provider = _options.Provider,
            SpecVersion = "1.0",
            Schema = new PactSchema
            {
                Service = _schema.ServiceFullName,
                ConsumerProtoSha256 = _options.ConsumerProtoSha256()
            },
            Interactions = interactions.Select(i => new PactInteraction
            {
                Description = i.Description,
                Rpc = i.Rpc,
                Request = i.Request,
                Expected = i.Expected
            }).ToList()
        };

        PactJson.Save(_options.ContractPath, document);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            WritePactIfComplete();
        }
        finally
        {
            await _server.DisposeAsync();
        }
    }
}

public sealed class InteractionBuilder
{
    private readonly GrpcPact _pact;
    private readonly string _description;
    private string? _rpc;
    private JsonElement _request;

    internal InteractionBuilder(GrpcPact pact, string description)
    {
        _pact = pact;
        _description = description;
    }

    public InteractionBuilder WithRpc(string rpc)
    {
        _rpc = ConsumerSchema.FullPath(_pact.Schema.RequireUnary(rpc));
        return this;
    }

    public InteractionBuilder WithRequest(object body)
    {
        EnsureRpc();
        var json = JsonSerializer.SerializeToElement(body);
        _request = _pact.ParseAndNormalizeRequest(_rpc!, json);
        return this;
    }

    public ResponseBuilder WillRespond()
    {
        EnsureRpc();
        if (_request.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            throw new InvalidOperationException("WithRequest must be called before WillRespond.");
        }

        return new ResponseBuilder(_pact, _description, _rpc!, _request);
    }

    private void EnsureRpc()
    {
        if (string.IsNullOrWhiteSpace(_rpc))
        {
            throw new InvalidOperationException("WithRpc must be called before WithRequest.");
        }
    }
}

public sealed class ResponseBuilder
{
    private readonly GrpcPact _pact;
    private readonly string _description;
    private readonly string _rpc;
    private readonly JsonElement _request;
    private StatusCode _status = StatusCode.OK;
    private JsonElement? _response;
    private bool _registered;

    internal ResponseBuilder(GrpcPact pact, string description, string rpc, JsonElement request)
    {
        _pact = pact;
        _description = description;
        _rpc = rpc;
        _request = request;
    }

    public ResponseBuilder WithStatus(StatusCode status)
    {
        _status = status;
        if (status != StatusCode.OK)
        {
            Register();
        }

        return this;
    }

    public ResponseBuilder WithJsonBody(object body)
    {
        var json = JsonSerializer.SerializeToElement(body);
        _response = _pact.ParseAndNormalizeResponse(_rpc, json);
        Register();
        return this;
    }

    private void Register()
    {
        if (_registered)
        {
            return;
        }

        if (_status == StatusCode.OK && _response is null)
        {
            return;
        }

        _pact.Register(new PactInteraction
        {
            Description = _description,
            Rpc = _rpc,
            Request = _request,
            Expected = new PactExpected
            {
                Status = ConsumerSchema.StatusName(_status),
                Response = _response
            }
        });
        _registered = true;
    }
}
