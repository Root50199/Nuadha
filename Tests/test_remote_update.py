import io
import json
from pathlib import Path
import runpy
import tempfile
import unittest
from unittest.mock import patch


class Update(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        root = Path(folder.name)
        self.stage = root / "temp" / "new"
        self.stage.parent.mkdir()
        self.binary = root / "mock"
        self.binary.write_bytes(b"old")
        self.actions = []
        self.install = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/remote-update.py"))["install"]
        self.env = self.install.__globals__
        self.env.update(ROOT=root, NAME="mock", service=self.actions.append,
                        state=lambda: dict(revision="abcdef0", running=True))

    def test_digest(self):
        release = dict(tag_name="v1.2.3", body="Built from abcdef1.", assets=[dict(name="mock", size=3, digest="invalid")])
        with patch("urllib.request.urlopen", side_effect=[io.BytesIO(json.dumps(release).encode()), io.BytesIO(b"new")]):
            with self.assertRaisesRegex(ValueError, "digest"):
                self.install("abcdef1", self.stage)
        self.assertEqual(self.actions, [])
        self.assertEqual(self.binary.read_bytes(), b"old")

    def test_success(self):
        self.env.update(download=lambda rev, path: path.write_bytes(b"new"),
                        verify=lambda rev, running: self.assertEqual((rev, running), ("abcdef1", True)))
        self.install("abcdef1", self.stage)
        self.assertEqual(self.actions, ["stop", "start"])
        self.assertEqual(self.binary.read_bytes(), b"new")

    def test_rollback(self):
        def service(action):
            self.actions.append(action)
            if action == "start" and self.binary.read_bytes() == b"new":
                raise RuntimeError("failed restart")
        self.env.update(service=service, download=lambda rev, path: path.write_bytes(b"new"),
                        verify=lambda rev, running: self.assertEqual((rev, running), ("abcdef0", True)))
        with self.assertRaisesRegex(RuntimeError, "Previous version restored"):
            self.install("abcdef1", self.stage)
        self.assertEqual(self.actions, ["stop", "start", "stop", "start"])
        self.assertEqual(self.binary.read_bytes(), b"old")


if __name__ == "__main__":
    unittest.main()
