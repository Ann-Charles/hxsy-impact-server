namespace Impact.Server.Persistence.Archive;

// Deployment readiness uses the real authenticated shared transport and its
// negotiated capabilities. No business store, migration or synthetic PG probe.
public static class ArchiveHealthCommand
{
    public static async Task<int> RunAsync(string workspace, CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await using var gateway = await GameArchiveConfiguration.ConnectAsync(workspace, deadline.Token,"health");
            Console.WriteLine("ARCHIVE_READY authenticated=true persistence=true");
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException
            or System.Text.Json.JsonException or OperationCanceledException or System.Net.Sockets.SocketException)
        {
            Console.Error.WriteLine($"Archive readiness unavailable ({error.GetType().Name}); verify the configured service and compatibility.");
            return 1;
        }
    }
}
