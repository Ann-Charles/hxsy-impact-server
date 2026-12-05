"""Pure current selector10/27/28 ordered-note Catalog qualification.

No files, native sessions, clocks, registrations or business data are accessed.
The family projection preserves generated kind6 vectors separately from actual
ordinary producers. Native source, FIFO causality and consumption are separate.
"""
from __future__ import annotations

import re

CATALOG_KIND = 'current-resonance-ordered-note-choice'
CLASS_MASK = 32768
SELECTORS = (10, 27, 28)


def require(value, reason):
    if not value:
        raise ValueError('Ordered-note Catalog: ' + reason)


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


def _cast(raw, variable):
    selector = variable['DefinitionSelectorRaw']
    generated = raw[28] == '6'
    require(variable['WeaponClassMask'] == CLASS_MASK and selector in (10, 27)
            and (generated or raw[28] in ('2', '18'))
            and all(len(v) == 1 for v in variable['Variables'].values()), 'cast family/scalars unavailable')
    if generated:
        require(selector == 10 and variable['TargetModeRaw'] == 1
                and raw[38] in ('', '0') and not raw[52] and not raw[62]
                and all(v in ('', '0') for v in raw[55:62] + raw[65:68])
                and raw[3] in ('', '0', '-1') and raw[34] in ('', '0') and raw[35] in ('', '0'),
                'generated current kind6 terminal shape differs')
    count = 3 if generated or selector == 27 else 1
    values = variable['Variables']
    require(set(values) == {str(n) for n in range(count)}
            and all(type(values[str(n)][0]) is int and 1 <= values[str(n)][0] <= 3 for n in range(count)),
            'exact ordered note vector unavailable')
    return {'Selector': selector, 'Notes': [values[str(n)][0] for n in range(count)],
            'SourceSkillId': variable['SkillId'], 'TriggeredSequenceOnly': generated}


def qualify_family(catalog):
    require(type(catalog.get('SchemaVersion')) is int and catalog['SchemaVersion'] == 1
            and catalog.get('Kind') == CATALOG_KIND and catalog.get('ReadOnly') is True
            and type(catalog.get('StaticOnly')) is bool, 'typed current read-only export required')
    infos = {v['Name']: v for v in catalog['SourceInfo']}
    require(len(infos) == len(catalog['SourceInfo']) and infos.get('C_Spell.ini', {}).get('Version') == 'V.16'
            and infos['C_Spell.ini']['ColumnCount'] == 87, 'spell87 provenance unavailable')
    source = infos['C_Spell.ini']
    require(isinstance(source.get('Sha256'), str) and re.fullmatch(r'[0-9a-fA-F]{64}', source['Sha256']),
            'complete current spell SHA256 required')
    rows = catalog.get('FamilyRows')
    require(isinstance(rows, list) and rows and len({v['ClientId'] for v in rows}) == len(rows),
            'complete unique family rows required')
    selection = catalog.get('Selection', {})
    require(selection.get('SourceTable') == 'C_Spell.ini' and selection.get('WeaponClassMask') == CLASS_MASK
            and selection.get('Selectors') == list(SELECTORS) and selection.get('MatchedRows') == len(rows)
            and selection.get('ClientKeys') == [v['ClientKey'] for v in rows]
            and type(selection.get('TotalSourceRows')) is int and selection['TotalSourceRows'] >= len(rows),
            'canonical complete family selection differs')
    variables, diagnostics = {}, []
    for row in rows:
        skill, raw = row['ClientId'], row['RawFields']
        require(type(skill) is int and 0 < skill <= 0xffff and isinstance(raw, list) and len(raw) == 87
                and all(isinstance(v, str) for v in raw) and raw[0] == row['ClientKey'] == str(skill)
                and raw[33] == str(CLASS_MASK) and raw[31] in {str(v) for v in SELECTORS}
                and type(row.get('SourceRow')) is int and row['SourceRow'] > 0,
                'family row identity/layout differs')
        try:
            expected = parse_spell_variables(raw, source['Sha256'], row['SourceRow'])
        except ValueError as error:
            require(row.get('Variables') is None and isinstance(row.get('VariableReason'), str)
                    and row['VariableReason'], 'invalid variables exported as qualified')
            diagnostics.append({'Kind': 'variables', 'Skill': skill, 'Reason': str(error)})
            continue
        require(row.get('VariableReason') is None and _same(row.get('Variables'), expected),
                'Catalog variables differ from original87')
        variables[skill] = expected
    cast_rows = [v for v in rows if v['RawFields'][31] in ('10', '27')]
    projections = catalog.get('CastDefinitions')
    require(isinstance(projections, list) and len({v['Skill'] for v in projections}) == len(projections)
            and {v['Skill'] for v in projections} == {v['ClientId'] for v in cast_rows},
            'every Get projection required')
    by_id = {v['Skill']: v for v in projections}
    casts = {}
    for row in cast_rows:
        skill, projection = row['ClientId'], by_id[row['ClientId']]
        try:
            require(skill in variables, 'variables unavailable')
            expected = _cast(row['RawFields'], variables[skill])
        except ValueError as error:
            require(projection.get('Qualified') is False and projection.get('Definition') is None
                    and isinstance(projection.get('Reason'), str) and projection['Reason'],
                    'Catalog accepted an invalid ordered-note cast')
            diagnostics.append({'Kind': 'cast', 'Skill': skill, 'Reason': str(error), 'CatalogReason': projection['Reason']})
            continue
        definition = projection.get('Definition')
        require(projection.get('Qualified') is True and projection.get('Reason') is None
                and isinstance(definition, dict) and _same({k: definition.get(k) for k in expected}, expected),
                'Catalog Get differs from complete raw vector')
        require(isinstance(definition.get('Provenance'), str)
                and f'C_Spell/{skill}/selector{expected["Selector"]}/{source["Sha256"]}' in definition['Provenance'],
                'current cast provenance differs')
        casts[skill] = {'Skill': skill, **expected, 'Kind': int(row['RawFields'][28]),
                       'TargetModeRaw': variables[skill]['TargetModeRaw'], 'SourceRow': row['SourceRow'],
                       'GeneratedOnly': expected['TriggeredSequenceOnly']}
    controllers = catalog.get('Controllers')
    controls = [v for v in rows if v['RawFields'][31] == '28']
    require(isinstance(controllers, list) and len({v['Controller'] for v in controllers}) == len(controllers)
            and {v['Controller'] for v in controllers} == {v['ClientId'] for v in controls},
            'every ReleaseChoices projection required')
    by_controller, qualified = {v['Controller']: v for v in controllers}, []
    for row in controls:
        skill, projection = row['ClientId'], by_controller[row['ClientId']]
        try:
            require(skill in variables, 'controller variables unavailable')
            data = variables[skill]['Variables']
            require(set(data) == {'0'} and data['0'] and len(set(data['0'])) == len(data['0'])
                    and all(type(v) is int and 0 < v <= 0xffff for v in data['0']),
                    'complete unique ordered controller choices required')
            choices = data['0']
            require(all(v in casts and casts[v]['Selector'] == 27 and not casts[v]['GeneratedOnly']
                        and len(casts[v]['Notes']) == 3 for v in choices), 'controller references an unqualified release')
        except ValueError as error:
            require(projection.get('Qualified') is False and projection.get('Choices') == []
                    and isinstance(projection.get('Reason'), str) and projection['Reason'],
                    'Catalog accepted an incomplete controller')
            diagnostics.append({'Kind': 'controller', 'Skill': skill, 'Reason': str(error), 'CatalogReason': projection['Reason']})
            continue
        require(projection.get('Qualified') is True and projection.get('Reason') is None
                and _same(projection.get('Choices'), choices), 'ReleaseChoices differs from original ordering')
        qualified.append({'Controller': skill, 'Choices': list(choices), 'SourceRow': row['SourceRow']})
    reverse = catalog.get('ReverseControllers')
    release_ids = {v['ClientId'] for v in cast_rows if v['RawFields'][31] == '27'}
    require(isinstance(reverse, list) and len({v['Choice'] for v in reverse}) == len(reverse)
            and {v['Choice'] for v in reverse} == release_ids, 'every ReleaseControllers projection required')
    reverse_qualified = []
    for projection in reverse:
        choice = projection['Choice']
        # ClientResourceCatalog.GetAll returns source_row order, whereas this
        # evidence's FamilyRows are sorted by client ID for stable presentation.
        expected = [v['Controller'] for v in sorted(qualified, key=lambda v: v['SourceRow'])
                    if choice in v['Choices']]
        if len(qualified) != len(controls):
            require(projection.get('Qualified') is False and projection.get('Controllers') == []
                    and projection.get('Reason'), 'reverse projection ignored an invalid controller')
            diagnostics.append({'Kind': 'reverse', 'Skill': choice, 'Reason': projection['Reason']})
            continue
        require(projection.get('Qualified') is True and projection.get('Reason') is None
                and _same(projection.get('Controllers'), expected), 'reverse controller set/order differs')
        reverse_qualified.append({'Choice': choice, 'Controllers': list(expected)})
    return {'SchemaVersion': 1, 'ClassMask': CLASS_MASK, 'Selectors': list(SELECTORS),
            'Casts': [casts[k] for k in sorted(casts)], 'Controllers': qualified,
            'ReverseControllers': reverse_qualified, 'Diagnostics': diagnostics,
            'Boundary': 'Original ordered current note vectors only. GeneratedOnly kind6 is never an ordinary producer or input. FIFO/OnCast consumption and generated append remain explicit local policies; native source, exact queue and full action need independent evidence.'}


def qualify_choice(family, controller, choice):
    require(type(controller) is int and type(choice) is int and 0 < controller <= 0xffff and 0 < choice <= 0xffff,
            'positive WORD controller/choice required')
    controls = [v for v in family['Controllers'] if v['Controller'] == controller]
    require(len(controls) == 1 and choice in controls[0]['Choices'], 'choice not in the exact controller')
    casts = [v for v in family['Casts'] if v['Skill'] == choice]
    require(len(casts) == 1 and casts[0]['Selector'] == 27 and not casts[0]['GeneratedOnly'], 'qualified release unavailable')
    reverse = [v for v in family['ReverseControllers'] if v['Choice'] == choice]
    require(len(reverse) == 1 and controller in reverse[0]['Controllers'], 'complete reverse controller projection unavailable')
    producers = [v for v in family['Casts'] if v['Selector'] == 10 and not v['GeneratedOnly']
                 and v['Kind'] in (2, 18) and len(v['Notes']) == 1]
    return {'Controller': controller, 'Choice': choice, 'ChoiceIndex': controls[0]['Choices'].index(choice),
            'Notes': list(casts[0]['Notes']), 'Producers': producers,
            'GeneratedSequences': [v for v in family['Casts'] if v['GeneratedOnly']],
            'Boundary': 'Static original ordered choice only. Current-branch positive controller, rank0 child, natural actual producer FIFO, exact consumption and complete End remain independent.'}
