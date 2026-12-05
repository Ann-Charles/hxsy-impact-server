using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // This is an independent input/output ledger, never a copy of the saved PG
    // bag. A ground-to-bag pickup transfers existing output and creates none.
    private sealed class MixedRewardLedger(CharacterInitialProfile initial, ClientCharacterGrowthCatalog growth)
    {
        private readonly object gate = new();
        private readonly Dictionary<uint, MonsterRewardDefinition> targets = new();
        private readonly HashSet<uint> deaths = new();
        private readonly Dictionary<uint, (uint Template, int Quantity)> grounds = new();
        private readonly HashSet<uint> templates = new();
        private long bagAdded, purchased, pickedUp, expectedItems;
        private CharacterInitialProfile progress = initial;
        private string? qualificationFailure;
        private TaskCompletionSource changed = NewSignal();
        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
        private void Pulse() { var old = changed; changed = NewSignal(); old.TrySetResult(); }
        internal CharacterInitialProfile Progress { get { lock (gate) return progress; } }
        internal void Register(uint actor, MonsterRewardDefinition reward)
        {
            lock (gate)
            {
                Require(reward.NormalDrops.Count > 0
                    && reward.NormalDrops.All(drop => drop.Quantity == 1 && drop.Weight > 0)
                    && reward.NormalDrops.Sum(drop => drop.Weight) >= CandidateMonsterRewards.NormalDenominator,
                    "Mixed reward publication ledger requires qualified one-draw unit rewards with no weighted unawarded range; "
                    + "the shared strict upper-bound endpoint remains an explicitly unprovable empty-output case.");
                Require(targets.TryAdd(actor, reward),
                    "Mixed target reward identity/experience source was not qualified once.");
                foreach (var drop in reward.NormalDrops) templates.Add(drop.TemplateId);
            }
        }
        internal void Death(uint actor)
        {
            lock (gate)
            {
                Require(targets.TryGetValue(actor, out var target), "A real death has no previously qualified reward target.");
                if (!deaths.Add(actor)) return;
                if (target!.BaseExperience != 0)
                {
                    qualificationFailure = "Mixed native coverage gap: a positive-XP target actually died; its full current runtime/bonus reward ledger "
                        + "is not qualified by this zero-XP overflow matrix. This is not evidence of a persistence mismatch.";
                    Pulse(); return;
                }
                expectedItems++;
                Pulse();
            }
        }
        private void GrantCore(ulong amount)
        {
            if (amount == 0) return;
            var next = CharacterExperiencePolicy.Advance(progress.Level, progress.Experience, amount, growth.GetNormalExperienceRequired);
            progress = progress with { Level = next.Level, Experience = next.Experience };
        }
        internal void Grant(ulong amount) { lock (gate) { GrantCore(amount); Pulse(); } }
        internal void ObserveGround(uint actor, uint template, int quantity)
        {
            lock (gate)
            {
                Require(templates.Contains(template) && actor != 0 && quantity == 1,
                    "An owned native ground result does not belong to the independently qualified reward domain.");
                if (grounds.TryGetValue(actor, out var existing))
                    Require(existing == (template, quantity), "A repeated ground identity changed its fixed item.");
                else grounds.Add(actor, (template, quantity));
                Pulse();
            }
        }
        internal void ObserveBag(uint template, int quantity)
        { lock (gate) { if (templates.Contains(template)) { bagAdded += quantity; Pulse(); } } }
        internal void ObservePurchase(uint template, int quantity)
        { lock (gate) { if (templates.Contains(template)) { purchased += quantity; Pulse(); } } }
        internal void ObservePickup(uint template, int quantity)
        { lock (gate) { Require(templates.Contains(template), "Pickup lies outside the fixed reward domain."); pickedUp += quantity; Pulse(); } }
        internal (bool Complete, string Diagnostic, Task Changed, long Deaths, long Produced, long Expected) Read(ulong nativeXp)
        {
            lock (gate)
            {
                if (qualificationFailure is not null) throw new InvalidDataException(qualificationFailure);
                var produced = grounds.Values.Sum(value => (long)value.Quantity) + bagAdded - purchased - pickedUp;
                return (produced == expectedItems && nativeXp == progress.Experience,
                    $"deaths={deaths.Count}; expectedItems={expectedItems}; groundUnits={grounds.Values.Sum(value => value.Quantity)}; "
                    + $"bagAdded={bagAdded}; purchases={purchased}; pickups={pickedUp}; produced={produced}; "
                    + $"expectedLevel={progress.Level}; expectedXp={progress.Experience}; nativeXp={nativeXp}",
                    changed.Task, deaths.Count, produced, expectedItems);
            }
        }
        internal void NativeProgressChanged() { lock (gate) Pulse(); }
    }

    private sealed partial class Role
    {
        private void RegisterMixedRewardTarget(uint actor, MonsterRewardDefinition reward)
            => mixedRewards?.Register(actor, reward);
        private void ObserveMixedRewardDeath(uint actor) => mixedRewards?.Death(actor);
        internal void RecordMixedExperienceGrant(ulong amount) => mixedRewards!.Grant(amount);
        internal async Task WaitMixedRewardPublication()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            while (true)
            {
                (bool Complete, string Diagnostic, Task Changed, long Deaths, long Produced, long Expected) state;
                if (mixedProgressWork is { IsFaulted: true }) await mixedProgressWork;
                lock (mixedAssetGate) state = mixedRewards!.Read(Experience);
                if (state.Complete)
                {
                    mixedAssetReceipts.Enqueue(new { Kind = "reward-output-barrier", Character = Character.Id,
                        state.Deaths, state.Produced, state.Expected, Diagnostic = state.Diagnostic,
                        EmptyDrawBoundary = "The shared strict-upper-bound final roll has no native result receipt; absence is unproven, never a fabricated reward." });
                    return;
                }
                try { await state.Changed.WaitAsync(deadline.Token); }
                catch (OperationCanceledException error) when (deadline.IsCancellationRequested)
                {
                    throw new TimeoutException("Native reward output remains unproven before EOF; this is not proof of a persistence mismatch: "
                        + $"character={Character.Id}; {state.Diagnostic}; an empty weighted endpoint has no native completion receipt.", error);
                }
            }
        }
    }

    internal static Task MixedRewardLedgerFoundation()
    {
        var growth = new ClientCharacterGrowthCatalog(Resources());
        var ledger = new MixedRewardLedger(CharacterInitialProfile.Create(4), growth);
        var item = new ItemDefinition(1001, 999, 0, null, true, "unit drop");
        var reward = new MonsterRewardDefinition(77, 0, [new(item.Id, 1,
            CandidateMonsterRewards.NormalDenominator, InventoryItemFactory.CreateBase(item))], []);
        ledger.Register(1, reward); ledger.Death(1);
        Require(!ledger.Read(0).Complete, "A native death alone fabricated its reward completion.");
        ledger.ObserveGround(100, item.Id, 1); ledger.ObserveGround(100, item.Id, 1);
        Require(ledger.Read(0) is { Complete: true, Produced: 1 }, "Repeated AOI ground presentation duplicated reward output.");
        ledger.ObserveBag(item.Id, 1); ledger.ObservePickup(item.Id, 1);
        Require(ledger.Read(0) is { Complete: true, Produced: 1 }, "Ground pickup was counted as a second monster reward.");
        ledger.Register(2, reward); ledger.Death(2); ledger.ObserveBag(item.Id, 1);
        Require(ledger.Read(0) is { Complete: true, Deaths: 2, Produced: 2 },
            "A full bag's compatible automatic stack increase was not included in terminal accounting.");
        ledger.Grant(1);
        Require(!ledger.Read(0).Complete && ledger.Read(1).Complete,
            "Native experience was used as its own expected administrative grant.");
        ledger.Death(2); Require(ledger.Read(1).Complete, "One observed target death was counted twice.");
        ledger.ObserveBag(item.Id, 1);
        Require(!ledger.Read(1).Complete, "A duplicated reward item silently satisfied conservation.");
        var empty = new MixedRewardLedger(CharacterInitialProfile.Create(4), growth);
        empty.Register(3, reward); empty.Death(3);
        Require(!empty.Read(0).Complete, "A legal empty weighted endpoint was fabricated into native success.");
        return Task.CompletedTask;
    }
}
