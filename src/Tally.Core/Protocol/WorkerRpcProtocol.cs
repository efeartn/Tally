using System.Text.Json;

namespace Tally.Core.Protocol;

public static class WorkerRpcMethods
{
    public const string ReadyId = "__ready__";
    public const string Ping = "ping";
    public const string GetSnapshot = "get_snapshot";
    public const string CommitChanges = "commit_changes";
    public const string ResetStats = "reset_stats";
    public const string Shutdown = "shutdown";
}

public sealed record RpcRequest(string Id, string Method, JsonElement? Params = null);

public sealed record RpcResponse(string Id, bool Ok, JsonElement? Result = null, string? Error = null);

public sealed record WorkerReadyInfo(uint AppId, int ProcessId, ulong SteamId, string Language, string? GameName);

public sealed record ResetStatsRequest(bool IncludeAchievements);

public static class WorkerRpcSerializer
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    public static string SerializeRequest(RpcRequest request) =>
        JsonSerializer.Serialize(request, JsonOptions);

    public static string SerializeResponse(RpcResponse response) =>
        JsonSerializer.Serialize(response, JsonOptions);

    public static RpcRequest? DeserializeRequest(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }
        return JsonSerializer.Deserialize<RpcRequest>(line, JsonOptions);
    }

    public static RpcResponse? DeserializeResponse(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }
        return JsonSerializer.Deserialize<RpcResponse>(line, JsonOptions);
    }

    public static JsonElement ToElement<T>(T value) =>
        JsonSerializer.SerializeToElement(value, JsonOptions);

    public static T? FromElement<T>(JsonElement? element) =>
        element is { ValueKind: not JsonValueKind.Undefined and not JsonValueKind.Null }
            ? element.Value.Deserialize<T>(JsonOptions)
            : default;
}
