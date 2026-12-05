"""Resolve exact saved source bytes without changing a historical evidence path.

Native files, reviews and data always keep their original hash gate. A changed
code file may use only its explicitly bound, content-addressed original source.
The archive manifest must prove membership of the complete saved row in an
unchanged immutable ledger point. This module never writes files or replays work.
"""
from __future__ import annotations

import hashlib
import json
import re
from pathlib import Path, PurePosixPath

ARCHIVE_DIRECTORY = 'work/tmp/skill-release-source-evidence'
MANIFEST_KIND = 'saved-source-evidence-content-addressed-archive'
SOURCE_ROOTS = {'src', 'tests', 'scripts'}
SOURCE_SUFFIXES = {'.cs', '.csproj', '.ps1', '.py'}


def _require(condition, message):
    if not condition:
        raise ValueError(message)


def _sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def _workspace(root, value):
    _require(isinstance(value, str) and value and '\\' not in value and ':' not in value,
             'Saved-source binding needs a normalized workspace-relative path')
    relative = PurePosixPath(value)
    _require(not relative.is_absolute() and relative.as_posix() == value
             and all(part not in {'.', '..'} for part in relative.parts),
             'Saved-source binding path cannot escape or alias its workspace')
    expected = root.joinpath(*relative.parts)
    actual = expected.resolve()
    _require(actual.is_relative_to(root) and actual == expected,
             'Saved-source binding path escapes or aliases its workspace')
    return actual


def _binding(root, value):
    _require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}
             and isinstance(value['Sha256'], str) and re.fullmatch(r'[0-9a-f]{64}', value['Sha256']),
             'Saved-source binding needs an exact Path and lowercase Sha256')
    path = _workspace(root, value['Path'])
    _require(path.is_file() and _sha(path) == value['Sha256'],
             'Saved-source bound original hash changed: ' + value['Path'])
    return path


def _json(path):
    _require(path.stat().st_size <= 2 * 1024 * 1024, 'Saved-source manifest/point exceeds its bound')
    def unique(pairs):
        result = {}
        for name, value in pairs:
            _require(name not in result, 'Duplicate saved-source manifest key: ' + name)
            result[name] = value
        return result
    return json.loads(path.read_text(encoding='utf-8-sig'), object_pairs_hook=unique)


def resolve_saved_evidence(root, entry, row, *, load_ledger):
    """Return the original matching path, or an exact old-source archive.

    ``row`` is the unmodified saved row, not an incoming review. ``load_ledger``
    is the canonical strict shard loader; validation/replay gates stay with its
    existing caller. No filesystem search, current-hash substitution or new
    record authorization is performed here.
    """
    root = Path(root).resolve()
    _require(isinstance(entry, dict) and set(entry) == {'Path', 'Sha256'}
             and isinstance(entry['Sha256'], str) and re.fullmatch(r'[0-9a-fA-F]{64}', entry['Sha256']),
             'Stored evidence needs an exact Path and Sha256')
    original = _workspace(root, entry['Path'])
    _require(original.is_file(), 'Stored evidence original is missing: ' + entry['Path'])
    expected_sha = entry['Sha256'].lower()
    if _sha(original) == expected_sha:
        return original
    relative = PurePosixPath(entry['Path'])
    _require(relative.parts[0] in SOURCE_ROOTS and original.suffix.lower() in SOURCE_SUFFIXES,
             'Stored evidence hash changed: ' + entry['Path'])
    frozen_value = f'{ARCHIVE_DIRECTORY}/{expected_sha}/{relative.name}'
    frozen = _workspace(root, frozen_value)
    manifest_path = _workspace(root, frozen_value + '.manifest.json')
    _require(manifest_path.is_file(), 'Stored evidence hash changed without a bound source archive: ' + entry['Path'])
    manifest_sha = _sha(manifest_path)
    manifest = _json(manifest_path)
    _require(isinstance(manifest, dict) and set(manifest) == {
        'SchemaVersion', 'Kind', 'OriginalPath', 'ExpectedSha256', 'FrozenPath',
        'BaselineImmutablePoint', 'BaselineLedger', 'BaselineRecord'},
        'Unsupported saved-source archive manifest shape')
    _require(type(manifest['SchemaVersion']) is int and manifest['SchemaVersion'] == 1
             and manifest['Kind'] == MANIFEST_KIND and manifest['OriginalPath'] == entry['Path']
             and manifest['ExpectedSha256'] == expected_sha and manifest['FrozenPath'] == frozen_value,
             'Saved-source archive differs from the exact original path/hash')
    point_path = _binding(root, manifest['BaselineImmutablePoint'])
    _require(point_path.is_relative_to(root / 'work/tmp') and point_path.suffix == '.json',
             'Saved-source baseline point must be a workspace immutable point')
    point = _json(point_path)
    _require(type(point.get('SchemaVersion')) is int and point['SchemaVersion'] == 1
             and point.get('Kind') == 'immutable-per-item-acceptance-point'
             and point.get('Ledger') == manifest['BaselineLedger']
             and point.get('CanonicalLedgerAtSave', {}).get('Sha256') == manifest['BaselineLedger']['Sha256'],
             'Saved-source baseline is not the bound already-saved ledger point')
    ledger_path = _binding(root, manifest['BaselineLedger'])
    _require(ledger_path.parent == root / 'work/tmp/skill-release-point-snapshots' / manifest['BaselineLedger']['Sha256']
             and ledger_path.suffix == '.json', 'Saved-source baseline ledger is not content-addressed')
    baseline = load_ledger(ledger_path)
    rows = baseline['Records']
    _require(type(point.get('HistoricalRecords')) is int and point['HistoricalRecords'] == len(rows),
             'Saved-source baseline historical record count differs')
    member = manifest['BaselineRecord']
    _require(isinstance(member, dict) and set(member) == {'Index', 'Key', 'Batch', 'EvidenceHashIndex', 'EvidenceHash'}
             and type(member['Index']) is int and 0 <= member['Index'] < len(rows)
             and type(member['EvidenceHashIndex']) is int and member['EvidenceHashIndex'] >= 0,
             'Saved-source archive lacks its exact old record/evidence index')
    old_row = rows[member['Index']]
    row_key = f"{old_row['ClassMask']}:{old_row['Branch']}:{old_row['SkillId']}"
    _require(member['Key'] == row_key and member['Batch'] == old_row['Batch'] and row == old_row,
             'Saved-source archive cannot authorize a changed or new ledger row')
    hashes = old_row['EvidenceHashes']
    index = member['EvidenceHashIndex']
    _require(index < len(hashes) and hashes[index] == entry == member['EvidenceHash']
             and old_row['Evidence'][index] == entry['Path'],
             'Saved-source archive is not bound to the exact old EvidenceHash')
    _require(frozen.is_file() and _sha(frozen) == expected_sha,
             'Saved-source content-addressed bytes changed: ' + frozen_value)
    # Keep every immutable authorization input stable across the strict load.
    _binding(root, manifest['BaselineImmutablePoint'])
    _binding(root, manifest['BaselineLedger'])
    _require(_sha(manifest_path) == manifest_sha, 'Saved-source archive manifest changed during validation')
    return frozen
