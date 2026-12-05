"""Pure current ordinary automatic-preparation Catalog qualification.

This module only examines supplied data. Static policy/KFM qualification does
not prove registration, an automatic release, a final formula or visible UI.
Native/full-End/source-derived automatic cause review remains independent.
"""
from __future__ import annotations

import math
import re
import struct

CATALOG_KIND = 'current-ordinary-auto-preparation-release'


def require(value, reason):
    if not value:
        raise ValueError('Ordinary-auto preparation Catalog: ' + reason)


def _same(value, expected):
    if type(value) is not type(expected):
        return False
    if isinstance(expected, dict):
        return set(value) == set(expected) and all(_same(value[k], v) for k, v in expected.items())
    if isinstance(expected, list):
        return len(value) == len(expected) and all(_same(a, b) for a, b in zip(value, expected))
    return value == expected


def _uint(text):
    require(isinstance(text, str), 'unsigned metadata must be text')
    if not text:
        return 0
    value = text.strip(' \t\r\n\v\f')
    require(re.fullmatch(r'[+-]?[0-9]+', value), 'invalid unsigned metadata')
    result = int(value)
    require(0 <= result <= 0xffffffff, 'metadata outside DWORD')
    return result


def _integer(text):
    require(isinstance(text, str) and not any(v in text for v in ('\r', '\n', '\0')),
            'unsupported variable terminator')
    if not text or text.isspace():
        return 0
    value = text.strip(' \t\r\n\v\f')
    require(re.fullmatch(r'[+-]?[0-9]+', value), 'noninteger variable token')
    result = int(value)
    require(-(1 << 31) <= result <= 0xffffffff, 'variable outside DWORD integer subset')
    return result if result <= 0x7fffffff else result - 0x100000000


def parse_spell_variables(raw, source_sha256, source_row):
    require(isinstance(raw, list) and len(raw) == 87 and all(isinstance(v, str) for v in raw),
            'complete current87 source required')
    values = {}
    for key, value in enumerate(raw[79:83]):
        if value == '':
            continue
        require(not any(v in value for v in ('\r', '\n', '\0')), 'unsupported variable terminator')
        tokens = value.split(';')
        if tokens[-1] == '':
            tokens.pop()
        if tokens:
            values[str(key)] = [_integer(token) for token in tokens]
    skill = _uint(raw[0])
    require(0 < skill <= 0xffff, 'positive WORD skill required')
    require(raw[30] == '' or re.fullmatch(r'[0-9]+', raw[30]), 'invalid unsigned flags')
    flags = int(raw[30] or 0)
    require(flags <= 0xffffffffffffffff, 'flags outside QWORD')
    return {'SkillId': skill, 'DefinitionSelectorRaw': _uint(raw[31]),
            'TargetModeRaw': _uint(raw[32]), 'WeaponClassMask': _uint(raw[33]),
            'Variables': values, 'SourceSha256': source_sha256, 'SourceRow': source_row,
            'DefinitionFlagsRaw': flags}


def warning_base_tenths(raw):
    """Mirror CurrentSpellWarningBaseTime's admitted ASCII integer-prefix subset."""
    require(isinstance(raw, str), 'warning base must be raw text')
    if raw == '':
        return 0
    require(re.fullmatch(r'[0-9]+(?:\.[0-9]+)?', raw), 'unsupported warning-base shape')
    value = int(raw.split('.', 1)[0])
    require(value <= 0x7fffffff, 'warning-base integer-prefix overflow')
    return value


def ordinary_preparation(raw):
    require(isinstance(raw, list) and len(raw) == 87 and all(isinstance(v, str) for v in raw),
            'complete current87 source required')
    require(re.fullmatch(r'[0-9]+', raw[28] or '0')
            and re.fullmatch(r'[0-9]+', raw[30] or '0'), 'kind/flags require unsigned source text')
    kind, flags = int(raw[28] or 0), int(raw[30] or 0)
    require(kind <= 0xffffffff and flags <= 0xffffffffffffffff, 'kind/flags overflow')
    require(kind in (2, 18) and raw[31] not in ('8', '34') and not flags & (1 << 34),
            'held/holy/release selectors and owners are separate')
    require(flags & (1 << 41) or flags == ((1 << 37) | 0x20), 'ordinary preparation flag predicate differs')
    tenths = warning_base_tenths(raw[36])
    require(0 < tenths <= 0x7fff and re.fullmatch(r'[0-9]+', raw[2])
            and 0 < int(raw[2]) <= 0x7fffffff, 'positive bounded warning base/action required')
    keeping = bool(flags & (1 << 36) or (flags & (1 << 41) and raw[34] not in ('', '0')))
    return {'PolicyQualified': True, 'RawWarningBase': raw[36], 'WarningBaseTenths': tenths,
            'WarningAction': int(raw[2]), 'DefinitionFlagsRaw': flags,
            'DefinitionSelectorRaw': raw[31], 'Kind': kind, 'KeepingShape': keeping}


def _sha(value):
    return isinstance(value, str) and re.fullmatch(r'[0-9a-fA-F]{64}', value) is not None


def qualify_family(catalog):
    require(type(catalog.get('SchemaVersion')) is int and catalog['SchemaVersion'] == 1
            and catalog.get('Kind') == CATALOG_KIND and catalog.get('ReadOnly') is True
            and type(catalog.get('StaticOnly')) is bool, 'typed current read-only export required')
    require(all(_sha(catalog.get(k)) for k in ('GameSha256', 'PackageIndexSha256', 'CoreSha256', 'HelperSha256')),
            'full resource/Core/helper hashes required')
    infos = catalog.get('SourceInfo')
    require(isinstance(infos, list) and all(isinstance(v, dict) and isinstance(v.get('Name'), str) for v in infos),
            'source provenance list required')
    by_name = {v['Name']: v for v in infos}
    require(len(by_name) == len(infos), 'duplicate source provenance')
    for name, version, count in (('C_Spell.ini', 'V.16', 87), ('C_SpellFormula.ini', 'V.4', 22)):
        info = by_name.get(name, {})
        require(info.get('Version') == version and info.get('ColumnCount') == count and _sha(info.get('Sha256')),
                'current complete ' + name + ' provenance unavailable')
    rows = catalog.get('FamilyRows')
    require(isinstance(rows, list) and rows and all(isinstance(v, dict) for v in rows)
            and all(type(v.get('ClientId')) is int for v in rows)
            and len({v['ClientId'] for v in rows}) == len(rows), 'complete unique policy family required')
    selection = catalog.get('Selection', {})
    require(selection.get('SourceTable') == 'C_Spell.ini'
            and selection.get('Policy') == 'PlayerSkillPreparationPolicy.IsOrdinary'
            and selection.get('KindValues') == [2, 18] and selection.get('ExcludedSelectors') == ['8', '34']
            and selection.get('ExcludedFlagBit') == 34
            and selection.get('FlagPredicate') == 'bit41-or-exact-bit37-plus-0x20'
            and 'WeaponClassMask' not in selection and selection.get('MatchedRows') == len(rows)
            and selection.get('ClientKeys') == [v.get('ClientKey') for v in rows]
            and type(selection.get('TotalSourceRows')) is int and selection['TotalSourceRows'] >= len(rows),
            'canonical all-profession policy selection differs')
    qualified, diagnostics = [], []
    for row in rows:
        skill, raw = row['ClientId'], row.get('RawFields')
        require(0 < skill <= 0xffff and isinstance(raw, list) and len(raw) == 87
                and all(isinstance(v, str) for v in raw) and raw[0] == row.get('ClientKey') == str(skill)
                and type(row.get('SourceRow')) is int and row['SourceRow'] > 0, 'source row identity/layout differs')
        preparation = ordinary_preparation(raw)
        require(_same(row.get('OrdinaryPreparation'), preparation), 'public policy projection differs from original87')
        try:
            expected = parse_spell_variables(raw, by_name['C_Spell.ini']['Sha256'], row['SourceRow'])
        except ValueError as error:
            require(row.get('Variables') is None and isinstance(row.get('VariableReason'), str) and row['VariableReason'],
                    'unqualified variable vector cannot become data')
            diagnostics.append({'Kind': 'variables', 'Skill': skill, 'Reason': str(error),
                                'CatalogReason': row['VariableReason']})
        else:
            require(row.get('VariableReason') is None and _same(row.get('Variables'), expected),
                    'current variables differ from complete original87')
        qualified.append({'Skill': skill, 'ClientKey': row['ClientKey'], 'SourceRow': row['SourceRow'],
                          'RawFields': list(raw), 'OrdinaryPreparation': preparation,
                          'Variables': row.get('Variables'), 'VariableReason': row.get('VariableReason')})
    return {'SchemaVersion': 1, 'Kind': CATALOG_KIND, 'Rows': qualified, 'Diagnostics': diagnostics,
            'Boundary': 'Complete current public ordinary preparation static policy only. Bit37 is a replacement flag; bit41 is not itself keeping. KeepingShape is retained separately. No native registration, automatic cause, full End, effective time, UI or official formula is inferred.'}


def _decoded_preparation(frame, skill):
    require(isinstance(frame, dict) and frame.get('Opcode') == 40994 and type(frame.get('At')) is int
            and isinstance(frame.get('Hex'), str), 'original preparing frame required')
    try:
        raw = bytes.fromhex(frame['Hex'])
    except ValueError as error:
        raise ValueError('Ordinary-auto preparation Catalog: invalid S40994 hex') from error
    require(len(raw) == 14 and struct.unpack_from('<H', raw)[0] == 40994
            and struct.unpack_from('<H', raw, 2)[0] == skill and raw[12:] == b'\x01\x01',
            'exact positive preparing S40994 required')
    value = struct.unpack_from('<I', raw, 4)[0]
    require(value > 0, 'instant S40994 is not automatic preparation')
    return value


def _validate_execution(catalog, row, execution):
    skill, raw, preparation = row['Skill'], row['RawFields'], row['OrdinaryPreparation']
    require(execution.get('Label') == 'Execution', 'single actual execution label required')
    definition, player = execution.get('Definition'), execution.get('PlayerDefinition')
    require(isinstance(definition, dict) and isinstance(player, dict)
            and definition.get('Skill') == player.get('SkillId') == skill
            and definition.get('RawFields') == raw and player.get('Source', {}).get('RawFields') == raw
            and definition.get('SpellSha256') == player.get('Source', {}).get('SourceSha256')
            and definition.get('Kind') == player.get('Kind') == preparation['Kind']
            and player.get('Flags') == preparation['DefinitionFlagsRaw']
            and definition.get('HasOrdinaryPreparation') is True
            and definition.get('IsActionlessSelfEffect') is False and definition.get('IsActionlessTargetCommand') is False,
            'actual complete current execution/player source differs')
    infos = {v['Name']: v for v in catalog['SourceInfo']}
    require(definition['SpellSha256'] == infos['C_Spell.ini']['Sha256']
            and definition.get('FormulaSha256') == infos['C_SpellFormula.ini']['Sha256']
            and player['Source'].get('SourceTable') == 'C_Spell.ini'
            and player['Source'].get('SourceRow') == row['SourceRow']
            and row['Variables'] is not None and execution.get('Variables') == row['Variables'],
            'source provenance/current variables differ')
    actual = execution.get('OrdinaryPreparation')
    require(isinstance(actual, dict) and _same({k: actual.get(k) for k in preparation}, preparation)
            and actual.get('PublicCandidateTenths') == preparation['WarningBaseTenths']
            and not preparation['KeepingShape'], 'ordinary automatic public candidate differs or keeping owner present')
    if actual.get('ActualNativeFrame') is None:
        require(actual.get('ActualNativeTenths') is None and isinstance(actual.get('ActualNativeReason'), str)
                and actual['ActualNativeReason'], 'missing native preparing frame must remain diagnostic')
    else:
        require(type(actual.get('ActualNativeTenths')) is int
                and actual['ActualNativeTenths'] == _decoded_preparation(actual['ActualNativeFrame'], skill)
                and actual.get('ActualNativeReason') is None, 'effective native time must come from the original frame')
    timing = execution.get('Timing', {}); derived = timing.get('Derived', {})
    rank = derived.get('Registered')
    require(type(rank) is int and 0 < rank <= 0xffff and definition.get('FormulaKey') == rank
            and derived.get('Skill') == skill and derived.get('Actionless') is False
            and derived.get('PreparationMilliseconds') == preparation['WarningBaseTenths'] * 100
            and type(derived.get('Action')) is int and derived['Action'] > 0
            and re.fullmatch(r'[0-9]+', raw[3]) and int(raw[3]) == derived['Action']
            and definition.get('AnimationSelector') == derived['Action']
            and derived.get('Model') in ('g', 'b', 'l', 's') and actual.get('Model') == derived['Model']
            and _sha(derived.get('KfmSha256')) and actual.get('KfmSha256') == derived['KfmSha256']
            and _sha(derived.get('MotionSha256')), 'exact own-rank current model and preparation/action timing required')
    require(timing.get('KfmAction', {}).get('ActionId') == derived['Action']
            and timing.get('WarningKfmAction', {}).get('ActionId') == preparation['WarningAction']
            and actual.get('WarningKfmAction') == timing['WarningKfmAction'], 'current model warning/execution KFM actions differ')
    formula = execution.get('FormulaRow', {})
    require(formula.get('SourceTable') == 'C_SpellFormula.ini' and formula.get('ClientKey') == str(rank)
            and type(formula.get('SourceRow')) is int and formula['SourceRow'] > 0
            and formula.get('SourceSha256') == definition['FormulaSha256']
            and isinstance(formula.get('RawFields'), list) and len(formula['RawFields']) == 22
            and all(isinstance(v, str) for v in formula['RawFields']) and formula['RawFields'][0] == str(rank),
            'complete actual registered Formula22 row required')
    motion = timing.get('Motion', {}); keys = motion.get('Keys')
    require(isinstance(keys, list) and keys and motion.get('DeclaredKeyCount') == len(keys)
            and motion.get('ModelKey') == derived['Model'] and motion.get('ActionId') == derived['Action']
            and motion.get('SourceSha256') == derived['MotionSha256']
            and all(isinstance(v, dict) and isinstance(v.get('Name'), str)
                    and type(v.get('TimeSeconds')) in (int, float) and math.isfinite(v['TimeSeconds'])
                    and v['TimeSeconds'] >= 0 for v in keys), 'complete finite Motion projection required')
    ends = [v for v in keys if v['Name'] == 'end']
    require(len(ends) == 1 and 0 < ends[0]['TimeSeconds'] <= 600
            and derived.get('EndMilliseconds') == math.ceil(struct.unpack('<f', struct.pack('<f', ends[0]['TimeSeconds']))[0]*1000)
            and type(derived.get('LastHitMilliseconds')) is int and type(derived.get('CastGateMilliseconds')) is int
            and 0 <= derived['LastHitMilliseconds'] <= derived['EndMilliseconds']
            and 0 <= derived['CastGateMilliseconds'] <= 3276700, 'current complete hit/end/gate projection differs')
    roots = definition.get('EffectIds')
    effects = catalog.get('Effects')
    require(isinstance(roots, list) and all(type(v) is int and 0 < v <= 0xffffffff for v in roots)
            and isinstance(effects, list) and all(isinstance(v, dict) and type(v.get('Effect')) is int for v in effects)
            and len({v['Effect'] for v in effects}) == len(effects)
            and set(roots) <= {v['Effect'] for v in effects}
            and catalog.get('CompleteGraphsQualified') is True and catalog.get('GraphReasons') == [],
            'complete current root/dependency graph unavailable')
    for effect in effects:
        require(effect.get('Qualified') is True and effect.get('GraphQualified') is True
                and effect.get('Gaps') == [] and effect.get('GraphReasons') == [] and effect.get('ProjectionReasons') == []
                and isinstance(effect.get('CurrentProgram'), dict) and isinstance(effect.get('RawFields'), list)
                and len(effect['RawFields']) == 63 and _sha(effect.get('SourceSha256')),
                'unresolved typed current effect graph cannot be qualified')
        program = effect['CurrentProgram']; source = program.get('Definition', {})
        require(program.get('RuntimeType') == 'Impact.Server.Domain.CandidateCombatEffectProgram'
                and program.get('Gaps') == [] and source.get('EffectId') == effect['Effect']
                and source.get('RawFields') == effect['RawFields']
                and source.get('SourceSha256') == effect['SourceSha256']
                and isinstance(effect.get('AtRanks'), list) and rank in effect['AtRanks'],
                'current effect projection/source or actual Formula rank differs')
        originals = effect.get('Rows')
        require(isinstance(originals, list), 'complete original effect rows required')
        matches = [v for v in originals if isinstance(v, dict)
                   and v.get('SourceTable') in ('C_Enchant.ini', 'C_ItemMallEnchant.ini')
                   and v.get('ClientKey') == str(effect['Effect'])
                   and v.get('RawFields') == effect['RawFields']
                   and infos.get(v['SourceTable'], {}).get('Sha256') == effect['SourceSha256']]
        require(len(matches) == 1, 'exact source63 row/hash unavailable')
    return execution


def qualify_selected(catalog, skill):
    """Return one raw/policy row and its actual projection, without native verdict."""
    require(type(skill) is int and 0 < skill <= 0xffff, 'positive WORD selected skill required')
    family = qualify_family(catalog)
    matches = [v for v in family['Rows'] if v['Skill'] == skill]
    require(len(matches) == 1, 'selected skill not in the complete current public policy family')
    row = matches[0]
    if catalog['StaticOnly']:
        require(catalog.get('Executions') == [], 'static-only export cannot carry an actual execution')
        execution = None
    else:
        executions = catalog.get('Executions')
        require(catalog.get('SelectedSkill') == skill and isinstance(executions, list) and len(executions) == 1,
                'one selected actual execution required')
        execution = _validate_execution(catalog, row, executions[0])
    preparation = execution['OrdinaryPreparation'] if execution is not None else row['OrdinaryPreparation']
    return {'Skill': skill, 'RawFields': list(row['RawFields']), 'SourceRow': row['SourceRow'],
            'Preparation': preparation, 'OrdinaryPreparation': preparation, 'Execution': execution,
            'PlayerDefinition': None if execution is None else execution['PlayerDefinition'],
            'Timing': None if execution is None else execution['Timing'], 'Variables': row['Variables'],
            'Boundary': 'Current static source/policy and same-Core execution projection only. Actual registration, no secondary key-up, full effective preparing interval, source-derived automatic timer, exact request geometry and complete original action End remain independent. Native candidate equality in one run does not establish an official final formula.'}
