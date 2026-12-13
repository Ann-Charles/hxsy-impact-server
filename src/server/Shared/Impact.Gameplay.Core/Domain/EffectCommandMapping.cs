namespace Impact.Server.Domain;

public enum EffectCommandFamily { Summon, SceneEvent, Movement, Attribute, Control, Condition, ChildEffect, Removal, SpellGroup, PeriodicHealth, ProfessionResource, Shield, MultiStroke, StateMarker }
public enum EffectCommandMappingStatus { Unmapped, ExistingCandidate, AwaitingCurrentEvidence }
public sealed record EffectCommandMapping(uint MacroKind, EffectCommandFamily? Family, EffectCommandMappingStatus Status);

// Preserve the source identity and raw six inputs even when no algorithm can
// be selected. Recognition never implies that a macro can execute successfully.
public sealed record EffectMacroDiagnostic(uint EffectId, int SourceSlot, uint MacroKind,
    EffectCommandFamily? Family, EffectCommandMappingStatus MappingStatus, bool IsEvent,
    string Reason, IReadOnlyList<string> RawParameters);
