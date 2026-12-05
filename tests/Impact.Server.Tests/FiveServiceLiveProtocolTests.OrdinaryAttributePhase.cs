using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // Pure phase-clock reproduction of the real retained account's C31053
    // failure. No account, character, database row or service is created here.
    internal static Task OrdinaryAttributePhaseRepro()
    {
        var resources=Resources();
        var scenes=new ClientSceneCatalog(resources.DatabasePath,resources.GameSha256,resources.PackageIndexSha256);
        var definition=scenes.GetMap(2)!.Biology.First(p => p.BiologyClientId==40329).Definition;
        Require(SceneBiologyPlayerCombatProfile.TryCreate(definition,out var targetProfile,out var reason),
            "Current target combat definition unavailable: "+reason);
        foreach(var advanceFrame in new[] {false,true})
        {
            var clock=new OrdinaryPhaseClock();
            var initial=CharacterInitialProfile.Create(4);
            Require(ClientPlayerOrdinaryCombatCatalog.TryGetStarterAttacker(initial,out var cache,out var attacker,out reason),
                "Phase input offensive core unavailable: "+reason);
            Require(PlayerCombatCacheSnapshot.TryCreate(initial,out var defensive),"Phase defensive core unavailable.");
            var world=new SharedSceneInstance(new("ordinary-attribute-phase"),
                [new(1,definition.ClientId,new(0,0),IsOffensiveTarget:true,InitialMaxHp:1000,
                    InitialLevel:checked((byte)targetProfile!.Attributes.Level)) { TargetCombatProfile=targetProfile }],clock,
                combatRandom:new OrdinaryPhaseRandom());
            var player=world.RegisterPlayer(1,1,new(0,0),initial.CurrentHp,initial.MaxHp,
                combatCache:defensive,offensiveCache:cache);
            var targetId=world.Snapshot().Actors.Single(a => a.Kind==SceneActorKind.Biology).ActorId;
            Require(world.TryGetBiologyCombatTarget(player,targetId,out var target),"Phase target missing.");
            var factory=new PlayerAttributeFactory(player.ActorId,
                PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
            factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(initial));
            Require(world.BindPlayerAttributeFactory(player,factory),"Phase factory bind failed.");
            var source=world.PlayerBuffAttributeSource(player,BuffAttributeProducer.ItemRecovery,"phase-expiry-boundary")!;
            Require(world.ApplyPlayerBuffAttributeSnapshot(player,BuffAttributeProducer.ItemRecovery,1,
                [new(source,[factory.Create(source,0,"movement.rate",10,
                    new(AttributeMerge.Add,"phase clock contribution"),clock.GetUtcNow()+TimeSpan.FromSeconds(1))])]),
                "Phase producer source publication failed.");
            var before=world.ReadPlayerAttributes(player)!;
            world.UseScheduledSnapshots();
            var timeline=new MotionTimelineDefinition("phase",1020,2,"phase","phase",1,[],
                [new(.4f,"hit","phase",1,[]),new(1,"end","phase",2,[])],
                "phase","phase",1,"phase","phase");
            var slices=CandidateOrdinaryAttackTiming.CreateSlices(new(0,0,0,20,20),timeline,TimeSpan.Zero,
                CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
            var profile=new ScenePlayerOrdinaryAttackProfile(attacker!,slices,20,5,"phase-clock-input",cache!);
            var reservation=world.TryReserveMapAction(Guid.NewGuid(),player,[new(targetId,target!.Incarnation)])
                ?? throw new InvalidDataException("Phase reservation failed.");
            Require(world.PreflightMapOrdinary(reservation,target,targetProfile.Attributes,profile) is null,
                "Phase preflight rejected before its resource boundary.");
            var trigger=world.PrepareMapOrdinaryTrigger(reservation);
            ScenePlayerOrdinaryAttackPlan? plan=null;
            reservation.Install(() =>
            {
                world.CommitMapOrdinaryTrigger(trigger);
                var error=world.TryBeginPlayerOrdinaryAttack(player,target,targetProfile.Attributes,profile,() =>
                {
                    clock.Advance(TimeSpan.FromSeconds(1.1));
                    if(advanceFrame)
                    {
                        Exception? failure=null;
                        var mapThread=new Thread(() => { try { world.AdvanceScheduledFrame(); } catch(Exception error) { failure=error; } });
                        mapThread.Start(); mapThread.Join();
                        if(failure is not null) throw new InvalidDataException("Independent Map phase advancement failed.",failure);
                    }
                    return new(true,initial,"actual-resource-phase-elapsed");
                },out plan,preparedTrigger:trigger);
                Require(error is null && plan is not null,"Phase finalize rejected: "+error);
                return true;
            });
            reservation.ConfirmCompletion();
            Require(!world.IsMapActionReserved(player),"Successful phase left its original root retained.");
            var current=world.ReadPlayerAttributes(player)!;
            var at=clock.Origin+world.Snapshot().Elapsed;
            Require(current.IsValidAt(at) && current.Channels.ContainsKey("movement.rate")==!advanceFrame,
                $"The published actor frame does not match its actual committed Map phase: advanced={advanceFrame},at={at:O},"
                +$"from={current.ValidFrom:O},until={current.ValidUntil:O},hasRate={current.Channels.ContainsKey("movement.rate")}.");
            world.AdvanceScheduledFrame();
            current=world.ReadPlayerAttributes(player)!;
            Require(current.IsValidAt(clock.Origin+world.Snapshot().Elapsed)
                && !current.Channels.ContainsKey("movement.rate"),"Real scheduled expiry did not remove its contribution.");
            var expiredRejected=false;
            try { CombatDamageCalculator.ValidatePlayerMeleeAttributes(new(before,new(),clock.GetUtcNow())); }
            catch(InvalidDataException error) when(error.Message.StartsWith("combat-attribute-snapshot-unavailable-or-expired"))
            { expiredRejected=true; }
            Require(expiredRejected,"An expired snapshot passed the unchanged validity fence.");
            Console.WriteLine($"ordinary attribute phase PASS: frameAdvancedDuringResources={advanceFrame}; originalRootCompleted; expiryFenceRetained.");
        }
        return Task.CompletedTask;
    }
    private sealed class OrdinaryPhaseClock : TimeProvider
    {
        internal DateTimeOffset Origin { get; }=new(2026,10,18,0,0,0,TimeSpan.Zero);
        private long timestamp;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>timestamp;
        public override DateTimeOffset GetUtcNow()=>Origin+TimeSpan.FromTicks(timestamp);
        internal void Advance(TimeSpan value)=>timestamp+=value.Ticks;
    }
    private sealed class OrdinaryPhaseRandom : ICandidateOrdinaryMeleeRandom
    { public int Next(int upperBound)=>0; }
}
