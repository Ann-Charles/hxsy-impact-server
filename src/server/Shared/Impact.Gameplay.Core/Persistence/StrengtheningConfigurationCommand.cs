using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public static class StrengtheningConfigurationCommand
{
    public static Task RunAsync(BusinessDatabaseTarget databasePath, string[] args)
    {
        var result = Execute(databasePath, args);
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        return Task.CompletedTask;
    }

    // This fixed grammar is an explicit operator tool, never remote SQL or a
    // reflection-selected method. The full validated update shares its receipt.
    public static StrengtheningPolicy Execute(BusinessDatabaseTarget databasePath, string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length > 16 || args.Any(value => value is null || value.Length > 64))
            throw new ArgumentException("Invalid strengthening operator arguments.");
        if (databasePath.Archive is { } archive)
        {
            if (args is [] or ["show"])
                return archive.Invoke<ServerConfigurationSnapshot>(ArchiveBusinessOperation.RuntimeConfigurationRead, new { }).Strengthening;
            return archive.Invoke<StrengtheningPolicy>(ArchiveBusinessOperation.StrengtheningConfigurationUpdate, new { args });
        }
        // Mutations use fixed column names and parameters; the reference database is never opened.
        if (args.Length > 0 && args[0] != "show")
        {
            using var connection = BusinessDatabase.Open(databasePath);
            using var transaction = connection.BeginTransaction(deferred: false);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            if (args is ["level", var level, var chance, var gain, var threshold, var cost, var multiplier])
            {
                command.CommandText = """
                    UPDATE strengthening_levels SET success_basis_points=@chance,potential_gain=@gain,
                        potential_threshold=@threshold,gold_cost=@cost,multiplier_basis_points=@multiplier
                    WHERE @level=0 OR target_level=@level;
                    """;
                var target = level == "all" ? 0 : Number(level);
                if (level != "all" && target is < 1 or > 30) throw new ArgumentException("Level must be 1..30 or all.");
                command.Parameters.AddWithValue("@level", target);
                command.Parameters.AddWithValue("@chance", Number(chance));
                command.Parameters.AddWithValue("@gain", Number(gain));
                command.Parameters.AddWithValue("@threshold", Number(threshold));
                command.Parameters.AddWithValue("@cost", Number(cost));
                command.Parameters.AddWithValue("@multiplier", Number(multiplier));
            }
            else if (args is ["settings", var enabled, var maximum, var batch, var gold])
            {
                command.CommandText = """
                    UPDATE strengthening_settings SET enabled=@enabled,maximum_level=@maximum,
                        maximum_batch=@batch,initial_gold=@gold WHERE id=1;
                    """;
                command.Parameters.AddWithValue("@enabled", Number(enabled));
                command.Parameters.AddWithValue("@maximum", Number(maximum));
                command.Parameters.AddWithValue("@batch", Number(batch));
                command.Parameters.AddWithValue("@gold", Number(gold));
            }
            else throw new ArgumentException("Use show | level <1..30|all> <chance_bp> <potential_gain> <threshold> <gold_cost> <multiplier_bp> | settings <0|1> <max_level> <max_batch> <initial_gold>.");
            if (command.ExecuteNonQuery() == 0) throw new InvalidDataException("No configuration row updated.");
            // Validate coverage before committing settings; CHECK constraints validate each row.
            command.CommandText = """
                SELECT count(*) FROM strengthening_levels WHERE target_level <=
                    (SELECT maximum_level FROM strengthening_settings WHERE id=1);
                """;
            var count = Convert.ToInt64(command.ExecuteScalar());
            command.CommandText = "SELECT maximum_level FROM strengthening_settings WHERE id=1;";
            if (count != Convert.ToInt64(command.ExecuteScalar())) throw new InvalidDataException("Missing strengthening levels.");
            transaction.Commit();
        }
        else if (args.Length > 1) throw new ArgumentException("show takes no further arguments.");
        return ServerRuntimeConfiguration.Read(databasePath).Strengthening;
    }

    private static int Number(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
