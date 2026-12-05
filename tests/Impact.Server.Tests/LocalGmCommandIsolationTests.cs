using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;

internal static partial class LocalGmCommandTests
{
    // Pending concentrated verification. Hold the same gates that an existing
    // role operation owns; status and an explicit other-role command must not
    // acquire them, while a mutation of the held role must retain its ordering.
    private static async Task VerifyReadIsolation(LocalGmTarget blocked, LocalGmTarget other)
    {
        static T Field<T>(object value, string name) => (T)value.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var inputGate = Field<SemaphoreSlim>(blocked.Session, "operationGate");
        var world = Field<SharedSceneInstance>(blocked.Session, "sharedScene");
        var sceneGate = Field<object>(world, "gate");
        var cacheGate = Field<object>(blocked.Session, "combatEquipmentGate");
        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await inputGate.WaitAsync(timeout.Token);
        var holder = Task.Run(() =>
        {
            lock (sceneGate)
            lock (cacheGate)
            { holding.SetResult(); release.Task.GetAwaiter().GetResult(); }
        });
        Task<LocalGmResult>? ownMutation = null;
        try
        {
            await holding.Task.WaitAsync(timeout.Token);
            var direct = new LocalGmCommands(() => throw new InvalidOperationException("Explicit GM enumerated all sessions."),
                findTarget: id => id == blocked.Session.CharacterId ? blocked : id == other.Session.CharacterId ? other : null);
            var result = await Task.Run(() => direct.ExecuteAsync(new("god", 0, other.Session.CharacterId), timeout.Token))
                .WaitAsync(TimeSpan.FromSeconds(2));
            Require(result.Character.CharacterId == other.Session.CharacterId && !result.Character.GodMode,
                "An explicit GM command waited on or changed an unrelated role.");
            var status = await Task.Run(() => direct.ExecuteAsync(new("status", CharacterId: blocked.Session.CharacterId), timeout.Token))
                .WaitAsync(TimeSpan.FromSeconds(2));
            Require(status.Character.CharacterId == blocked.Session.CharacterId,
                "GM status waited for its role's operation/scene/cache gate.");
            var online = new LocalGmCommands(() => [blocked, other]);
            Require((await Task.Run(() => online.OnlineAsync(timeout.Token)).WaitAsync(TimeSpan.FromSeconds(2))).Count == 2,
                "GM online state waited for a write gate or omitted its busy role.");
            ownMutation = direct.ExecuteAsync(new("god", 0, blocked.Session.CharacterId), timeout.Token);
            Require(!ownMutation.IsCompleted, "GM mutation bypassed its own role operation order.");
        }
        finally
        {
            release.TrySetResult();
            inputGate.Release();
            await holder;
            if (ownMutation is not null) await ownMutation.WaitAsync(timeout.Token);
        }

        var presence = new SharedSceneInstance(new("gm-status-lease"), []);
        var lease = presence.RegisterPlayer(1, 1, new(2, 3), 75, 100);
        Require(presence.TryReadGmPlayer(lease, out var actor) && actor!.CurrentHp == 75,
            "GM status did not use the published player snapshot.");
        var replacement = presence.RegisterPlayer(1, 1, new(4, 5), 40, 100);
        Require(!presence.TryReadGmPlayer(lease, out _) && presence.TryReadGmPlayer(replacement, out actor)
            && actor!.CurrentHp == 40, "A stale GM lease observed its replacement login.");
        presence.DetachPlayer(replacement);
        Require(!presence.TryReadGmPlayer(replacement, out _), "A detached GM lease retained an online observation.");
    }
}
