using System.Security.Cryptography;
using System.Text;

namespace CdcGrpcPilot.Cdc;

public sealed class CdcOptions
{
    public string Consumer { get; init; } = "OrderingService";

    public string Provider { get; init; } = "InventoryService";

    public string ProviderAddress { get; init; } =
        Environment.GetEnvironmentVariable("CDC_PROVIDER_ADDRESS") ?? "http://localhost:5100";

    public string ConsumerProtoPath { get; init; } =
        RepoPaths.Find("OrderingService/Protos/inventory.proto");

    public string ContractPath { get; init; } =
        Path.Combine(RepoPaths.FindDirectoryWithSolution(), "contracts", "ordering-inventory.json");

    public string ConsumerProtoSha256()
    {
        var bytes = File.ReadAllBytes(ConsumerProtoPath);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}

public static class RepoPaths
{
    public static string FindDirectoryWithSolution()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (dir.GetFiles("CdcGrpcPilot.slnx").Length > 0)
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate CdcGrpcPilot.slnx above '{AppContext.BaseDirectory}'.");
    }

    public static string Find(string relativeToRepo)
    {
        var path = Path.Combine(FindDirectoryWithSolution(), relativeToRepo.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Expected '{relativeToRepo}' at '{path}'.");
        }

        return path;
    }
}
