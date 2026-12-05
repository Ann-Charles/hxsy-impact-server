using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientItemUseCatalog
{
    // Shared preparation-only shell: item effects own the payload. Never
    // discard an additional skill damage/effect/resource/cooldown phase.
    private ItemUseSpellPreparation ReadItemSpellPreparation(ushort skill)
    {
        var rows = resources.GetByClientId("C_Spell.ini", skill);
        if (skill < 0x930D || rows.Count != 1 || rows[0].Fields.Length != 87)
            throw new InvalidDataException($"spell={skill}:missing-item-spell-shell");
        var fields = rows[0].Fields;
        if (Unsigned(fields[28]) != 2 || Unsigned(fields[29]) != 3 || Unsigned(fields[30]) != 134217728
            || Unsigned(fields[2]) == 0 || !CurrentSpellWarningBaseTime.TryReadTenths(fields[36], out var preparation)
            || preparation is <= 0 or > 32767
            || new[] { 3, 4, 5, 33, 34, 35, 37, 38, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 69, 70, 71, 72, 73 }
                .Any(index => Number(fields[index]) != 0))
            throw new InvalidDataException($"spell={skill}:nonempty-or-unqualified-item-spell-shell");
        // Col37 is confirmed as warning base, not final server cast time.
        // Its tenths interpretation for these item shells retains the existing
        // V15-derived timing candidate, separately from Impact action/wire proof.
        return new(skill, checked((ushort)preparation));
    }
}
