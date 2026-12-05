namespace Impact.Server.Domain;

// These names retain current C_Enchant1003 P6 values without assigning an
// official bit meaning. In particular, raw3 is not a count of damage cuts.
public enum CandidateDamageOnceControl : byte
{
    CurrentControl0 = 0,
    CurrentControl1 = 1,
    CurrentControl3 = 3
}

public static class CandidateDamageOnceCapabilities
{
    public static CandidateDamageOnceControl Decode(decimal raw) => raw switch
    {
        0 => CandidateDamageOnceControl.CurrentControl0,
        1 => CandidateDamageOnceControl.CurrentControl1,
        3 => CandidateDamageOnceControl.CurrentControl3,
        _ => throw new FormatException($"damage-once-control-unqualified/raw={raw}")
    };

    // Preserve the established0/1 paths. Current3 joins the existing single
    // effect-damage/critical path and hit-trigger outlet as a local candidate;
    // current full-charge text promises one extra hit that may be critical.
    // This neither adds a hit roll nor forces a critical or another HP cut.
    public static bool HasHitTrigger(CandidateDamageOnceControl control) => control switch
    {
        CandidateDamageOnceControl.CurrentControl0 => false,
        CandidateDamageOnceControl.CurrentControl1 or CandidateDamageOnceControl.CurrentControl3 => true,
        _ => throw new InvalidDataException($"damage-once-control-unqualified/raw={(byte)control}")
    };

    public static void Validate(CandidateEffectDamageOnceCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _ = HasHitTrigger(command.Control);
        if (command.SourceWeaponElement ? command.Element != 7 || !command.NaturalExpiryOnly
                : command.Element is < 0 or > 6)
            throw new InvalidDataException("damage-once-raw-element-policy-unqualified");
    }

    public static short ResolveElement(CandidateEffectDamageOnceCommand command, ushort? sourceWeaponElement)
    {
        Validate(command);
        if (!command.SourceWeaponElement) return command.Element;
        if (sourceWeaponElement is not (<= 6))
            throw new InvalidDataException("expiry-damage-source-weapon-element-owner-unavailable");
        return checked((short)sourceWeaponElement.Value);
    }
}
