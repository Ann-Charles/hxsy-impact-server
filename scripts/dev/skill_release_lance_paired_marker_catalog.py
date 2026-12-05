"""Pure current-Catalog shape checks for the selector10/27/28 paired-marker family.

The export is evidence from the canonical resource Catalog, not another static
game-data source.  These functions do no I/O, grant no learned skill, and make
no native acceptance verdict.  A caller must separately bind the executed Core,
actual selected expert interval/controller registration and raw marker/input
stream.  No skill/marker IDs or successful sample combinations are enumerated.
"""
from __future__ import annotations

import re

CATALOG_KIND = 'current-lance-paired-marker-choice'
CLASS_MASK = 16384
SELECTORS = (10, 27, 28)


class CatalogProjectionError(RuntimeError):
    """An export claims a public projection inconsistent with its source row."""


def require(value, reason):
    if not value:
        raise ValueError('Paired-marker Catalog: ' + reason)


def _same(value, expected):
    if type(value) is not type(expected):
        return False
    if isinstance(expected, dict):
        return set(value) == set(expected) and all(_same(value[k], v) for k, v in expected.items())
    if isinstance(expected, list):
        return len(value) == len(expected) and all(_same(a, b) for a, b in zip(value, expected))
    return value == expected


def _int(value, minimum, maximum, label):
    require(type(value) is int and minimum <= value <= maximum, label)
    return value


def _unsigned(text):
    """Current effect/targeted Catalog NumberStyles.None or signed-int fallback."""
    if text == '':
        return 0
    require(isinstance(text, str) and re.fullmatch(r'[+-]?[0-9]+', text), 'invalid unsigned raw value')
    value = int(text)
    require((not text.startswith(('+', '-')) and 0 <= value <= 0xffffffff)
            or -(1 << 31) <= value <= 0x7fffffff,
            'unsigned raw value outside exact DWORD/signed-int parsers')
    return value & 0xffffffff


def _native_unsigned(text):
    """Spell-variable uint.Parse(NumberStyles.Integer), without signed wrapping."""
    require(isinstance(text, str), 'unsigned variable metadata must be text')
    if text == '':
        return 0
    text = text.strip(' \t\r\n\v\f')
    require(re.fullmatch(r'[+-]?[0-9]+', text), 'invalid unsigned variable metadata')
    value = int(text)
    require(0 <= value <= 0xffffffff, 'unsigned variable metadata outside DWORD')
    return value


def _variable_integer(text):
    require(isinstance(text, str) and not any(v in text for v in ('\r', '\n', '\0')),
            'unsupported native variable terminator')
    # IsNullOrWhiteSpace admits Unicode whitespace for the all-blank case;
    # NumberStyles.Integer admits only the six ASCII whitespace characters.
    if not text or text.isspace():
        return 0
    text = text.strip(' \t\r\n\v\f')
    if not text:
        return 0
    require(re.fullmatch(r'[+-]?[0-9]+', text), 'noninteger variable token')
    value = int(text)
    require(-(1 << 31) <= value <= 0xffffffff, 'variable outside complete DWORD integer subset')
    return value if value <= 0x7fffffff else value - 0x100000000


def parse_spell_variables(raw, source_sha256, source_row):
    """Match ClientSpellVariableCatalog's complete integer/vector projection."""
    require(isinstance(raw, list) and len(raw) == 87 and all(isinstance(v, str) for v in raw),
            'complete current87 spell fields required')
    variables = {}
    for key, value in enumerate(raw[79:83]):
        if value == '':
            continue
        require(not any(v in value for v in ('\r', '\n', '\0')), 'unsupported variable terminator')
        tokens = value.split(';')
        if tokens[-1] == '':
            tokens.pop()
        if tokens:
            variables[str(key)] = [_variable_integer(token) for token in tokens]
    skill = _native_unsigned(raw[0])
    require(0 < skill <= 0xffff, 'spell identity outside WORD')
    require(raw[30] == '' or re.fullmatch(r'[0-9]+', raw[30]), 'invalid current unsigned flags')
    flags = int(raw[30] or 0)
    require(flags <= 0xffffffffffffffff, 'flags outside QWORD')
    return {'SkillId': skill, 'DefinitionSelectorRaw': _native_unsigned(raw[31]),
            'TargetModeRaw': _native_unsigned(raw[32]), 'WeaponClassMask': _native_unsigned(raw[33]),
            'Variables': variables, 'SourceSha256': source_sha256, 'SourceRow': source_row,
            'DefinitionFlagsRaw': flags}


def _marker(marker, infos):
    effect = _int(marker.get('Effect'), 1, 0xffffffff, 'positive marker identity required')
    rows = marker.get('Rows')
    require(isinstance(rows, list) and len(rows) == 1, 'marker current row absent or ambiguous')
    row = rows[0]
    source = infos.get(row.get('SourceTable'))
    require(source is not None and source['ColumnCount'] == 63, 'marker63 source unavailable')
    raw = row.get('RawFields')
    require(isinstance(raw, list) and len(raw) == 63 and all(isinstance(v, str) for v in raw)
            and raw[0] == row.get('ClientKey') == str(effect), 'marker original identity/layout differs')
    kind, macro_kinds = _unsigned(raw[7]), [_unsigned(raw[9 + slot * 7]) for slot in range(4)]
    require(kind == 1, 'marker is not kind1')
    require(not any(macro_kinds), 'marker has command macros')
    require(not [v for v in raw[41].split(';') if v], 'marker event slots without macros')
    raw_maximum = _unsigned(raw[40]) & 0xffff
    signed_maximum = raw_maximum if raw_maximum < 0x8000 else raw_maximum - 0x10000
    maximum = 1 if signed_maximum <= 1 else raw_maximum
    definition = marker.get('Definition')
    require(marker.get('Reason') is None and isinstance(definition, dict), 'current marker Catalog definition unavailable')
    expected = {'EffectId': effect, 'ClientKey': row['ClientKey'], 'SourceRow': row['SourceRow'],
                'Kind': 1, 'Flags': _unsigned(raw[8]), 'PeriodTenths': _unsigned(raw[37]),
                'ConflictGroup': _unsigned(raw[38]), 'Priority': _unsigned(raw[39]) & 0xff,
                'RawMaximumStack': raw_maximum, 'MaximumStack': maximum,
                'EventMacroSlots': [], 'EventKind': _unsigned(raw[42]),
                'EventProbability': _unsigned(raw[43]) & 0xff,
                'SourceSha256': source['Sha256'], 'ResourceHash': source['ResourceHash'], 'RawFields': raw}
    if not all(_same(definition.get(k), v) for k, v in expected.items()) or definition.get('Macros') != []:
        raise CatalogProjectionError('marker Catalog projection differs from current original')
    return {'Effect': effect, 'Kind': 1, 'Capacity': maximum,
            'SourceTable': row['SourceTable'], 'SourceRow': row['SourceRow']}


def _cast(skill, selector, variables, markers):
    data = variables['Variables']
    require(set(data) == {'0', '1', '2', '3'} and all(len(v) == 1 for v in data.values()),
            'cast needs exactly four scalar variables')
    first, x, second, y = (data[str(n)][0] for n in range(4))
    require(first > 0 and second > 0 and first != second and first in markers and second in markers,
            'two distinct qualified markers required')
    capacity = markers[first]['Capacity']
    require(capacity > 0 and markers[second]['Capacity'] == capacity, 'marker capacities differ')
    require(x >= 0 and y >= 0, 'negative duration/requirement')
    if selector == 10:
        require((x > 0) != (y > 0) and max(x, y) <= 0x7fff,
                'producer needs exactly one positive signed-WORD duration')
    else:
        require(selector == 27 and x + y == capacity, 'choice requirements do not total capacity')
    return {'Selector': selector,
            'Markers': {'FirstEffect': first, 'FirstDurationTenths': x if selector == 10 else 0,
                        'SecondEffect': second, 'SecondDurationTenths': y if selector == 10 else 0,
                        'Capacity': capacity},
            'FirstRequired': x if selector == 27 else 0,
            'SecondRequired': y if selector == 27 else 0}


def qualify_family(catalog):
    """Rebuild every current family row and compare both public Catalog views.

    Bad members stay explicit diagnostics.  A specific complete controller can
    be qualified even when an unrelated family member is diagnosed.  Export
    integrity/projection disagreement fails closed instead of silently dropping
    a row.  Static qualification is never native temporary-source entitlement.
    """
    require(type(catalog.get('SchemaVersion')) is int and catalog['SchemaVersion'] == 1
            and catalog.get('Kind') == CATALOG_KIND
            and catalog.get('ReadOnly') is True and type(catalog.get('StaticOnly')) is bool,
            'typed current read-only export required')
    infos = {v['Name']: v for v in catalog['SourceInfo']}
    require(len(infos) == len(catalog['SourceInfo']) and infos.get('C_Spell.ini', {}).get('Version') == 'V.16'
            and infos['C_Spell.ini']['ColumnCount'] == 87, 'current spell87 provenance required')
    source = infos['C_Spell.ini']
    rows = catalog.get('FamilyRows')
    require(isinstance(rows, list) and rows and len({v['ClientId'] for v in rows}) == len(rows),
            'complete unique selector family rows required')
    selection = catalog.get('Selection', {})
    require(selection.get('SourceTable') == 'C_Spell.ini' and selection.get('WeaponClassMask') == CLASS_MASK
            and selection.get('Selectors') == list(SELECTORS) and selection.get('MatchedRows') == len(rows)
            and selection.get('ClientKeys') == [v['ClientKey'] for v in rows]
            and type(selection.get('TotalSourceRows')) is int and selection['TotalSourceRows'] >= len(rows),
            'complete canonical family selection differs')
    variables, referenced, diagnostics = {}, set(), []
    for row in rows:
        skill = _int(row['ClientId'], 1, 0xffff, 'positive current client ID required')
        raw = row['RawFields']
        require(isinstance(raw, list) and len(raw) == 87 and all(isinstance(v, str) for v in raw)
                and raw[0] == row['ClientKey'] == str(skill) and raw[33] == str(CLASS_MASK)
                and raw[31] in {str(v) for v in SELECTORS}, 'family original identity/layout/selector differs')
        try:
            expected = parse_spell_variables(raw, source['Sha256'], row['SourceRow'])
        except ValueError as error:
            require(row.get('Variables') is None and isinstance(row.get('VariableReason'), str)
                    and row['VariableReason'], 'invalid variables were exported as qualified')
            diagnostics.append({'Kind': 'variables', 'Skill': skill, 'Reason': str(error)})
            continue
        require(row.get('VariableReason') is None and _same(row.get('Variables'), expected),
                'public variable projection differs from complete original')
        variables[skill] = expected
        for key in (('0',) if expected['DefinitionSelectorRaw'] == 28 else ('0', '2')):
            referenced.update(v for v in expected['Variables'].get(key, []) if 0 < v <= 0xffffffff)
    marker_rows = catalog.get('MarkerRows')
    require(isinstance(marker_rows, list) and len({v['Effect'] for v in marker_rows}) == len(marker_rows)
            and {v['Effect'] for v in marker_rows} == referenced, 'all referenced marker rows must be present exactly once')
    markers = {}
    for row in marker_rows:
        try:
            markers[row['Effect']] = _marker(row, infos)
        except ValueError as error:
            diagnostics.append({'Kind': 'marker', 'Effect': row['Effect'], 'Reason': str(error)})
    projections = catalog.get('CastDefinitions')
    cast_rows = [v for v in rows if int(v['RawFields'][31]) in (10, 27)]
    require(isinstance(projections, list) and len({v['Skill'] for v in projections}) == len(projections)
            and {v['Skill'] for v in projections} == {v['ClientId'] for v in cast_rows},
            'every current producer/choice Get projection is required')
    projection_by_id = {v['Skill']: v for v in projections}
    casts = {}
    for row in cast_rows:
        skill, selector = row['ClientId'], int(row['RawFields'][31])
        projection = projection_by_id[skill]
        try:
            require(skill in variables, 'variable projection unavailable')
            expected = _cast(skill, selector, variables[skill], markers)
        except ValueError as error:
            require(projection.get('Qualified') is False and projection.get('Definition') is None
                    and isinstance(projection.get('Reason'), str) and projection['Reason'],
                    'Catalog accepted a raw-invalid paired cast')
            diagnostics.append({'Kind': 'cast', 'Skill': skill, 'Reason': str(error), 'CatalogReason': projection['Reason']})
            continue
        definition = projection.get('Definition')
        require(projection.get('Qualified') is True and projection.get('Reason') is None
                and isinstance(definition, dict) and _same({k: definition.get(k) for k in expected}, expected),
                'public Get disagrees with complete producer/choice shape')
        require(isinstance(definition.get('Provenance'), str)
                and f'C_Spell/{skill}/selector{selector}/source={source["Sha256"]}' in definition['Provenance'],
                'paired cast current source provenance differs')
        casts[skill] = {'Skill': skill, **expected, 'Kind': _unsigned(row['RawFields'][28]),
                       'TargetModeRaw': variables[skill]['TargetModeRaw'], 'SourceRow': row['SourceRow']}
    controllers = catalog.get('Controllers')
    control_rows = [v for v in rows if v['RawFields'][31] == '28']
    require(isinstance(controllers, list) and len({v['Controller'] for v in controllers}) == len(controllers)
            and {v['Controller'] for v in controllers} == {v['ClientId'] for v in control_rows},
            'every current ReleaseChoices projection is required')
    control_by_id, qualified = {v['Controller']: v for v in controllers}, []
    for row in control_rows:
        skill, projection = row['ClientId'], control_by_id[row['ClientId']]
        try:
            require(skill in variables, 'controller variables unavailable')
            data = variables[skill]['Variables']
            require(set(data) == {'0', '1', '2'} and len(data['0']) == 2 and len(data['1']) == 1,
                    'controller requires marker pair/capacity/ordered choices')
            first, second = data['0']
            capacity, choices = data['1'][0], data['2']
            require(capacity > 0 and len(choices) == capacity + 1 and len(set(choices)) == len(choices)
                    and all(0 < value <= 0xffff for value in choices), 'controller complete ordered choices differ')
            for index, choice in enumerate(choices):
                require(choice in casts, 'controller choice lacks qualified paired Get')
                cast = casts[choice]
                require(cast['Selector'] == 27 and cast['Markers']['FirstEffect'] == first
                        and cast['Markers']['SecondEffect'] == second and cast['Markers']['Capacity'] == capacity
                        and cast['FirstRequired'] == capacity - index and cast['SecondRequired'] == index,
                        'controller choice order/pair/requirements differ')
        except ValueError as error:
            require(projection.get('Qualified') is False and projection.get('Choices') == []
                    and isinstance(projection.get('Reason'), str) and projection['Reason'],
                    'Catalog accepted an incomplete controller family')
            diagnostics.append({'Kind': 'controller', 'Skill': skill, 'Reason': str(error), 'CatalogReason': projection['Reason']})
            continue
        require(projection.get('Qualified') is True and projection.get('Reason') is None
                and _same(projection.get('Choices'), choices), 'public ReleaseChoices projection differs')
        qualified.append({'Controller': skill, 'FirstEffect': first, 'SecondEffect': second,
                          'Capacity': capacity, 'Choices': list(choices), 'SourceRow': row['SourceRow']})
    return {'SchemaVersion': 1, 'ClassMask': CLASS_MASK, 'Selectors': list(SELECTORS),
            'Markers': [markers[key] for key in sorted(markers)],
            'Casts': [casts[key] for key in sorted(casts)],
            'Controllers': sorted(qualified, key=lambda v: v['Controller']), 'Diagnostics': diagnostics,
            'Boundary': 'Current raw/Catalog family only; marker capacity normalization and resource-phase use retain their existing explicit local policy. No native rank, ownership, live TTL/stack, consumption, official formula or release verdict.'}


def qualify_choice(family, controller, choice):
    """Return a single exact combination plus every current matching producer."""
    _int(controller, 1, 0xffff, 'controller identity required')
    _int(choice, 1, 0xffff, 'choice identity required')
    controls = [v for v in family['Controllers'] if v['Controller'] == controller]
    require(len(controls) == 1 and choice in controls[0]['Choices'], 'choice not in this exact qualified controller')
    control = controls[0]
    casts = [v for v in family['Casts'] if v['Skill'] == choice]
    require(len(casts) == 1 and casts[0]['Selector'] == 27, 'exact qualified choice Get unavailable')
    cast = casts[0]
    producers = [v for v in family['Casts'] if v['Selector'] == 10
                 and v['Markers']['FirstEffect'] == control['FirstEffect']
                 and v['Markers']['SecondEffect'] == control['SecondEffect']
                 and v['Markers']['Capacity'] == control['Capacity']]
    return {'Controller': controller, 'Choice': choice, 'ChoiceIndex': control['Choices'].index(choice),
            'Markers': dict(cast['Markers']), 'FirstRequired': cast['FirstRequired'],
            'SecondRequired': cast['SecondRequired'], 'Producers': producers,
            'Boundary': 'Static exact choice/ordered combination. Actual registered controller, selected expert source, producer inputs, one owned live marker source and complete native release must still be independently proved.'}
