import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import historical_evidence as history
import qualify_b3b1 as adapter


class HistoricalEvidenceTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.out = self.root / 'current-campaign'
        self.out.mkdir()
        self.prior = self.root / 'prior.zip'
        with zipfile.ZipFile(self.prior, 'x') as archive:
            archive.writestr('embedded.zip', b'a historical container')
        self.report = self.root / 'report.xml'
        self.report.write_bytes(b'<original-verdict/>')
        self.baseline = self.out / history.BASELINE
        self.baseline.write_text(json.dumps([
            dict(path=str(path), sha256=history.identity(path)) for path in [self.prior, self.report]]))
        warning = patch.object(history, 'warn')
        warning.start()
        self.addCleanup(warning.stop)

    def test_reference_avoids_recursively_copying_archive_and_keeps_rollback(self):
        before = self.baseline.read_bytes()
        history.prepare(self.root, self.out)
        history.verify(self.root, self.out)
        with zipfile.ZipFile(self.out / history.ROLLBACK) as archive:
            self.assertEqual(['report.xml'], archive.namelist())
            self.assertEqual(self.report.read_bytes(), archive.read('report.xml'))
        self.assertEqual(before, self.baseline.read_bytes())
        for path in [self.prior, self.out / history.ROLLBACK]:
            data = path.read_bytes()
            path.write_bytes(b'changed')
            with self.assertRaises(ValueError):
                history.verify(self.root, self.out)
            path.write_bytes(data)
        self.prior.unlink()
        with self.assertRaisesRegex(ValueError, 'missing historical evidence'):
            history.verify(self.root, self.out)

    def test_missing_reference_manifest_rejects_unfinished_preparation(self):
        history.prepare(self.root, self.out)
        (self.out / history.INVENTORY).unlink()
        with self.assertRaises(FileNotFoundError):
            history.verify(self.root, self.out)

    def test_rollback_member_corruption_fails_even_with_recomputed_container_digest(self):
        history.prepare(self.root, self.out)
        rollback = self.out / history.ROLLBACK
        with zipfile.ZipFile(rollback, 'w') as archive:
            archive.writestr('report.xml', b'valid ZIP with wrong bytes')
        manifest = self.out / history.INVENTORY
        proof = json.loads(manifest.read_bytes())
        proof['rollback_sha256'] = history.identity(rollback)
        manifest.write_text(json.dumps(proof))
        with self.assertRaisesRegex(ValueError, 'Historical rollback member changed'):
            history.verify(self.root, self.out)

    def test_incident_pins_independent_exact_changed_archive_without_copying_it(self):
        original_sha = history.identity(self.prior)
        changed = b'exact changed archive bytes retained after an incident'
        self.prior.write_bytes(changed)
        with self.assertRaisesRegex(ValueError, 'requires an independent exact incident copy'):
            history.prepare(self.root, self.out, incident=True)
        copy = self.root / 'incident-copy.zip'
        copy.write_bytes(changed)
        with self.assertRaisesRegex(ValueError, 'Invalid independent incident copy'):
            history.prepare(self.root, self.out, incident=True, incident_copies={'prior.zip': self.prior})
        history.prepare(self.root, self.out, incident=True, incident_copies={'prior.zip': copy})
        proof = json.loads((self.out / 'historical-evidence-after-incident-references.json').read_bytes())
        pin = proof['changed_archives']['prior.zip']
        self.assertEqual(original_sha, pin['original_sha256'])
        self.prior.unlink()
        retained = Path(pin['path'])
        self.assertEqual(pin['sha256'], history.identity(retained))
        self.assertEqual(changed, retained.read_bytes())
        with zipfile.ZipFile(self.out / 'historical-evidence-after-incident.zip') as archive:
            self.assertEqual(['report.xml'], archive.namelist())

    def test_legacy_zip_remains_readable(self):
        with zipfile.ZipFile(self.out / history.LEGACY, 'x') as archive:
            archive.writestr('prior.zip', self.prior.read_bytes())
        history.verify(self.root, self.out)
        with self.assertRaisesRegex(ValueError, 'Preserve the original backup'):
            history.prepare(self.root, self.out)

    def test_adapter_preflight_checks_both_archive_references_and_live_loose_files(self):
        project = self.root / 'project'
        # The adapter derives TestResults from the project rather than the
        # campaign directory, matching its normal preflight boundary.
        project.mkdir()
        results = project / 'TestResults'
        results.mkdir()
        prior = self.prior.rename(results / self.prior.name)
        loose = self.report.rename(results / self.report.name)
        out = results / 'active'
        out.mkdir()
        (out / history.BASELINE).write_text(json.dumps([
            dict(path=str(path), sha256=history.identity(path)) for path in (prior, loose)]))
        (out / 'baseline.json').write_text('{"protected":[]}')
        (out / 'fixture-substitutions.json').write_text('[]')
        history.prepare(results, out)
        with (patch.object(adapter, 'ROOT', project), patch.object(adapter.q, 'OUT', out),
              patch.object(adapter.q, 'OUTPUT_TESTS', []), patch.object(adapter.q, 'applicability')):
            adapter.preflight('fixture')
            loose.write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError, 'Protected file changed'):
                adapter.preflight('fixture')


if __name__ == '__main__':
    unittest.main()
