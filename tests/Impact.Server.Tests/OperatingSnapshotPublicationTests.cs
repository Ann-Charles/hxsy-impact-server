using System.Text.Json;
using Impact.Server.Persistence;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

internal static class OperatingSnapshotPublicationTests
{
    private sealed record Revision(long Value);
    internal static async Task Verify()
    {
        var reads=0; var source=0L; var reject=false;
        using var entered=new ManualResetEventSlim(); using var release=new ManualResetEventSlim();
        var pause=0;
        await using var snapshot=new ConfigurationSnapshot<Revision>(previous =>
        {
            Interlocked.Increment(ref reads);
            var value=Volatile.Read(ref source);
            if(Interlocked.Exchange(ref pause,0)==1)
            { entered.Set(); if(!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test publisher did not release."); }
            if(reject) throw new InvalidDataException("Rejected replacement.");
            return previous?.Value==value ? null : new(value);
        },false,null);
        for(var index=0;index<1000;index++) Require(snapshot.Current.Value==0,"Cached read changed state.");
        Require(reads==1,"Ordinary cached reads performed source I/O.");
        source=1; pause=1;
        var first=Task.Run(snapshot.Reload);
        try
        {
            Require(entered.Wait(TimeSpan.FromSeconds(5)),"Publisher did not enter.");
            source=2;
            Require(!snapshot.Reload(),"Concurrent reload bypassed the single publisher.");
        }
        finally { release.Set(); }
        await first;
        Require(snapshot.Current.Value==2 && reads==3,"A committed notification arriving during an old load was lost.");
        reject=true;
        try { snapshot.Reload(); throw new Exception("Invalid source replaced the prior value."); }
        catch(InvalidDataException) { }
        Require(snapshot.Current.Value==2,"Rejected replacement destroyed the previous snapshot.");
        reject=false; source=3; snapshot.Reload();
        Require(snapshot.Current.Value==3,"Explicit retry failed to recover the latest source.");
        try { _=new ConfigurationSnapshot<Revision>(_=>new(0),true,null); throw new Exception("Periodic discovery was allowed."); }
        catch(NotSupportedException) { }

        var calls=new List<(ServiceKind Role,ServiceManagementOperation Operation)>();
        Task<ServiceManagementResult> Read(ServiceKind role,ServiceManagementRequest request,CancellationToken _)
        {
            calls.Add((role,request.Operation));
            return Task.FromResult(new ServiceManagementResult(200,JsonSerializer.SerializeToElement(new {revision=3,configurationHash="current"})));
        }
        var runtime=await ServiceSnapshotPublisher.PublishAsync(ServiceSnapshotKind.Runtime,3,"current",false,true,Read);
        Require(runtime.Applied && calls.SequenceEqual(new[] {
            (ServiceKind.Archive,ServiceManagementOperation.ConfigurationRead),
            (ServiceKind.Game,ServiceManagementOperation.ConfigurationReload),
            (ServiceKind.Map,ServiceManagementOperation.ConfigurationReload)}),"Runtime commit did not publish Archive→Game→Map through the closed ports.");
        calls.Clear();
        var mall=await ServiceSnapshotPublisher.PublishAsync(ServiceSnapshotKind.Mall,null,null,true,true,Read);
        Require(mall.Applied && mall.ExpectedRevision==3 && calls.SequenceEqual(new[] {
            (ServiceKind.Archive,ServiceManagementOperation.MallSnapshotReload),
            (ServiceKind.Game,ServiceManagementOperation.MallSnapshotReload)}),"Explicit mall source reload or authoritative target identity was lost.");
        calls.Clear();
        var failed=await ServiceSnapshotPublisher.PublishAsync(ServiceSnapshotKind.Runtime,3,"current",false,true,
            (role,request,token)=>role==ServiceKind.Game ? throw new IOException("Consumer unavailable after commit.") : Read(role,request,token));
        Require(!failed.Applied && failed.ExpectedRevision==3 && failed.Observations.Single(value=>value.Role=="Game").Applied==false,
            "Post-commit publication failure was incorrectly confirmed.");
        calls.Clear();
        var stale=await ServiceSnapshotPublisher.PublishAsync(ServiceSnapshotKind.Mall,4,"new",false,true,Read);
        Require(!stale.Applied && calls.Count==1,"A stale source was published to consumers as the requested commit.");
        Console.WriteLine(JsonSerializer.Serialize(new {Passed=true,Boundary="Detached production snapshot/publisher components only; no PG, role, fixture or live operator request.",
            CachedReads=1000,CoalescedLatest=source,RuntimeConsumers=3,MallConsumers=2,RejectedReplacement=true,PostCommitUnconfirmed=true,NoTimer=true}));
    }
    private static void Require(bool value,string diagnostic) { if(!value) throw new InvalidDataException(diagnostic); }
}
