using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence;

public sealed record QuestCommitResult(QuestProgress? Progress, QuestPlanResult Planning);

public sealed class QuestStore(BusinessDatabaseTarget databasePath)
{
    public QuestProgress? Get(long accountId, long characterId, uint missionId)
    {
        using var connection = BusinessDatabase.Open(databasePath);
        using var transaction = connection.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        return Read(connection, transaction, characterId, missionId);
    }

    // Both callbacks must use this connection/transaction and perform no network or other external side effects.
    // Facts are read under the write transaction; reward checks, reward changes and status share its rollback.
    public QuestCommitResult Execute(long accountId, long characterId, QuestDefinition definition,
        QuestEngine engine, QuestOperation operation,
        Func<BusinessConnection, BusinessTransaction, IReadOnlyDictionary<string, long>> readFacts,
        Action<BusinessConnection, BusinessTransaction, IReadOnlyList<QuestEffect>> applyEffects,
        Func<BusinessConnection, BusinessTransaction, QuestNativeFacts>? readNativeFacts = null,
        bool refreshBeforeTurnIn = false,
        Action<BusinessConnection, BusinessTransaction>? afterStateWritten = null)
    {
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var previous = Read(connection, transaction, characterId, definition.Id);
        var context = Context();
        var deliveryState = previous;
        // Live Ready is presentation, never reward authority. Recheck this
        // transaction's facts and commit completion/rewards without an interim row.
        if (refreshBeforeTurnIn && operation == QuestOperation.TurnIn && previous?.Status == QuestStatus.Active
            && readNativeFacts is not null && engine.Plan(definition, context, previous, QuestOperation.Refresh).Plan?.Next == QuestStatus.Ready)
            deliveryState = previous with { Status = QuestStatus.Ready };
        var planning = engine.Plan(definition, context, deliveryState, operation);
        if (planning.Plan is not { } plan) return new(previous, planning);
        // Derived acceptance commands can persist objective children whose FK
        // references the accepted task. This row remains private to this same
        // transaction and rolls back with every grant/goal/reward failure.
        if (operation == QuestOperation.Accept)
            Write(connection, transaction, characterId, new(definition.Id, QuestStatus.Active, 1));
        applyEffects(connection, transaction, plan.Effects);
        if (operation == QuestOperation.Accept)
        {
            plan = engine.FinalizeAcceptance(definition, Context(), plan);
            planning = new(plan, [], null);
        }
        var revision = checked((previous?.Revision ?? 0) + 1);
        Write(connection, transaction, characterId, new(definition.Id, plan.Next, revision));
        afterStateWritten?.Invoke(connection, transaction);
        transaction.Commit();
        return new(new(definition.Id, plan.Next, revision), planning);

        QuestContext Context() => new(accountId, characterId,
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, long>(
                new Dictionary<string, long>(readFacts(connection, transaction), StringComparer.Ordinal)))
        { Native = readNativeFacts?.Invoke(connection, transaction) };
    }

    internal static void Write(BusinessConnection connection, BusinessTransaction transaction, long characterId, QuestProgress progress)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO character_quests(character_id,mission_id,status,revision)
            VALUES(@character,@mission,@status,@revision)
            ON CONFLICT(character_id,mission_id) DO UPDATE SET status=excluded.status,revision=excluded.revision;
            """;
        command.Parameters.AddWithValue("@character", characterId);
        command.Parameters.AddWithValue("@mission", (long)progress.MissionId);
        command.Parameters.AddWithValue("@status", (int)progress.Status);
        command.Parameters.AddWithValue("@revision", progress.Revision);
        command.ExecuteNonQuery();
    }

    private static QuestProgress? Read(BusinessConnection connection, BusinessTransaction transaction, long characterId, uint missionId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT status,revision FROM character_quests WHERE character_id=@character AND mission_id=@mission;";
        command.Parameters.AddWithValue("@character", characterId);
        command.Parameters.AddWithValue("@mission", (long)missionId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? new(missionId, (QuestStatus)reader.GetInt32(0), reader.GetInt64(1)) : null;
    }
}
