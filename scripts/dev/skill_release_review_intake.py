"""Resolve explicit collections into their unchanged, independently reviewed rows.

The collection only batches delivery. Each stored row keeps its original single
formal review and its own validation, including any frozen typed replay.
"""
import copy
import hashlib
import json
from pathlib import Path
import re

COLLECTION_KIND = 'independently-reviewed-skill-record-collection'


def reviewed_record_items(review_path, reviewed, root):
    """Return (original_review_path, unchanged_document, detached_record) items."""
    root = Path(root).resolve()
    review_path = Path(review_path).resolve()
    if not review_path.is_relative_to(root):
        raise ValueError('Review intake must stay inside this workspace')
    if reviewed.get('Kind') != COLLECTION_KIND:
        return [(review_path, reviewed, copy.deepcopy(row)) for row in reviewed['Records']]
    if reviewed.get('SchemaVersion') != 1 or reviewed.get('NoNewReleaseVerdict') is not True:
        raise ValueError('A reviewed collection cannot create release verdicts')
    entries, records = reviewed.get('IndividualReviews'), reviewed.get('Records')
    if not isinstance(entries, list) or not entries or not isinstance(records, list) or len(entries) != len(records):
        raise ValueError('Collection needs one explicit original single review per record')
    items, seen_paths, seen_keys = [], set(), set()
    for entry, copied in zip(entries, records):
        if not isinstance(entry, dict) or set(entry) != {'Key', 'Review'}:
            raise ValueError('Collection mapping must contain only Key and original Review binding')
        bound = entry['Review']
        if not isinstance(bound, dict) or set(bound) != {'Path', 'Sha256'}:
            raise ValueError('An original review needs its exact path and SHA256')
        value, expected = bound['Path'], bound['Sha256']
        if not isinstance(value, str) or Path(value).is_absolute() or not isinstance(expected, str) or not re.fullmatch('[0-9a-f]{64}', expected):
            raise ValueError('Original review binding must be canonical and content-bound')
        path = (root / value).resolve()
        if not path.is_relative_to(root) or path.relative_to(root).as_posix() != value or path == review_path or value in seen_paths:
            raise ValueError('Nested, repeated or escaping review intake is forbidden')
        payload = path.read_bytes()
        if hashlib.sha256(payload).hexdigest() != expected:
            raise ValueError('Original collection review hash changed: ' + value)
        original = json.loads(payload.decode('utf-8-sig'))
        single = original.get('Records')
        if original.get('Kind') == COLLECTION_KIND or not isinstance(single, list) or len(single) != 1 or single[0] != copied:
            raise ValueError('A collection must preserve each exact single reviewed record')
        row = single[0]
        identity = f"{row['ClassMask']}:{row['Branch']}:{row['SkillId']}"
        if entry['Key'] != identity or identity in seen_keys:
            raise ValueError('Repeated or mismatched collection key')
        seen_paths.add(value)
        seen_keys.add(identity)
        items.append((path, original, copy.deepcopy(row)))
    return items
