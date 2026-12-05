using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class SessionTransitionTests
{
    private const string OwnerName = "TransitionOwner";
    private const string OtherName = "TransitionOther";
    private const string Password = "SyntheticTransitionPassword17!";

    internal static async Task Run()
    {
        var directory = Path.Combine("work", "tmp", "tests", "session-transition-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var characters = new CharacterStore(Path.Combine(directory, "transitions.db"));
        characters.Initialize();
        var accounts = new LocalAccountStore(characters.DatabasePath);
        var owner = accounts.Register(OwnerName, Password).AccountId!.Value;
        var other = accounts.Register(OtherName, Password).AccountId!.Value;
        var first = characters.Create(owner, 0, "切换测试甲", 4, new byte[32]);
        var second = characters.Create(owner, 1, "切换测试乙", 0x100000, new byte[32]);
        characters.Create(other, 0, "另一个账号", 8, new byte[32]);
        var inventory = new InventoryStore(characters.DatabasePath, Define);
        inventory.EnsureInitial(owner, first.Id, "transition-fixture", [new(0, 30)], [new(0, 0, 99001, 7)]);
        var authentication = new LocalAuthenticationService(accounts);
        var ports = ReservePorts();
        var clock = new ManualSceneClock();
        var scenes = new LocalSceneRegistry(2, id => id is 2 or 3
            ? new SceneMapData(id, "synthetic", $"S{id:000}", [], [], []) : null,
            map => map.MapClientId == 2 ? new ScenePoint(466.198f, 437.207f) : new ScenePoint(123.5f, 234.25f), clock: clock);
        var server = new LocalServer(new(directory, ports[0], ports[1], ports[2], ports[3]),
            characters, inventory, authentication: authentication, sceneTimeProvider: clock, sceneRegistry: scenes);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var output = Console.Out;
        var errorOutput = Console.Error;
        var logs = new StringWriter();
        var capture = TextWriter.Synchronized(logs);
        Console.SetOut(capture);
        Console.SetError(capture);
        Exception? failure = null;
        var running = server.RunAsync(timeout.Token);
        try
        {
            using var original = await OpenWorld(OwnerName);
            var initialList = await ReadList(original);
            AssertList(initialList, owner);
            using var oldZone = await Enter(original, first.Id);
            await Capability(original);
            var source = new ScenePoint(384.125f, 514.75f);
            await Move(oldZone, first.Id, source);
            inventory.Move(owner, first.Id, new(0, 0), new(0, 3));
            var savedInventory = inventory.Get(owner, first.Id);

            // The latest connection for the same account is deliberately NOT the
            // connection that issued this Zone ticket. Neither it nor another
            // account may receive the old connection's return-to-selection list.
            using var sameAccount = await OpenWorld(OwnerName);
            await ReadList(sameAccount);
            using var foreign = await OpenWorld(OtherName);
            AssertList(await ReadList(foreign), other);
            var oldActive = Active(first.Id);
            var oldTuple = ((ZoneSession Session, GameConnection Connection))oldActive;
            var oldConnectionId = ActiveConnectionId(first.Id);
            await BeginExit(oldZone, first.Id);
            Require(Equals(Active(first.Id), oldActive) && !oldTuple.Session.SessionExitRequested,
                "Preparing a countdown released the active lease before confirmation.");
            await Quiet(original);
            await oldZone.Send(new PacketWriter(SessionExitRequests.CancelMessage).Build(), timeout.Token);
            Require((await oldZone.Read(timeout.Token)).SequenceEqual(SessionExitPackets.Cancellation()),
                "Cancel did not return the native empty S23117.");
            clock.Advance(TimeSpan.FromSeconds(11));
            await oldZone.Send(ConfirmExit(), timeout.Token);
            await Quiet(oldZone);
            await Quiet(original);
            Require(Equals(Active(first.Id), oldActive) && !oldTuple.Session.SessionExitRequested,
                "A canceled countdown completed or published a World transition.");
            await Move(oldZone, first.Id, source);

            await oldZone.SendBatch([Exit(first.Id), Exit(first.Id)], timeout.Token);
            Require((await oldZone.Read(timeout.Token)).SequenceEqual(SessionExitPackets.Countdown()),
                "Repeated prepare did not produce exactly one native countdown.");
            Require(Equals(Active(first.Id), oldActive) && !oldTuple.Session.SessionExitRequested,
                "Repeated prepare ended the active Zone before its native C80.");
            clock.Advance(TimeSpan.FromSeconds(10));
            // A committed level/secondary update must be reflected on the original World's return list.
            using (var db = BusinessDatabase.Open(characters.DatabasePath))
            {
                using var command = db.CreateCommand();
                command.CommandText = "UPDATE character_progress SET level=37,secondary_class_mask=2 WHERE character_id=$id;";
                command.Parameters.AddWithValue("$id", first.Id);
                Require(command.ExecuteNonQuery() == 1, "Return-list progress fixture was not written.");
            }
            await oldZone.SendBatch([ConfirmExit(), ConfirmExit()], timeout.Token);
            AssertList(await ReadSelectionReturn(original), owner);
            await Quiet(oldZone);
            Require(!oldTuple.Connection.IsClosed && ActiveCount() == 0,
                "Publishing the World list closed the detached transport or retained its gameplay lease.");

            var hotbars = new HotbarStore(characters.DatabasePath);
            var savedHotbars = hotbars.Get(owner, first.Id).SelectMany(values => values).ToArray();
            // Old frames are read and discarded, not routed into the disposed
            // session, rejected with a wire ACK or allowed to mutate persistence.
            await oldZone.SendBatch([Exit(first.Id),
                ConfirmExit(),
                new PacketWriter(HotbarPackets.UpdateMessage).U16(0).U16(0).Raw(new byte[8]).Build(),
                new PacketWriter(InventoryRequests.DiscardMessage).U16(0).U16(3).U16(0).U16(1).Build(),
                Movement(new(601, 702))], timeout.Token);
            await Quiet(oldZone);
            Require(!oldTuple.Connection.IsClosed
                && savedHotbars.SequenceEqual(hotbars.Get(owner, first.Id).SelectMany(values => values)),
                "Late detached requests closed the old transport or changed hotbar state.");
            await Quiet(original);
            await Quiet(sameAccount);
            await Quiet(foreign);
            Require(new CharacterLocationStore(characters.DatabasePath).Get(owner, first.Id)?.Position == source,
                "Return to selection did not persist its final source-confirmed position.");
            EqualInventory(savedInventory, inventory.Get(owner, first.Id));

            // Fresh list completion must follow its list without a concurrent
            // ordinary World reply inserted between the two stages.
            await original.Send(new PacketWriter(38752).Build(), timeout.Token);
            AssertList(await ReadList(original), owner);
            using var resumed = await Enter(original, first.Id, source);
            await Capability(original);
            var newActive = Active(first.Id);
            Require(!Equals(oldActive, newActive), "Re-entry retained its old Zone connection.");
            // Deterministically simulate a late old finally after a new native
            // TCP connection has registered, instead of relying on scheduling.
            var release = typeof(LocalServer).GetMethod("ReleaseZone", BindingFlags.Instance | BindingFlags.NonPublic)!;
            release.Invoke(server, [first.Id, oldConnectionId, oldTuple.Session, oldTuple.Connection]);
            Require(Equals(Active(first.Id), newActive) && ActiveConnectionId(first.Id) != oldConnectionId,
                "A late old close removed the replacement Zone view or character lease.");
            oldZone.Dispose();
            await WaitUntil(() => oldTuple.Connection.IsClosed);
            Require(Equals(Active(first.Id), newActive), "Client close of the detached transport removed its replacement lease.");
            await Move(resumed, first.Id, new(389.5f, 520.25f));
            EqualInventory(savedInventory, inventory.Get(owner, first.Id));

            // Exit and a normal list request arrive on independent TCP streams.
            // Either operation may win, but each List/Complete pair is intact.
            await BeginExit(resumed, first.Id);
            clock.Advance(TimeSpan.FromSeconds(10));
            await Task.WhenAll(resumed.Send(ConfirmExit(), timeout.Token),
                original.Send(new PacketWriter(38752).Build(), timeout.Token));
            var firstReturnPacket = await original.Read(timeout.Token);
            if (Id(firstReturnPacket) == SessionExitPackets.WorldTransitionMessage)
            {
                AssertTransition(firstReturnPacket);
                AssertList(await ReadList(original), owner);
                AssertList(await ReadList(original), owner);
            }
            else
            {
                AssertList(await ReadList(original, firstReturnPacket), owner);
                AssertList(await ReadSelectionReturn(original), owner);
            }
            await CloseDetached(resumed);
            using var disconnected = await Enter(original, first.Id, new(389.5f, 520.25f));

            // Closing the ticket's World must not reroute its eventual exit to
            // the other authenticated World socket belonging to that account.
            original.Dispose();
            await WaitUntil(() => WorldCount() == 2);
            await CompleteExit(disconnected, first.Id);
            await Closed(disconnected);
            await Quiet(sameAccount);
            await Quiet(foreign);
            using var replacement = await Enter(sameAccount, first.Id, new(389.5f, 520.25f));
            await CompleteExit(replacement, first.Id);
            AssertList(await ReadSelectionReturn(sameAccount), owner);
            await CloseDetached(replacement);

            // Selecting a different owned character also reconstructs the Zone
            // while an unrelated account cannot select the owner's character.
            using var otherCharacter = await Enter(sameAccount, second.Id);
            await CompleteExit(otherCharacter, second.Id);
            AssertList(await ReadSelectionReturn(sameAccount), owner);
            await CloseDetached(otherCharacter);

            // Cross-map admission reuses the proven World selection transition;
            // old Zone frames cannot restore the prior checkpoint after commit.
            using (var travelling = await Enter(sameAccount, first.Id))
            {
                await travelling.Send(new PacketWriter(GmChatPackets.RequestMessage).String("gm map 999").Build(), timeout.Token);
                Require(Id(await travelling.Read(timeout.Token)) == GmChatPackets.ReplyMessage && ActiveCount() == 1,
                    "Unavailable map exited the current world or returned a fake success.");
                await travelling.Send(new PacketWriter(GmChatPackets.RequestMessage).String("gm map 3").Build(), timeout.Token);
                Require(Id(await travelling.Read(timeout.Token)) == GmChatPackets.ReplyMessage, "Map travel feedback missing.");
                AssertList(await ReadSelectionReturn(sameAccount, 3), owner);
                var destination = new CharacterLocationStore(characters.DatabasePath).Get(owner, first.Id)!;
                Require(destination.BelongsTo(3, new("S003")) && destination.Position == new ScenePoint(123.5f, 234.25f),
                    "Old scene disposal overwrote the committed destination.");
                await travelling.Send(Movement(new(601, 702)), timeout.Token);
                await Quiet(travelling);
                Require(new CharacterLocationStore(characters.DatabasePath).Get(owner, first.Id) == destination,
                    "Late old-map movement changed the destination checkpoint.");
                await CloseDetached(travelling);
            }
            using (var arrived = await Enter(sameAccount, first.Id, new(123.5f, 234.25f), 3))
            {
                Require(scenes.Get(3).Definition.World.Snapshot().Actors.Any(a => a.ActorId == first.Id)
                    && !scenes.Get(2).Definition.World.Snapshot().Actors.Any(a => a.ActorId == first.Id),
                    "Re-entry registered the player in the old map or both maps.");
                await arrived.Send(new PacketWriter(GmChatPackets.RequestMessage).String("gm map 2").Build(), timeout.Token);
                Require(Id(await arrived.Read(timeout.Token)) == GmChatPackets.ReplyMessage, "Return-map feedback missing.");
                AssertList(await ReadSelectionReturn(sameAccount), owner);
                await CloseDetached(arrived);
            }

            // A valid unconsumed ticket becomes stale when its issuing World
            // chooses another character. Reject it before registering a lease.
            var staleTicket = await SelectTicket(sameAccount, first.Id);
            var currentTicket = await SelectTicket(sameAccount, second.Id);
            using (var stale = await Transport.Open(ports[2], timeout.Token))
            {
                await stale.Send(new PacketWriter(56142).Raw(staleTicket).Build(), timeout.Token);
                await Closed(stale);
            }
            Require(ActiveCount() == 0, "A stale selection ticket registered an unwanted Zone lease.");
            using (var currentSelection = await EnterTicket(currentTicket, second.Id))
            {
                await CompleteExit(currentSelection, second.Id);
                AssertList(await ReadSelectionReturn(sameAccount), owner);
                await CloseDetached(currentSelection);
            }

            using (var closingWorld = await OpenWorld(OwnerName))
            {
                await ReadList(closingWorld);
                var closedOwnerTicket = await SelectTicket(closingWorld, first.Id);
                closingWorld.Dispose();
                await WaitUntil(() => WorldCount() == 2);
                using var orphan = await Transport.Open(ports[2], timeout.Token);
                await orphan.Send(new PacketWriter(56142).Raw(closedOwnerTicket).Build(), timeout.Token);
                await Closed(orphan);
                Require(ActiveCount() == 0, "A closed World ticket attached to another connection of the same account.");
                await Quiet(sameAccount);
                await Quiet(foreign);
            }
            await foreign.Send(Select(first.Id), timeout.Token);
            await Closed(foreign);
            EqualInventory(savedInventory, inventory.Get(owner, first.Id));

            // A same-character selection waits for the exact return marker while
            // cleanup and wire drain run outside the World gate. Hold the local
            // view gate to make that reservation interval deterministic.
            using var racingWorld = await OpenWorld(OwnerName);
            await ReadList(racingWorld);
            using var racingZone = await Enter(racingWorld, first.Id);
            var racingActive = ((ZoneSession Session, GameConnection Connection))Active(first.Id);
            var runtime = (ZoneSceneRuntime)typeof(ZoneSession).GetField("scene",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(racingActive.Session)!;
            var sceneGate = (SemaphoreSlim)typeof(ZoneSceneRuntime).GetField("updateGate",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
            var worldDictionary = typeof(LocalServer).GetField("worlds",
                BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            var worldValues = (System.Collections.IEnumerable)worldDictionary.GetType().GetProperty("Values")!.GetValue(worldDictionary)!;
            var racingState = worldValues.Cast<object>().Single(value =>
                Equals(value.GetType().GetProperty("SelectedCharacter")!.GetValue(value), first.Id));
            var worldGate = (SemaphoreSlim)racingState.GetType().GetProperty("Gate")!.GetValue(racingState)!;
            var selectionReturnField = racingState.GetType().GetField("SelectionReturn")!;
            await BeginExit(racingZone, first.Id);
            clock.Advance(TimeSpan.FromSeconds(10));
            await sceneGate.WaitAsync(timeout.Token);
            try
            {
                await racingZone.Send(ConfirmExit(), timeout.Token);
                await WaitUntil(() => racingActive.Session.SessionExitRequested);
                await Quiet(racingWorld);
                var reserved = selectionReturnField.GetValue(racingState) as TaskCompletionSource;
                Require(reserved is not null && !reserved.Task.IsCompleted && Equals(Active(first.Id), racingActive),
                    "Exit cleanup lost its exact World return reservation or replaced the active gameplay lease.");
                Require(await worldGate.WaitAsync(0, timeout.Token),
                    "Exit cleanup retained the World gate while waiting for the scene or connection drain.");
                worldGate.Release();
                await racingWorld.Send(Select(first.Id), timeout.Token);
                await Quiet(racingWorld);
                Require(Equals(Active(first.Id), racingActive)
                    && ReferenceEquals(selectionReturnField.GetValue(racingState), reserved) && !reserved!.Task.IsCompleted,
                    "Concurrent same-character selection bypassed the pending return marker or replaced a lease during old cleanup.");
            }
            finally { sceneGate.Release(); }
            AssertList(await ReadSelectionReturn(racingWorld), owner);
            var racingRedirect = new PacketReader(await racingWorld.Read(timeout.Token));
            Require(racingRedirect.U16() == 56472,
                "The queued same-character selection did not follow the complete old World transition.");
            var racingTicket = racingRedirect.Raw(22); racingRedirect.End();
            using var racingReplacement = await EnterTicket(racingTicket, first.Id);
            Require(!Equals(Active(first.Id), racingActive),
                "Concurrent selection did not establish a fresh usable Zone lease.");
            await CloseDetached(racingZone);
            await Move(racingReplacement, first.Id, new(395, 525));
            await CompleteExit(racingReplacement, first.Id);
            AssertList(await ReadSelectionReturn(racingWorld), owner);
            await CloseDetached(racingReplacement);
            EqualInventory(savedInventory, inventory.Get(owner, first.Id));

            // Timer-produced migration wakes the existing RC4 read without a
            // client request; the original World still owns cleanup and reentry.
            using var automaticZone = await Enter(racingWorld, first.Id);
            var automatic = ((ZoneSession Session, GameConnection Connection))Active(first.Id);
            using (var db = BusinessDatabase.Open(characters.DatabasePath))
            using (var tx = db.BeginTransaction())
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO character_scene_transfers(character_id,map_id,area_id,entry_event_id,instance_id) VALUES($c,3,1,0,0);";
                cmd.Parameters.AddWithValue("$c", first.Id); cmd.ExecuteNonQuery(); tx.Commit();
            }
            new CharacterLocationStore(characters.DatabasePath).Save(owner, first.Id,
                new(3, "S003", 0, new(123.5f, 234.25f), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            typeof(ZoneSession).GetMethod("ProtectCommittedTransfer", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(automatic.Session, null);
            Require((await racingWorld.Read(timeout.Token)).SequenceEqual(SessionExitPackets.WorldMapTransition(1, (uint)first.Id, 3)),
                "Automatic transfer did not wake the pending native read or use the migration branch.");
            AssertList(await ReadList(racingWorld), owner);
            Require(ActiveCount() == 0 && !automatic.Connection.IsClosed, "Automatic transfer retained gameplay or canceled its pending transport read.");
            using var automaticReplacement = await Enter(racingWorld, first.Id, new(123.5f, 234.25f), 3);
            await CloseDetached(automaticZone);
            await Move(automaticReplacement, first.Id, new(124, 235));
            await CompleteExit(automaticReplacement, first.Id);
            AssertList(await ReadSelectionReturn(racingWorld, 3), owner);
            await CloseDetached(automaticReplacement);
        }
        catch (Exception error) { failure = error; }
        finally
        {
            await timeout.CancelAsync();
            await running;
            Console.SetOut(output);
            Console.SetError(errorOutput);
        }
        if (failure is not null)
        {
            output.WriteLine(logs.ToString());
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        async Task<Transport> OpenWorld(string loginName)
        {
            var ticket = authentication.AuthenticateAndIssue(loginName, Password).Token
                ?? throw new InvalidOperationException("Synthetic launcher authentication failed.");
            using var login = await Transport.Open(ports[0], timeout.Token);
            Require(Id(await login.Read(timeout.Token)) == 3, "Login ready missing.");
            await login.Send(new PacketWriter(8).String(loginName).String(ticket).String("").String("")
                .String("0").String("18.0.1.58").Build(), timeout.Token);
            Require(Id(await login.Read(timeout.Token)) == 5, "Authentication did not return worlds.");
            await login.Send(new PacketWriter(2).U16(1).String("").String("").Build(), timeout.Token);
            var redirect = new PacketReader(await login.Read(timeout.Token));
            Require(redirect.U16() == 6, "World redirect missing.");
            var worldTicket = redirect.Raw(22); redirect.End();
            var world = await Transport.Open(ports[1], timeout.Token);
            var request = new PacketWriter(17100).Raw(worldTicket);
            for (var index = 0; index < 5; index++) request.String("");
            await world.Send(request.Build(), timeout.Token);
            return world;
        }

        async Task<byte[]> ReadList(Transport world, byte[]? firstPacket = null)
        {
            var list = firstPacket ?? await world.Read(timeout.Token);
            Require(Id(list) == CharacterPackets.SelectionAllowanceMessage && list.Length == 6
                && BinaryPrimitives.ReadUInt16LittleEndian(list.AsSpan(4)) == 0,
                "Selection did not send creation allowance before its list.");
            list = await world.Read(timeout.Token);
            Require(Id(list) == CharacterPackets.ListMessage && list[2] == 0, "Fresh selection list missing.");
            Require((await world.Read(timeout.Token)).SequenceEqual(CharacterPackets.Complete()),
                "World response interleaved with selection list completion.");
            return list;
        }

        void AssertTransition(byte[] packet, ushort mapId = 2) => Require(packet.Length == 14
            && packet.SequenceEqual(SessionExitPackets.WorldSelectionTransition(1, mapId)),
            "Native World transition is missing, has the wrong map identity or arrived out of sequence.");

        async Task<byte[]> ReadSelectionReturn(Transport world, ushort mapId = 2)
        {
            AssertTransition(await world.Read(timeout.Token), mapId);
            return await ReadList(world);
        }

        async Task BeginExit(Transport zone, long characterId)
        {
            await zone.Send(Exit(characterId), timeout.Token);
            Require((await zone.Read(timeout.Token)).SequenceEqual(SessionExitPackets.Countdown()),
                "C25499 did not start the native countdown S41293.");
        }

        async Task CompleteExit(Transport zone, long characterId)
        {
            await BeginExit(zone, characterId);
            clock.Advance(TimeSpan.FromSeconds(10));
            await zone.Send(ConfirmExit(), timeout.Token);
        }

        void AssertList(byte[] packet, long accountId) => Require(packet.SequenceEqual(CharacterPackets.List(
            characters.List(accountId), value => inventory.Get(accountId, value.Id), inventory.GetDefinition,
            new CharacterProgressStore(characters.DatabasePath).ReadListProgress)),
            "Refreshed selection list reused stale progress/inventory or another account's characters.");

        async Task<Transport> Enter(Transport world, long characterId, ScenePoint? expectedPoint = null, ushort mapId = 2)
            => await EnterTicket(await SelectTicket(world, characterId), characterId, expectedPoint, mapId);

        async Task<byte[]> SelectTicket(Transport world, long characterId)
        {
            await world.Send(Select(characterId), timeout.Token);
            var redirect = new PacketReader(await world.Read(timeout.Token));
            Require(redirect.U16() == 56472, "Selection did not issue a fresh Zone ticket.");
            var ticket = redirect.Raw(22); redirect.End();
            return ticket;
        }

        async Task<Transport> EnterTicket(byte[] ticket, long characterId, ScenePoint? expectedPoint = null, ushort mapId = 2)
        {
            var zone = await Transport.Open(ports[2], timeout.Token);
            await zone.Send(new PacketWriter(56142).Raw(ticket).Build(), timeout.Token);
            Require(Id(await zone.Read(timeout.Token)) == 12767, "Zone re-entry was rejected or retained an active old lease.");
            await zone.Send(new PacketWriter(43672).Build(), timeout.Token);
            var preparation = new PacketReader(await zone.Read(timeout.Token));
            Require(preparation.U16() == 28745 && preparation.U16() == mapId, "Re-entry scene preparation missing or wrong map identity.");
            preparation.U16(); preparation.Byte();
            var point = new ScenePoint(BitConverter.UInt32BitsToSingle(preparation.U32()),
                BitConverter.UInt32BitsToSingle(preparation.U32()));
            if (expectedPoint is not null) Require(point == expectedPoint, "Re-entry lost the saved position.");
            foreach (var request in ZoneInitializationPackets.RequestSequence)
            {
                await zone.Send(new PacketWriter(request).Build(), timeout.Token);
                Require(Id(await zone.Read(timeout.Token)) == ZoneInitializationPackets.ResponseMessage(request),
                    "Re-entry changed native initialization ordering.");
            }
            await zone.Send(new PacketWriter(15433).Build(), timeout.Token);
            while (Id(await zone.Read(timeout.Token)) != 55735) { }
            // The shared scene now publishes the owned actor's baseline speed after
            // migration. Consume and validate it before expecting movement replies.
            var ownSpeed = new PacketReader(await zone.Read(timeout.Token));
            Require(ownSpeed.U16() == ActorStatePackets.PropertyAbsoluteMessage
                && ownSpeed.U32() == characterId,
                "Re-entry own-player speed is missing or belongs to another character.");
            Require(ownSpeed.U16() == ActorStatePackets.MovementSpeedProperty
                && float.IsFinite(BitConverter.UInt32BitsToSingle(ownSpeed.U32())) && ownSpeed.Byte() == 0,
                "Re-entry own-player speed has invalid framing.");
            ownSpeed.End();
            return zone;
        }

        async Task Capability(Transport world)
        {
            await world.Send(new PacketWriter(GlobalPropertyPackets.PropertiesRequest).Build(), timeout.Token);
            Require((await world.Read(timeout.Token)).SequenceEqual(GlobalPropertyPackets.InitialCapabilities()),
                "Re-entry did not reset and preserve the complete global capability map.");
        }

        async Task Move(Transport zone, long characterId, ScenePoint point)
        {
            await zone.Send(Movement(point), timeout.Token);
            var acknowledgementBytes = await zone.Read(timeout.Token);
            var acknowledgement = new PacketReader(acknowledgementBytes);
            Require(acknowledgement.U16() == MovementPackets.PositionAcknowledgementMessage
                && acknowledgement.U32() == characterId, $"Replacement Zone movement lease was not usable; message={Id(acknowledgementBytes)}.");
        }

        async Task Closed(Transport transport)
        {
            try { await transport.Read(timeout.Token); }
            catch (EndOfStreamException) { return; }
            // Windows sends RST when the duplicate queued request is discarded
            // while closing. Both EOF and this reset prove that socket ended.
            catch (IOException error) when (error.InnerException is SocketException socket
                && socket.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted)
            { return; }
            throw new InvalidOperationException("Exited or unauthorized connection remained open or emitted extra gameplay replies.");
        }

        async Task Quiet(Transport transport)
        {
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            quiet.CancelAfter(100);
            try { await transport.Read(quiet.Token); }
            catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { return; }
            throw new InvalidOperationException("Selection was published twice or routed to an unrelated World connection.");
        }

        async Task CloseDetached(Transport transport)
        {
            await Quiet(transport);
            transport.Dispose();
        }

        object Active(long characterId)
        {
            var dictionary = typeof(LocalServer).GetField("activeZones", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            return dictionary.GetType().GetProperty("Item")!.GetValue(dictionary, [characterId])!;
        }

        long ActiveConnectionId(long characterId)
        {
            var dictionary = typeof(LocalServer).GetField("activeZoneCharacters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            return (long)dictionary.GetType().GetProperty("Item")!.GetValue(dictionary, [characterId])!;
        }

        int ActiveCount()
        {
            var dictionary = typeof(LocalServer).GetField("activeZoneCharacters", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            return (int)dictionary.GetType().GetProperty("Count")!.GetValue(dictionary)!;
        }

        int WorldCount()
        {
            var dictionary = typeof(LocalServer).GetField("worlds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server)!;
            return (int)dictionary.GetType().GetProperty("Count")!.GetValue(dictionary)!;
        }

        async Task WaitUntil(Func<bool> condition)
        {
            while (!condition()) await Task.Delay(10, timeout.Token);
        }
    }

    private static ItemDefinition? Define(uint id) => id == 99001 ? new(id, 20, 0, null, false, "合成保存物品") : null;
    private static byte[] Exit(long id) => new PacketWriter(SessionExitRequests.RequestMessage).U32(checked((uint)id)).Byte(1).U32(uint.MaxValue).Build();
    private static byte[] ConfirmExit() => new PacketWriter(SessionExitRequests.ConfirmMessage).U16(0).Build();
    private static byte[] Select(long id) => new PacketWriter(5749).U32(checked((uint)id)).String("").Byte(0).Build();
    private static byte[] Movement(ScenePoint point) => new PacketWriter(MovementRequests.MoveMessage)
        .U32(BitConverter.SingleToUInt32Bits(point.X)).U32(BitConverter.SingleToUInt32Bits(point.Y))
        .U32(BitConverter.SingleToUInt32Bits(point.X + 2)).U32(BitConverter.SingleToUInt32Bits(point.Y + 2))
        .U16(0).U16(0).U16(0).U32(0).Build();
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);

    private static void EqualInventory(InventorySnapshot expected, InventorySnapshot actual) => Require(
        expected.Containers.SequenceEqual(actual.Containers) && expected.Items.SequenceEqual(actual.Items),
        "Session transition changed persistent inventory instances, quantities, slots or qualities.");

    private static int[] ReservePorts()
    {
        var listeners = Enumerable.Range(0, 4).Select(_ => new TcpListener(IPAddress.Loopback, 0)).ToArray();
        try
        {
            foreach (var listener in listeners) listener.Start();
            return listeners.Select(listener => ((IPEndPoint)listener.LocalEndpoint).Port).ToArray();
        }
        finally { foreach (var listener in listeners) listener.Stop(); }
    }

    private sealed class ManualSceneClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        internal void Advance(TimeSpan value) => Interlocked.Add(ref timestamp, value.Ticks);
    }

    private sealed class Transport(TcpClient client, Peer peer) : IDisposable
    {
        internal static async Task<Transport> Open(int port, CancellationToken token)
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, token);
            return new(client, await Peer.OpenAsync(client.GetStream(), token));
        }
        internal Task Send(byte[] packet, CancellationToken token) => peer.SendAsync(packet, token);
        internal Task<byte[]> Read(CancellationToken token) => peer.ReadAsync(token);
        internal async Task SendBatch(byte[][] packets, CancellationToken token)
        {
            // One peer serializes its RC4 stream; do not issue concurrent writes.
            foreach (var packet in packets) await peer.SendAsync(packet, token);
        }
        public void Dispose() => client.Dispose();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
