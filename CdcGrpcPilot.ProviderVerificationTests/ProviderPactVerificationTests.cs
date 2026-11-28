using CdcGrpcPilot.Cdc;

namespace CdcGrpcPilot.ProviderVerificationTests;

[Collection(ProviderVerifyCollection.Name)]
public sealed class ProviderPactVerificationTests
{
    private readonly ProviderHostFixture _fixture;

    public ProviderPactVerificationTests(ProviderHostFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void Pact_file_exists_and_matches_consumer_proto()
    {
        var document = PactJson.Load(_fixture.Options.ContractPath);
        if (!string.Equals(document.Schema.ConsumerProtoSha256, _fixture.Options.ConsumerProtoSha256(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Contract was generated against a different consumer proto than this verifier is using.");
        }
    }

    [Theory]
    [MemberData(nameof(InteractionCases))]
    public async Task Provider_satisfies_interaction(string description)
    {
        var document = PactJson.Load(_fixture.Options.ContractPath);
        var interaction = document.Interactions.Single(i => i.Description == description);
        var (status, payload) = await GenericGrpcInvoker.InvokeAsync(
            _fixture.Channel,
            _fixture.Schema,
            interaction);
        GenericGrpcInvoker.AssertMatches(interaction, status, payload);
    }

    public static IEnumerable<object[]> InteractionCases()
    {
        var path = new CdcOptions().ContractPath;
        if (!File.Exists(path))
        {
            yield break;
        }

        foreach (var interaction in PactJson.Load(path).Interactions)
        {
            yield return [interaction.Description];
        }
    }
}
