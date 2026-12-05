using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class LocalAuthenticationTests
{
    private const string PrimaryAccount = "AuthTest1";
    private const string OtherAccount = "AuthTest2";
    private const string PrimaryPassword = "SecretOnlyInRequest817!";
    private const string OtherPassword = "SeparatePassword294!";
    private const string IncorrectPassword = "IncorrectPassword536!";
    private const string OldFixedToken = "impact-local-only";

    internal static async Task Run()
    {
        var workspace = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        var characters = new CharacterStore(Path.Combine(workspace, "authentication.db"));
        characters.Initialize();
        var legacyId = characters.GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(PrimaryAccount));
        var appearance = Enumerable.Range(0, 32).Select(index => (byte)index).ToArray();
        var original = characters.Create(legacyId, 0, "密码登录旧角色", 4, appearance);
        var accounts = new LocalAccountStore(characters.DatabasePath);
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var authentication = new LocalAuthenticationService(accounts, clock);
        var ports = ReservePorts(4);
        var server = new LocalServer(new ServerOptions(workspace, ports[0], ports[1], ports[2], ports[3]),
            characters, authentication: authentication);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{ports[3]}"), Timeout = TimeSpan.FromSeconds(5) };
        var captured = new StringWriter();
        var previousOutput = Console.Out;
        var previousError = Console.Error;
        Console.SetOut(captured);
        Console.SetError(captured);
        var secrets = new List<string> { PrimaryPassword, OtherPassword, IncorrectPassword, OldFixedToken };
        Task? running = null;
        try
        {
            running = server.RunAsync(cancellation.Token);
            await WaitForHealth(http, cancellation.Token);
            await CheckCredentials(http, characters, original, cancellation.Token);

            // Malformed requests cannot create identities or return verification material.
            await Error(http, "/api/accounts/register", "{", HttpStatusCode.BadRequest, null, cancellation.Token);
            await Error(http, "/api/accounts/login", "null", HttpStatusCode.BadRequest, null, cancellation.Token);
            await Error(http, "/api/accounts/login", "[]", HttpStatusCode.BadRequest, null, cancellation.Token);
            await Error(http, "/api/accounts/login", "{\"account\":123,\"password\":\"malformed\"}",
                HttpStatusCode.BadRequest, null, cancellation.Token);
            await Error(http, "/api/accounts/login", JsonSerializer.Serialize(new
            { account = PrimaryAccount, password = PrimaryPassword, extra = true }),
                HttpStatusCode.BadRequest, "invalid_request", cancellation.Token);
            await Error(http, "/api/accounts/login", new string('x', 4097), (HttpStatusCode)413, null, cancellation.Token);
            using (var unsupported = new StringContent("not-json", Encoding.UTF8, "text/plain"))
            using (var response = await http.PostAsync("/api/accounts/login", unsupported, cancellation.Token))
                await CheckErrorResponse(response, (HttpStatusCode)415, null, cancellation.Token);
            using (var origin = new HttpRequestMessage(HttpMethod.Post, "/api/accounts/login"))
            {
                origin.Headers.Add("Origin", "https://unrelated.invalid");
                origin.Content = new StringContent(Credentials(PrimaryAccount, PrimaryPassword), Encoding.UTF8, "application/json");
                using var response = await http.SendAsync(origin, cancellation.Token);
                await CheckForbidden(response, cancellation.Token);
            }
            using (var incorrectHost = new HttpRequestMessage(HttpMethod.Get, "/health"))
            {
                incorrectHost.Headers.Host = "unrelated.invalid";
                using var response = await http.SendAsync(incorrectHost, cancellation.Token);
                await CheckForbidden(response, cancellation.Token);
            }

            await DeniedLogin(ports[0], SdkLogin(PrimaryAccount, OldFixedToken), cancellation.Token);
            await DeniedLogin(ports[0], new PacketWriter(1).String(PrimaryAccount).String(PrimaryPassword)
                .String("18.0.1.58").Build(), cancellation.Token);
            await DeniedLogin(ports[0], SdkLogin(PrimaryAccount, new string('A', 64)), cancellation.Token);

            var misplaced = await Login(http, PrimaryAccount, PrimaryPassword, clock, cancellation.Token);
            secrets.Add(misplaced);
            await DeniedLogin(ports[0], SdkLogin(OtherAccount, misplaced), cancellation.Token);
            // Wrong-account redemption must not destroy the rightful owner's ticket.
            using (var primary = await OpenLogin(ports[0], cancellation.Token))
            {
                await primary.Peer.SendAsync(SdkLogin(PrimaryAccount, misplaced), cancellation.Token);
                ReadWorldList(await primary.Peer.ReadAsync(cancellation.Token), ports[1]);
                await DeniedLogin(ports[0], SdkLogin(PrimaryAccount, misplaced), cancellation.Token);
                await primary.Peer.SendAsync(new PacketWriter(2).U16(1).String("").String("").Build(), cancellation.Token);
                var redirect = ReadRedirect(await primary.Peer.ReadAsync(cancellation.Token), 6, ports[1]);
                using var world = await OpenPeer(ports[1], cancellation.Token);
                var request = new PacketWriter(17100).Raw(redirect);
                for (var index = 0; index < 5; index++) request.String("");
                await world.Peer.SendAsync(request.Build(), cancellation.Token);
                Require((await world.Peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(1)),
                    "Authenticated selection omitted the owner's creation allowance.");
                ReadCharacters(await world.Peer.ReadAsync(cancellation.Token), [original]);
                CheckCompletion(await world.Peer.ReadAsync(cancellation.Token));
                await world.Peer.SendAsync(new PacketWriter(5749).U32(checked((uint)original.Id)).String("").Byte(0).Build(), cancellation.Token);
                ReadRedirect(await world.Peer.ReadAsync(cancellation.Token), 56472, ports[2]);
            }

            var authenticatedTicket = await Login(http, PrimaryAccount, PrimaryPassword, clock, cancellation.Token);
            var attemptedSwitch = await Login(http, OtherAccount, OtherPassword, clock, cancellation.Token);
            secrets.Add(authenticatedTicket);
            secrets.Add(attemptedSwitch);
            using (var authenticatedLogin = await OpenLogin(ports[0], cancellation.Token))
            {
                await authenticatedLogin.Peer.SendAsync(SdkLogin(PrimaryAccount, authenticatedTicket), cancellation.Token);
                ReadWorldList(await authenticatedLogin.Peer.ReadAsync(cancellation.Token), ports[1]);
                // A second valid ticket must not replace the identity already attached to a socket.
                await authenticatedLogin.Peer.SendAsync(SdkLogin(OtherAccount, attemptedSwitch), cancellation.Token);
                await Closed(authenticatedLogin.Peer, cancellation.Token);
            }
            using (var rightfulLogin = await OpenLogin(ports[0], cancellation.Token))
            {
                // The duplicate-message gate must run before ticket consumption.
                await rightfulLogin.Peer.SendAsync(SdkLogin(OtherAccount, attemptedSwitch), cancellation.Token);
                ReadWorldList(await rightfulLogin.Peer.ReadAsync(cancellation.Token), ports[1]);
            }

            var concurrentTicket = authentication.AuthenticateAndIssue(PrimaryAccount, PrimaryPassword).Token;
            Require(concurrentTicket is not null, "Concurrent ticket fixture failed to authenticate.");
            secrets.Add(concurrentTicket!);
            var redemptions = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                var success = authentication.TryConsume(PrimaryAccount, concurrentTicket!, out var accountId);
                return (Success: success, AccountId: accountId);
            }, cancellation.Token)));
            Require(redemptions.Count(result => result.Success) == 1
                && redemptions.Single(result => result.Success).AccountId == legacyId
                && redemptions.Where(result => !result.Success).All(result => result.AccountId == 0),
                "Concurrent launcher ticket redemption authenticated more than one connection or leaked an account ID.");

            var expired = await Login(http, PrimaryAccount, PrimaryPassword, clock, cancellation.Token);
            secrets.Add(expired);
            clock.Advance(TimeSpan.FromMinutes(11));
            await DeniedLogin(ports[0], SdkLogin(PrimaryAccount, expired), cancellation.Token);

            var otherTicket = await Login(http, OtherAccount, OtherPassword, clock, cancellation.Token);
            secrets.Add(otherTicket);
            using (var otherLogin = await OpenLogin(ports[0], cancellation.Token))
            {
                await otherLogin.Peer.SendAsync(SdkLogin(OtherAccount, otherTicket), cancellation.Token);
                ReadWorldList(await otherLogin.Peer.ReadAsync(cancellation.Token), ports[1]);
                await otherLogin.Peer.SendAsync(new PacketWriter(2).U16(1).String("").String("").Build(), cancellation.Token);
                var redirect = ReadRedirect(await otherLogin.Peer.ReadAsync(cancellation.Token), 6, ports[1]);
                using var otherWorld = await OpenPeer(ports[1], cancellation.Token);
                var login = new PacketWriter(17100).Raw(redirect);
                for (var index = 0; index < 5; index++) login.String("");
                await otherWorld.Peer.SendAsync(login.Build(), cancellation.Token);
                Require((await otherWorld.Peer.ReadAsync(cancellation.Token)).SequenceEqual(CharacterPackets.SelectionAllowance(0)),
                    "Another account reused the previous owner's creation allowance.");
                ReadCharacters(await otherWorld.Peer.ReadAsync(cancellation.Token), []);
                CheckCompletion(await otherWorld.Peer.ReadAsync(cancellation.Token));
                await otherWorld.Peer.SendAsync(new PacketWriter(5749).U32(checked((uint)original.Id)).String("").Byte(0).Build(), cancellation.Token);
                await Closed(otherWorld.Peer, cancellation.Token);
            }

            var preserved = characters.List(legacyId).Single();
            Require(preserved.Id == original.Id && preserved.AccountId == original.AccountId
                && preserved.Slot == original.Slot && preserved.Name == original.Name
                && preserved.ClassId == original.ClassId && preserved.Appearance.SequenceEqual(original.Appearance),
                "Registering a password changed the existing account's character ownership or identity.");
            var captureDirectory = Path.Combine(workspace, "work", "captures");
            Require(!Directory.Exists(captureDirectory) || !Directory.EnumerateFiles(captureDirectory, "*", SearchOption.AllDirectories).Any(),
                "Rejected authentication payloads were archived with credentials.");
        }
        finally
        {
            cancellation.Cancel();
            try { if (running is not null) await running; }
            finally { Console.SetOut(previousOutput); Console.SetError(previousError); }
        }
        var logs = captured.ToString();
        foreach (var secret in secrets)
            Require(!logs.Contains(secret, StringComparison.Ordinal), "Authentication logs leaked a password or launcher ticket.");
    }

    private static async Task CheckCredentials(HttpClient http, CharacterStore characters, Character original, CancellationToken token)
    {
        await Error(http, "/api/accounts/login", Credentials(PrimaryAccount, PrimaryPassword),
            HttpStatusCode.Unauthorized, "password_not_set", token);
        using (var registered = await Post(http, "/api/accounts/register", Credentials(PrimaryAccount, PrimaryPassword), HttpStatusCode.OK, token))
        {
            Require(Status(registered) == "registered" && registered.RootElement.GetProperty("existingAccount").GetBoolean(),
                "Legacy registration did not report retaining an existing account.");
            NoSecrets(registered);
        }
        Require(characters.List(original.AccountId).Single().Id == original.Id, "Legacy registration moved an existing character.");
        await Error(http, "/api/accounts/register", Credentials(PrimaryAccount, IncorrectPassword),
            HttpStatusCode.Conflict, "duplicate_account", token);
        using (var registered = await Post(http, "/api/accounts/register", Credentials(OtherAccount, OtherPassword), HttpStatusCode.OK, token))
        {
            Require(Status(registered) == "registered" && !registered.RootElement.GetProperty("existingAccount").GetBoolean(),
                "Fresh registration incorrectly reported an existing identity.");
            NoSecrets(registered);
        }
        await Error(http, "/api/accounts/login", Credentials(PrimaryAccount, IncorrectPassword),
            HttpStatusCode.Unauthorized, "invalid_credentials", token);
        await Error(http, "/api/accounts/login", Credentials("MissingAccount3", PrimaryPassword),
            HttpStatusCode.Unauthorized, "invalid_credentials", token);
        foreach (var route in new[] { "/api/accounts/register", "/api/accounts/login" })
        {
            await Error(http, route, Credentials("bad-account", PrimaryPassword), HttpStatusCode.BadRequest, "invalid_account", token);
            await Error(http, route, Credentials(PrimaryAccount, "short"), HttpStatusCode.BadRequest, "invalid_password", token);
        }
    }

    private static async Task<string> Login(HttpClient http, string account, string password, ManualClock clock, CancellationToken token)
    {
        using var document = await Post(http, "/api/accounts/login", Credentials(account, password), HttpStatusCode.OK, token);
        Require(Status(document) == "authenticated", "Password authentication did not succeed.");
        var ticket = document.RootElement.GetProperty("token").GetString()!;
        Require(ticket.Length == 64 && ticket.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F'),
            "Launcher ticket is not the specified random 64-character hexadecimal credential.");
        var expiry = document.RootElement.GetProperty("expiresUtc").GetDateTimeOffset();
        Require(expiry > clock.GetUtcNow() && expiry <= clock.GetUtcNow().AddMinutes(10), "Launcher ticket has an incorrect expiry.");
        Require(!document.RootElement.TryGetProperty("password", out _), "Login response returned the password.");
        return ticket;
    }

    private static string Credentials(string account, string password) => JsonSerializer.Serialize(new { account, password });
    private static string? Status(JsonDocument document) => document.RootElement.GetProperty("status").GetString();

    private static async Task WaitForHealth(HttpClient http, CancellationToken token)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try
            {
                using var response = await http.GetAsync("/health", token);
                using var document = await Read(response, HttpStatusCode.OK, token);
                Require(Status(document) == "ready", "Authentication health endpoint is not ready.");
                return;
            }
            catch (HttpRequestException) when (attempt < 99) { await Task.Delay(20, token); }
        }
        throw new InvalidOperationException("Authentication endpoint did not start.");
    }

    private static async Task<JsonDocument> Post(HttpClient http, string route, string body, HttpStatusCode expected, CancellationToken token)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(route, content, token);
        return await Read(response, expected, token);
    }

    private static async Task Error(HttpClient http, string route, string body, HttpStatusCode expected, string? status, CancellationToken token)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(route, content, token);
        await CheckErrorResponse(response, expected, status, token);
    }

    private static async Task CheckErrorResponse(HttpResponseMessage response, HttpStatusCode expected, string? status, CancellationToken token)
    {
        using var document = await Read(response, expected, token);
        Require(!string.IsNullOrEmpty(Status(document)) && (status is null || Status(document) == status),
            "Authentication error response has an unexpected status.");
        NoSecrets(document);
    }

    private static async Task CheckForbidden(HttpResponseMessage response, CancellationToken token)
    {
        Require(response.StatusCode == HttpStatusCode.Forbidden, "Cross-origin or non-loopback Host request reached authentication.");
        Require((await response.Content.ReadAsByteArrayAsync(token)).Length == 0,
            "Forbidden request returned a credential-bearing or verbose response.");
    }

    private static async Task<JsonDocument> Read(HttpResponseMessage response, HttpStatusCode expected, CancellationToken token)
    {
        Require(response.StatusCode == expected, $"Authentication HTTP status differs: expected {(int)expected}, received {(int)response.StatusCode}.");
        Require(response.Content.Headers.ContentType?.MediaType == "application/json", "Authentication response is not JSON.");
        var body = await response.Content.ReadAsByteArrayAsync(token);
        Require(body.Length is > 0 and < 1024, "Authentication response exposed an oversized diagnostic or has no body.");
        var document = JsonDocument.Parse(body);
        Require(document.RootElement.ValueKind == JsonValueKind.Object, "Authentication response has no JSON object envelope.");
        return document;
    }

    private static void NoSecrets(JsonDocument document)
    {
        foreach (var field in new[] { "token", "password", "hash", "passwordHash", "salt", "passwordSalt" })
            Require(!document.RootElement.TryGetProperty(field, out _), "Non-login response exposed authentication material.");
    }

    private static byte[] SdkLogin(string account, string ticket) => new PacketWriter(8).String(account).String(ticket)
        .String("").String("").String("0").String("18.0.1.58").Build();

    private static async Task DeniedLogin(int port, byte[] request, CancellationToken token)
    {
        using var connection = await OpenLogin(port, token);
        await connection.Peer.SendAsync(request, token);
        await Closed(connection.Peer, token);
    }

    private static async Task Closed(Peer peer, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { await peer.ReadAsync(timeout.Token); }
        catch (EndOfStreamException) { return; }
        throw new InvalidOperationException("Rejected authentication received data instead of closing its connection.");
    }

    private static async Task<Connection> OpenLogin(int port, CancellationToken token)
    {
        var connection = await OpenPeer(port, token);
        try
        {
            Require((await connection.Peer.ReadAsync(token)).SequenceEqual(new byte[] { 3, 0, 0x33, 0x33, 0xE3, 0x40 }),
                "The native login-ready signal changed during password authentication.");
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }

    private static async Task<Connection> OpenPeer(int port, CancellationToken token)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, token);
            return new Connection(client, await Peer.OpenAsync(client.GetStream(), token));
        }
        catch { client.Dispose(); throw; }
    }

    private static void ReadWorldList(byte[] payload, int worldPort)
    {
        var reader = new PacketReader(payload);
        Require(reader.U16() == 5 && reader.U16() == 1 && reader.U16() == 1 && reader.String() == "Local Impact",
            "A valid launcher ticket did not produce the expected local World list.");
        reader.U32(); reader.String();
        Require(reader.U16() == worldPort, "Authenticated World list returned another endpoint.");
        reader.U32();
        Require(reader.U16() < 100 && reader.U16() == 1 && reader.U16() != 0, "Authenticated World is unavailable.");
        for (var index = 0; index < 4; index++) reader.U16();
        Require(reader.U16() == 1 && reader.Byte() == 0, "Authenticated World list framing changed.");
        reader.End();
    }

    private static byte[] ReadRedirect(byte[] payload, ushort message, int port)
    {
        var reader = new PacketReader(payload);
        Require(reader.U16() == message, "Authenticated character route returned an incorrect redirect.");
        var ticket = reader.Raw(22);
        reader.End();
        Require(ticket.AsSpan(8, 4).SequenceEqual(new byte[] { 127, 0, 0, 1 })
            && BinaryPrimitives.ReadUInt16LittleEndian(ticket.AsSpan(12)) == port,
            "Authenticated redirect left its expected loopback endpoint.");
        return ticket;
    }

    private static void ReadCharacters(byte[] payload, IReadOnlyList<Character> expected)
    {
        var reader = new PacketReader(payload);
        Require(reader.U16() == CharacterPackets.ListMessage && reader.Byte() == 0 && reader.Byte() == expected.Count,
            "Authenticated World leaked another account's character list.");
        foreach (var character in expected)
        {
            Require(reader.U32() == character.Id && reader.String() == character.Name, "Registered legacy account lost its original character ID or name.");
            reader.U16(); reader.U16(); reader.U32(); reader.U32(); reader.Byte(); reader.Byte();
            Require(reader.Byte() == 2 && reader.U32() == character.ClassId && reader.U32() == 0
                && reader.Raw(32).SequenceEqual(character.Appearance), "Legacy registration changed character class or appearance.");
            reader.Byte(); reader.Byte(); reader.U16(); reader.U16(); reader.U16();
        }
        reader.End();
    }

    private static void CheckCompletion(byte[] payload) =>
        Require(payload.SequenceEqual(CharacterPackets.Complete()), "Authenticated World did not complete its character selection list.");

    private static int[] ReservePorts(int count)
    {
        var listeners = Enumerable.Range(0, count).Select(_ => new TcpListener(IPAddress.Loopback, 0)).ToArray();
        try
        {
            foreach (var listener in listeners) listener.Start();
            return listeners.Select(listener => ((IPEndPoint)listener.LocalEndpoint).Port).ToArray();
        }
        finally { foreach (var listener in listeners) listener.Stop(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Connection(TcpClient client, Peer peer) : IDisposable
    {
        internal Peer Peer => peer;
        public void Dispose() => client.Dispose();
    }

    private sealed class ManualClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
        internal void Advance(TimeSpan elapsed) => utcNow += elapsed;
    }
}
