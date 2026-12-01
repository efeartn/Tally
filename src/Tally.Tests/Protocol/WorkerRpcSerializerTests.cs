using Tally.Core.Models;
using Tally.Core.Protocol;
using Xunit;

namespace Tally.Tests.Protocol;

public sealed class WorkerRpcSerializerTests
{
    [Fact]
    public void RequestAndResponseRoundTrip_PreservesPayloads()
    {
        var commit = new StatsCommitPayload(
            Achievements: [new AchievementMutation("ACH_ONE", true)],
            IntStats: [new IntStatMutation("kills", 77)],
            FloatStats: [new FloatStatMutation("kd", 1.75f)]);

        var req = new RpcRequest("req-1", WorkerRpcMethods.CommitChanges, WorkerRpcSerializer.ToElement(commit));
        string reqLine = WorkerRpcSerializer.SerializeRequest(req);
        Assert.DoesNotContain('\n', reqLine);

        var decodedReq = WorkerRpcSerializer.DeserializeRequest(reqLine);
        Assert.NotNull(decodedReq);
        Assert.Equal("req-1", decodedReq!.Id);
        Assert.Equal(WorkerRpcMethods.CommitChanges, decodedReq.Method);

        var decodedCommit = WorkerRpcSerializer.FromElement<StatsCommitPayload>(decodedReq.Params);
        Assert.NotNull(decodedCommit);
        Assert.Single(decodedCommit!.Achievements);
        Assert.Equal("ACH_ONE", decodedCommit.Achievements[0].Id);
        Assert.Equal(77, decodedCommit.IntStats[0].Value);
        Assert.Equal(1.75f, decodedCommit.FloatStats[0].Value, precision: 3);

        var res = new RpcResponse("req-1", true, WorkerRpcSerializer.ToElement(new CommitStatsResult(true, null, 1, 2)));
        string resLine = WorkerRpcSerializer.SerializeResponse(res);
        var decodedRes = WorkerRpcSerializer.DeserializeResponse(resLine);
        Assert.NotNull(decodedRes);
        Assert.True(decodedRes!.Ok);
        var decodedResult = WorkerRpcSerializer.FromElement<CommitStatsResult>(decodedRes.Result);
        Assert.Equal(1, decodedResult!.AppliedAchievements);
        Assert.Equal(2, decodedResult.AppliedStats);
    }
}
