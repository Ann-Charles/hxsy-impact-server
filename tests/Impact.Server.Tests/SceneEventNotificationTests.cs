using Impact.Server.Persistence;

internal static class SceneEventNotificationTests
{
    internal static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("scene-event-notifications");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("scene-event-notifications"));
        var first = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("通知测试甲"), 4, []);
        var second = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("通知测试乙"), 4, []);
        var items = new ItemUseStore(target, new InventoryStore(target, _ => null), _ => null);
        using var inbox = new SceneEventInbox(first.Id, [target.SceneEvents, target.SceneEvents]);
        using var other = new SceneEventInbox(second.Id, [target.SceneEvents]);
        Require(inbox.Take() == PendingSceneEventKinds.All && inbox.Take() == PendingSceneEventKinds.None, "Cold recovery must occur once.");
        other.Take();
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        {
            tx.RecordPendingSceneEvents(first.Id, PendingSceneEventKinds.Quest);
            Require(inbox.Take() == PendingSceneEventKinds.None, "Uncommitted event was published.");
            tx.Rollback();
        }
        Require(inbox.Take() == PendingSceneEventKinds.None, "Rolled-back event woke a session.");
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        {
            tx.RecordPendingSceneEvents(first.Id, PendingSceneEventKinds.Quest);
            tx.RecordPendingSceneEvents(first.Id, PendingSceneEventKinds.Arrival);
            tx.Commit();
        }
        Require(inbox.Take() == (PendingSceneEventKinds.Quest | PendingSceneEventKinds.Arrival)
            && other.Take() == PendingSceneEventKinds.None, "Commit lost categories or notified a foreign character.");
        items.SaveProducedSceneEvents(account, first.Id, [new(2, 1), new(2, 12)]);
        Require(inbox.Take() == PendingSceneEventKinds.Item && items.PendingSceneEvents(account, first.Id, 2).Count == 2,
            "Common item/generator producer did not publish committed roots.");
        // Establish a recovery snapshot, then commit from another connection
        // before that read transaction ends. The signal must survive even though
        // the original read snapshot cannot see the newly committed root.
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
        using (var read = db.CreateCommand())
        {
            BusinessDatabase.RequireOwner(db, tx, account, first.Id);
            read.Transaction = tx;
            read.CommandText = "SELECT count(*) FROM character_item_scene_events WHERE character_id=@character;";
            read.Parameters.AddWithValue("@character", first.Id);
            Require((long)read.ExecuteScalar()! == 2, "Recovery fixture lost its initial snapshot.");
            Require(inbox.Take() == PendingSceneEventKinds.None, "Recovery began with unexpected notifications.");
            await Task.Run(() => items.SaveProducedSceneEvents(account, first.Id, [new(2, 1)]));
            Require((long)read.ExecuteScalar()! == 2, "Concurrent commit changed the established recovery snapshot.");
            tx.Commit();
        }
        Require(inbox.Take() == PendingSceneEventKinds.Item && inbox.Take() == PendingSceneEventKinds.None,
            "Commit during recovery was lost or empty dispatch repeated.");
        if (target.IsPostgres)
        {
            await using var alias = target.WithSchema(target.Schema!);
            using var sameSchema = new SceneEventInbox(first.Id, [alias.SceneEvents]); sameSchema.Take();
            items.SaveProducedSceneEvents(account, first.Id, [new(2, 12)]);
            Require(sameSchema.Take() == PendingSceneEventKinds.Item, "Same PG schema alias lost notifications.");
            await using var isolated = target.WithSchema("hxsy_notification_isolation");
            using var isolatedInbox = new SceneEventInbox(first.Id, [isolated.SceneEvents]); isolatedInbox.Take();
            target.SceneEvents.Publish(first.Id, PendingSceneEventKinds.Quest);
            Require(isolatedInbox.Take() == PendingSceneEventKinds.None, "Notifications leaked across schemas.");
            using var blocker = BusinessDatabase.Open(target); using var locked = blocker.BeginTransaction();
            BusinessDatabase.RequireOwner(blocker, locked, account, first.Id);
            var pendingRead = Task.Run(() => new SceneTransferStore(target).Pending(account, first.Id));
            Require(await Task.WhenAny(pendingRead, Task.Delay(3000)) == pendingRead, "Arrival read waited for a character write lock.");
            Require(await pendingRead is null, "Empty fixture unexpectedly contains an arrival.");
            locked.Rollback();
        }
        inbox.Take(); inbox.Dispose();
        items.SaveProducedSceneEvents(account, first.Id, [new(2, 1)]);
        Require(inbox.Take() == PendingSceneEventKinds.None, "Retired session retained its subscription.");
        using var reconnected = new SceneEventInbox(first.Id, [target.SceneEvents]);
        Require(reconnected.Take() == PendingSceneEventKinds.All && items.PendingSceneEvents(account, first.Id, 2).Count >= 4,
            "Reentry failed to recover roots committed without a subscriber.");
    }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
