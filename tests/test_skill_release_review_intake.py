"""Focused, file-only checks for independent review collection delivery."""
import copy
import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'scripts/dev'))
from skill_release_review_intake import COLLECTION_KIND, reviewed_record_items


class ReviewCollectionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=ROOT / 'work/tmp', prefix='review-intake-test-')
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.outer = self.root / 'collection.json'
        self.docs, entries, records = [], [], []
        for skill in (1, 2):
            row = {'ClassMask': 4, 'Branch': 0, 'SkillId': skill,
                   'ReviewKind': 'independent-test-kind', 'Facts': {'ActualConfirmedRelease': True}}
            doc = {'Records': [row]}
            path = self.root / f'single-{skill}.json'
            path.write_text(json.dumps(doc), encoding='utf-8')
            self.docs.append((path, doc))
            entries.append({'Key': f'4:0:{skill}', 'Review': {'Path': path.name,
                'Sha256': hashlib.sha256(path.read_bytes()).hexdigest()}})
            records.append(copy.deepcopy(row))
        self.collection = {'SchemaVersion': 1, 'Kind': COLLECTION_KIND, 'NoNewReleaseVerdict': True,
                           'IndividualReviews': entries, 'Records': records}

    def test_each_row_keeps_its_single_formal_and_detaches_storage_mutation(self):
        items = reviewed_record_items(self.outer, self.collection, self.root)
        self.assertEqual([item[:2] for item in items], self.docs)
        items[0][2]['Review'] = {'storage': 'added'}
        self.assertNotIn('Review', self.docs[0][1]['Records'][0])
        self.assertNotIn('Review', self.collection['Records'][0])

    def test_collection_cannot_edit_or_misroute_or_repeat_a_single_verdict(self):
        changes = (
            lambda d: d['Records'][0]['Facts'].update(ActualConfirmedRelease=False),
            lambda d: d['IndividualReviews'][0].update(Key='4:1:1'),
            lambda d: d['IndividualReviews'].__setitem__(1, copy.deepcopy(d['IndividualReviews'][0])),
            lambda d: d['IndividualReviews'][0]['Review'].update(Sha256='0' * 64),
            lambda d: d.update(NoNewReleaseVerdict=False),
        )
        for change in changes:
            candidate = copy.deepcopy(self.collection)
            change(candidate)
            with self.subTest(candidate=candidate), self.assertRaises(ValueError):
                reviewed_record_items(self.outer, candidate, self.root)

    def test_legacy_ordinary_multiple_records_preserve_their_original_review(self):
        document = {'Records': copy.deepcopy(self.collection['Records'])}
        items = reviewed_record_items(self.outer, document, self.root)
        self.assertEqual(len(items), 2)
        self.assertTrue(all(path == self.outer and original is document for path, original, row in items))
        items[0][2]['Review'] = {'storage': 'added'}
        self.assertNotIn('Review', document['Records'][0])


if __name__ == '__main__':
    unittest.main()
