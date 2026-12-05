using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

// Business channels, never V15 field offsets or client notification IDs.
public enum CandidateEffectControl { NoMove, NoAttack, NoMagic, NoKungfu, NoBuff, NoDebuff, NoItem }
public enum CandidateSpellControlKind { Magic, Kungfu }
public sealed record CandidateEffectControlCommand(int SourceSlot, CandidateEffectControl Control);
public sealed record CandidateEffectControlQualification(bool CanExecute, bool ExecuteCounter, string Provenance);
public sealed record CandidateEffectControlTransition(CombatEffectEntity Owner, CandidateEffectControl Control,
    short Before, short After);

public sealed record CandidateEffectControlSnapshot(bool IsComplete,
    IReadOnlyDictionary<CandidateEffectControl, short> Counts, string Provenance)
{
    public static CandidateEffectControlSnapshot KnownEmpty { get; } = new(true,
        new ReadOnlyDictionary<CandidateEffectControl, short>(new Dictionary<CandidateEffectControl, short>()),
        "explicitly qualified empty control owner");
    public static CandidateEffectControlSnapshot Unknown { get; } = KnownEmpty with
        { IsComplete = false, Provenance = "external control owner unavailable" };
    public bool TryGet(CandidateEffectControl control, out short count)
    {
        count = Counts.GetValueOrDefault(control);
        return IsComplete;
    }
    internal CandidateEffectControlSnapshot Freeze()
    {
        if (string.IsNullOrWhiteSpace(Provenance) || Counts.Any(p => !Enum.IsDefined(p.Key) || p.Value < 0))
            throw new ArgumentException("Qualified nonnegative control counts and provenance are required.");
        return this with { Counts = new ReadOnlyDictionary<CandidateEffectControl, short>(Counts.ToDictionary()) };
    }
}

public sealed record ScenePlayerSkillControlQualification(CandidateSpellControlKind Kind, string Provenance);
