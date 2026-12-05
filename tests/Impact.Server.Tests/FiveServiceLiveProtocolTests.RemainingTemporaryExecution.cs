using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // A closed union of three separately qualified current families. No caller
    // can provide a predicate, registration value, or arbitrary bypass flag.
    private sealed record RemainingTemporaryExecutionQualification(
        RemainingBookQueueQualification? BookQueue, RemainingLanceChoiceQualification? PairedMarkers,
        RemainingResonanceChoiceQualification? ResonanceOrderedNotes = null)
    {
        public string Kind => BookQueue is not null && PairedMarkers is null && ResonanceOrderedNotes is null ? "book-resource-queue-tail"
            : BookQueue is null && PairedMarkers is not null && ResonanceOrderedNotes is null ? "lance-paired-markers"
            : BookQueue is null && PairedMarkers is null && ResonanceOrderedNotes is not null ? "resonance-ordered-notes"
            : "invalid-temporary-family";
        public ushort Controller => BookQueue?.Controller ?? PairedMarkers?.Controller ?? ResonanceOrderedNotes?.Controller ?? 0;
        public ushort ActualRank => BookQueue?.ActualRank ?? PairedMarkers?.ActualRank ?? ResonanceOrderedNotes?.ActualRank ?? 0;
        public ushort ExecutionSkill => BookQueue?.ActualQueueTail ?? PairedMarkers?.Choice ?? ResonanceOrderedNotes?.Choice ?? 0;
        public bool NoPersistentRegistrationAdded => true;
    }
    private sealed record RemainingTemporaryQualificationCheck(string Stage, long At, long UtcMs,
        string Kind, ushort Controller, ushort ControllerRegistered, ushort ExecutionSkill,
        ushort ChildRegistered, BookNativeState? BookQueue, RemainingLanceMarkerState? PairedMarkers,
        RemainingResonanceNoteState? ResonanceOrderedNotes = null);

    private sealed partial class Role
    {
        internal void ResetRemainingTemporaryExecutionObservations()
        {
            remainingBookRegistrationFrames.Clear();
            remainingLanceChoiceFrames.Clear();
            Interlocked.Exchange(ref remainingLanceChoiceDroppedFrames, 0);
            remainingResonanceChoiceFrames.Clear();
            Interlocked.Exchange(ref remainingResonanceChoiceDroppedFrames, 0);
            Interlocked.Exchange(ref remainingResonanceChoiceSequence, 0);
        }

        private void RequireRemainingTemporaryExecutionQualification(PlayerSkillDefinition skill,
            RemainingTemporaryExecutionQualification qualification, ClientSpellVariableCatalog variables,
            string stage, ICollection<RemainingTemporaryQualificationCheck> observations)
        {
            RemainingLanceMarkerState? markers = null;
            RemainingResonanceNoteState? notes = null;
            if (qualification is { BookQueue: { } book, PairedMarkers: null, ResonanceOrderedNotes: null })
                RequireRemainingBookQueueQualification(skill, book, variables);
            else if (qualification is { BookQueue: null, PairedMarkers: { } lance, ResonanceOrderedNotes: null })
                markers = RequireRemainingLanceChoiceQualification(skill, lance, variables);
            else if (qualification is { BookQueue: null, PairedMarkers: null, ResonanceOrderedNotes: { } resonance })
                notes = RequireRemainingResonanceChoiceQualification(skill, resonance, variables);
            else throw new InvalidDataException("Unknown or mixed temporary execution qualification family.");
            observations.Add(new(stage, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                qualification.Kind, qualification.Controller, partyLearned.GetValueOrDefault(qualification.Controller),
                skill.SkillId, partyLearned.GetValueOrDefault(skill.SkillId),
                qualification.BookQueue is null ? null : CurrentBookNative, markers, notes));
        }
    }
}
