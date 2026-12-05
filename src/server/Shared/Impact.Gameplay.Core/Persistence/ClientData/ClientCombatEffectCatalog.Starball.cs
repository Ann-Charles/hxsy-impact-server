using System.Collections.Concurrent;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientCombatEffectCatalog
{
    private readonly ConcurrentDictionary<bool, IReadOnlyList<ushort>> starballResetSkills = new();

    public IReadOnlyList<ushort> ReadStarballCooldownResetSkills(bool selection)
        => starballResetSkills.GetOrAdd(selection, choice =>
        {
            uint[] selectors = choice ? [34] : [35, 36];
            var source = resources.GetSourceInfo("C_Spell.ini");
            if (source is not { Version: "V.16", ColumnCount: 87 })
                throw new InvalidDataException("starball-reset-current-spell-source-unavailable");
            var rows = resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
                && uint.TryParse(row.Fields[31], NumberStyles.None, CultureInfo.InvariantCulture, out var selector)
                && selectors.Contains(selector)).ToArray();
            if (rows.Length == 0 || selectors.Any(selector => !rows.Any(row => row.Fields[31] == selector.ToString(CultureInfo.InvariantCulture))))
                throw new InvalidDataException("starball-reset-selector-family-empty-or-incomplete");
            var catalog = LazyInitializer.EnsureInitialized(ref triggeredSpells, () => new ClientTargetedSkillCatalog(resources));
            var skills = new List<ushort>();
            foreach (var row in rows)
            {
                if (row.ClientId is not > 0 or > ushort.MaxValue)
                    throw new InvalidDataException($"starball-reset-current-skill-id-domain/{row.ClientKey}");
                var id = checked((ushort)row.ClientId.Value);
                var spell = catalog.Get(id, 1, out var reason);
                if (spell is null || spell.RawFields.Count != 87 || spell.SpellSha256 != source.Sha256
                    || spell.WeaponMask != CandidateStarballResourceCapabilities.ClassMask || spell.Kind is not (2 or 18)
                    || spell.AreaShapeMode != 0 || spell.TargetMode != (choice ? 1u : 3u)
                    || spell.Damage.Attribute != 7 || spell.Damage.AttackOffset != 0 || spell.Damage.Damage != 0
                    || spell.Damage.AttrPlus != 0 || spell.Damage.AttrPlusRate != 0
                    || spell.RootEffects is not { CandidateProbabilityPercent: 100 }
                    || !choice && spell.RootEffects.CandidateDurationTenths <= 0
                    || spell.EffectIds.Count == 0 || spell.EffectIds.Any(effect => Get(effect).Definition is null)
                    || spell.SharedCooldownKey == 0 || spell.RawFields.Skip(79).Take(4).Any(value => value.Length != 0)
                    || spell.RawFields[52].Length != 0
                    || choice && (!CurrentSpellWarningBaseTime.TryReadTenths(spell.RawFields[36], out var preparation) || preparation <= 0))
                    throw new InvalidDataException($"starball-reset-current-selector-skill-unqualified/{id}: {reason}");
                skills.Add(id);
            }
            if (skills.Distinct().Count() != skills.Count)
                throw new InvalidDataException("starball-reset-current-skill-identity-ambiguous");
            return Array.AsReadOnly(skills.Order().ToArray());
        });
}
