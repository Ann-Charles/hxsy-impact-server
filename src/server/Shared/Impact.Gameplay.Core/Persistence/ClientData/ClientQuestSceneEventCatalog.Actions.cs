using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientQuestSceneEventCatalog
{
    // V15 Mission 55F690/55FF80/55F500 supplies target routing. Original
    // selectors, templates, texts, durations and filenames come from Impact.
    private SceneEventAction? ResolveWorldAction(string scene, string macro, IReadOnlyList<string> args,
        IReadOnlySet<string> placements, Action<string> reject)
    {
        static bool U(string value, out uint n) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        static bool Name(string value) => value.Length is > 0 and <= 128
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        bool Placement(uint id) => placements.Contains(id.ToString(CultureInfo.InvariantCulture));
        SceneEventAction Audience(uint selector, uint placement, SceneEventAction action)
            => selector == 13 ? action : new SceneAudienceAction(selector, placement, action);
        if (macro == "Event_AddClientTriggerEvent" && args.Count == 3 && args[0] == "13" && args[1] == "0"
            && U(args[2], out var clientEvent) && clientEvent > 0)
            return new SceneClientTriggerRegistration(13, 0, clientEvent);
        if (macro == "Event_Variable" && args.Count == 3 && U(args[0], out var variable) && variable > 0
            && U(args[1], out var operation) && operation is 9 or 10 && U(args[2], out var operand))
            return new SceneVariableChange(variable, operation, operand);
        if (macro == "Event_RanDomVariable" && args.Count == 3 && U(args[0], out var randomVariable) && randomVariable > 0
            && U(args[1], out var minimum) && U(args[2], out var maximum) && minimum <= maximum
            && (ulong)maximum - minimum < int.MaxValue)
            return new SceneVariableRandom(randomVariable, minimum, maximum);
        if (macro is "Event_PlayEffect" or "Event_DeleteEffect" && args.Count == 3
            && U(args[0], out var positionId) && positionId > 0)
        {
            var points = resources.GetSceneSection(scene, "position").Where(row => row.ClientKey == args[0]).ToArray();
            if (points.Length != 1 || points[0].Fields is not { Length: 9 } point
                || !float.TryParse(point[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !float.IsFinite(x)
                || !float.TryParse(point[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) || !float.IsFinite(y)
                || !float.TryParse(point[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) || !float.IsFinite(z)
                || x < 0 || y < 0 || x > ushort.MaxValue / 16f || y > ushort.MaxValue / 16f
                || !U(point[7], out var effectToken) || effectToken == 0)
            { reject($"world-effect-position={positionId}:missing or unqualified current position/token"); return null; }
            if (macro == "Event_DeleteEffect" && args[1] == "0" && args[2] == "0")
                return new SceneWorldVisualDelete(positionId, effectToken);
            if (macro == "Event_PlayEffect" && U(args[1], out var visualEffect) && visualEffect <= int.MaxValue
                && U(args[2], out var originalToken) && originalToken == effectToken
                && presentationResources.GetActorEffect((int)visualEffect) is { } resource)
                return new SceneWorldVisualPlay(positionId, effectToken, new(x, y), z, visualEffect, resource.Key);
            reject($"world-effect-position={positionId}:unqualified original token or canonical effect.ini resource");
            return null;
        }
        if (macro == "Event_RebornDialog" && args.Count == 4 && U(args[0], out var speaker) && Placement(speaker)
            && U(args[1], out var speech) && args[2] is "13" or "31" && args[3] == "24"
            && Text("T_TextIndex_cn.ini", "C_TextIndex.ini", speech) is { } words)
            return new SceneGeneratorDialogue(speaker, speech, words, uint.Parse(args[2], CultureInfo.InvariantCulture), 24);
        if (macro == "Event_RebornFaceDir" && args.Count == 3 && U(args[0], out var facingActor) && Placement(facingActor)
            && U(args[1], out var degrees) && degrees < 360 && args[2] == "0")
            return new SceneGeneratorFaceDirection(facingActor, degrees);
        if (macro == "Event_RebornPatrol" && args.Count == 3 && U(args[0], out var patrolActor) && Placement(patrolActor)
            && U(args[1], out var reference) && Placement(reference) && args[2] == "0")
        {
            var references = resources.GetSceneSection(scene, "biology").Where(row => row.ClientKey == args[1]).ToArray();
            if (references.Length != 1 || references[0].Fields.Length <= ClientSceneCoreFieldEvidence.PatrolModeIndex)
            { reject($"patrol-reference={reference}:missing or ambiguous placement"); return null; }
            var patrolKey = references[0].Fields[ClientSceneCoreFieldEvidence.PatrolModeIndex];
            var routes = resources.GetSceneSection(scene, "mob_patrol_mode").Where(row => row.ClientKey == patrolKey).ToArray();
            var route = routes.Length == 1 ? LocalScenePatrol.ReadRoute(new(patrolKey, null, routes[0].SourceRow,
                Array.AsReadOnly(routes[0].Fields), routes[0].RawText)) : null;
            if (!LocalScenePatrol.SupportsPatrol(route) || route!.Slots.Any(slot => slot.WalkRunMode is not (0 or 1)
                || slot.Position.X < 0 || slot.Position.Y < 0 || slot.Position.X > ushort.MaxValue / 16f || slot.Position.Y > ushort.MaxValue / 16f
                || slot.EventCandidate < 0 || slot.EventCandidate > uint.MaxValue || slot.EventCandidate != MathF.Truncate(slot.EventCandidate)))
            { reject($"patrol-reference={reference},route={patrolKey}:unqualified current route"); return null; }
            return new SceneGeneratorPatrol(patrolActor, reference, patrolKey, route);
        }
        if (macro == "Event_ScreenEffect" && args.Count == 4 && U(args[0], out var screenAudience)
            && screenAudience is 13 or 31 && U(args[1], out var kind) && kind <= ushort.MaxValue
            && U(args[2], out var parameter) && parameter <= int.MaxValue && U(args[3], out var duration) && duration <= 3600)
            return Audience(screenAudience, 0, new SceneScreenEffect(kind, parameter, duration));
        if (macro is "Event_PlayCutScene" or "Event_PlayEventCutScene" && args.Count == 3
            && Name(args[0]) && U(args[1], out var viewer) && viewer is 13 or 31 && args[2] == "0")
            return Audience(viewer, 0, new ScenePlayCutScene(args[0]) { Type = macro == "Event_PlayEventCutScene" ? (ushort)4 : (ushort)1 });
        if (macro == "Event_PlaySound" && args.Count == 4 && GmPresentationPackets.IsSoundStem(args[0])
            && U(args[1], out var token) && args[2] == "52" && args[3] is "55" or "56")
            return new SceneAudienceAction(31, 0, new ScenePlaySound(args[0], token, args[3] == "56"));
        if (macro == "Event_PlaySound" && args.Count == 4 && GmPresentationPackets.IsSoundStem(args[0])
            && U(args[1], out var selfSoundToken) && args[2] == "13" && args[3] == "0")
            return new ScenePlaySound(args[0], selfSoundToken, false);
        if (macro == "Event_ShowMessage" && args.Count == 3 && U(args[0], out var textId)
            && U(args[1], out viewer) && viewer is 13 or 31 && args[2] is "17" or "19"
            && Text("T_TextIndex_cn.ini", "C_TextIndex.ini", textId) is { } text)
            return Audience(viewer, 0, new SceneShowMessage(textId, text, ushort.Parse(args[2], CultureInfo.InvariantCulture)));
        if (macro == "Event_KillMonster" && args.Count == 3 && U(args[0], out var biology)
            && biology is > 0 and <= ushort.MaxValue && args[1] == "0" && args[2] == "0"
            && resources.GetByClientId("C_Biology.ini", biology).Count == 1) return new SceneScriptKill(biology);
        if (macro == "Event_HateTarget" && args.Count == 3 && U(args[0], out var from) && Placement(from)
            && args[1] == "15" && U(args[2], out var to) && Placement(to))
            return new SceneScriptThreat(from, 15, to);
        if (macro == "Event_HateTarget" && args.Count == 3 && U(args[0], out var playerThreat) && Placement(playerThreat)
            && args[1] == "13" && args[2] == "0")
            return new SceneScriptThreat(playerThreat, 13, 0);
        if (macro == "Event_DeleteBuff" && args.Count == 3 && args[0] == "30"
            && U(args[1], out var removal) && resources.GetByClientId("C_Enchant.ini", removal).Count == 1
            && U(args[2], out var removalPlacement) && Placement(removalPlacement))
            return new SceneAudienceAction(15, removalPlacement, new ScenePlayerBuffRemoval(removal));
        if (macro == "Event_GiveBuff" && args.Count == 4 && U(args[0], out var selector) && selector is 13 or 15 or 31
            && U(args[1], out var placement) && (selector == 15 ? Placement(placement) : placement == 0)
            && U(args[2], out var effect) && effect > 0
            && int.TryParse(args[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seconds)
            && (seconds == -2 || seconds is > 0 and <= int.MaxValue / 10))
        {
            var program = effects.Programs.Get(effect).Program;
            if (program is null || program.Gaps.Count != 0 || program.Definition.Kind is not (1 or 2))
            { reject($"effect={effect}:" + (program is null ? "missing current program" : string.Join(';', program.Gaps))); return null; }
            return Audience(selector, placement, new ScenePlayerBuff(effect, 0, seconds == -2 ? -2 : checked(seconds * 10)));
        }
        // Current raw family16 targets the same placement/effect previously
        // given by15, at the removal stage. This is a server-local mapping;
        // preserve selector/duration and do not treat it as another grant.
        if (macro == "Event_GiveBuff" && args.Count == 4 && args[0] == "16" && args[3] == "1"
            && U(args[1], out var removedPlacement) && Placement(removedPlacement) && U(args[2], out var removedEffect)
            && resources.GetByClientId("C_Enchant.ini", removedEffect).Count == 1)
            return new SceneAudienceAction(15, removedPlacement, new ScenePlayerBuffRemoval(removedEffect))
                { SourceSelector = 16, SourceDuration = 1 };
        return null;
    }
}
