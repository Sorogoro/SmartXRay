"""Offline tests. Optional integration fixtures are described in ModelTests."""
import base64
import contextlib
from importlib.util import module_from_spec, spec_from_file_location
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch


spec = spec_from_file_location("worker", Path(__file__).with_name("worker.py"))
worker = module_from_spec(spec)
spec.loader.exec_module(worker)
worker.load_libraries(1, 512)
np, cv = worker.np, worker.cv


def request(portraits, frames):
    return {"portraits": [{"key": key, "path": str(path)} for key, path in portraits],
            "frames": frames, "threshold": .55, "margin": .10}


def tile(image, index=0, columns=1):
    return {"atMs": index * 10000, "path": str(image), "columns": columns, "rows": 1, "index": index}


class WorkerTests(unittest.TestCase):
    def test_threshold_ambiguous_nearest_and_invalid_scores(self):
        x = np.array([1., 0.])
        for scores in [(.5, .15), (.73, .65), (.8, .8), (.85, np.nan)]:
            vectors = np.array([[s, 0] for s in scores])
            self.assertIsNone(worker.identify(x, ["a", "b"], vectors, .55, .1))
        bank = np.array([[.66, 0.], [.92, 0.]])
        self.assertEqual(worker.identify(x, ["a", "b"], bank, .55, .1), ("b", .92))
        self.assertEqual(worker.identify(x, ["a"], bank[:1], .55, .1), ("a", .66))
        self.assertIsNone(worker.identify(x, [], np.array([]), .55, .1))

    def test_decode_once_per_sheet_invalidation_and_tile_shape(self):
        engine = object.__new__(worker.Engine)
        engine.sheet = engine.sheet_id = None
        strip = np.zeros((96, 384, 3), dtype=np.uint8)
        strip[:, 192:] = 255
        with tempfile.TemporaryDirectory() as tmp, patch.object(worker, "decode", wraps=worker.decode) as decoder:
            path = Path(tmp) / "sheet.jpg"
            path.write_bytes(cv.imencode(".jpg", strip)[1].tobytes())
            self.assertLess(engine.frame(tile(path, 0, 2)).mean(), 1)
            self.assertGreater(engine.frame(tile(path, 1, 2)).mean(), 254)
            self.assertEqual(decoder.call_count, 1)
            with self.assertRaises(ValueError):
                engine.frame(tile(path, 2, 2))
            with self.assertRaises(ValueError):
                engine.frame(tile(path, 1, 7))
            path.write_bytes(cv.imencode(".jpg", strip[:, :192])[1].tobytes())
            self.assertEqual(engine.frame(tile(path)).shape, (96, 192, 3))
            self.assertEqual(decoder.call_count, 2)

    def test_protocol_limits_bad_message_and_no_path_or_vector_disclosure(self):
        engine = object.__new__(worker.Engine)
        valid = request([("actor", "/not-a-real-portrait.jpg")], [tile("/no-file")])
        too_many = request([], [tile("/no-file")] * 17)
        stream = io.BytesIO(b"{bad}\n" + json.dumps(too_many).encode() + b"\n" + json.dumps(valid).encode() + b"\n")
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            worker.run(engine, stream)
        lines = [json.loads(line) for line in output.getvalue().splitlines()]
        self.assertEqual(lines[:2], [{"ok": False, "error": "request"}] * 2)
        self.assertEqual(lines[2], {"ok": True, "referenceCount": 0,
                                    "frames": [{"atMs": 0, "matches": [], "usable": False}]})

    def test_refuses_remote_symlink_missing_and_modified_models(self):
        for path in ["https://example.invalid/a.jpg", r"\\server\photo.jpg", "file.jpg", "//server/photo.jpg"]:
            with self.assertRaises(ValueError):
                worker.checked_file(path, 4096)
        with tempfile.TemporaryDirectory() as tmp:
            model = Path(tmp) / next(iter(worker.MODELS))
            model.write_bytes(b"not an onnx model")
            with self.assertRaises(ValueError):
                worker.Engine(Path(tmp))
            if os.name == "posix":
                link = Path(tmp) / "link"
                link.symlink_to(model)
                with self.assertRaises(ValueError):
                    worker.checked_file(str(link), 4096)

    def test_multiple_people_deduplicate_and_ignore_tiny_detections(self):
        engine = object.__new__(worker.Engine)
        with patch.object(engine, "frame", return_value=None), patch.object(
            engine, "detect", return_value=(None, [[0, 0, 60, 60]]*4)
        ), patch.object(engine, "feature", side_effect=[np.array([.88, 0]), np.array([.7, 0]),
                                                        np.array([0, .61]), None]):
            self.assertEqual(engine.scan({}, ["a", "b"], np.eye(2), .55, .1),
                             (True, [{"key": "a", "score": .88}, {"key": "b", "score": .61}]))

    def test_oversized_lines_return_single_error_and_recover(self):
        output = io.StringIO()
        valid = json.dumps(request([], [])).encode()
        with patch.object(worker, "MAX_LINE", len(valid)+1), contextlib.redirect_stdout(output):
            worker.run(object.__new__(worker.Engine), io.BytesIO(b"a"*300 + b"\n" + valid+b"\n"))
        first, second = [json.loads(line) for line in output.getvalue().splitlines()]
        self.assertEqual(first["error"], "size")
        self.assertTrue(second["ok"])

    def test_self_memory_monitor_fails_closed_mid_request(self):
        self.assertGreater(worker.working_set(), 0)
        payload = json.dumps(request([], [tile("/no-file")])).encode()+b"\n"
        output = io.StringIO()
        with patch.object(worker, "working_set", side_effect=[1, worker.memory_limit+1]), \
                contextlib.redirect_stdout(output):
            status = worker.run(object.__new__(worker.Engine), io.BytesIO(payload*2))
        self.assertEqual(status, 3)
        self.assertEqual(json.loads(output.getvalue()), {"ok": False, "error": "budget"})


@unittest.skipUnless(os.environ.get("SXR_FACE_FIXTURES"), "Set SXR_FACE_FIXTURES for offline inference tests")
class ModelTests(unittest.TestCase):
    """Local fixture root contains models/, david1.jpg, david2.jpg and 100040721_1.jpg."""
    @classmethod
    def setUpClass(cls):
        root = Path(os.environ["SXR_FACE_FIXTURES"]).resolve()
        cls.engine = worker.Engine(root / "models")
        cls.first = root / "david1.jpg"
        cls.second = root / "david2.jpg"
        cls.other = root / "100040721_1.jpg"

    def test_real_model_different_view_inline_sheet_no_face_and_wrong_person(self):
        inline = {"atMs": 5000, "jpeg": base64.b64encode(self.second.read_bytes()).decode()}
        blank = cv.imencode(".jpg", np.zeros((240, 320, 3), np.uint8))[1].tobytes()
        empty = {"atMs": 6000, "jpeg": base64.b64encode(blank).decode()}
        bad = {"atMs": 7000, "jpeg": "???"}
        obj = request([("a", self.first)], [tile(self.second), inline, tile(self.other), empty, bad])
        with patch.object(self.engine, "feature", wraps=self.engine.feature) as feature:
            results = self.engine.process(obj)
            self.assertEqual(results["referenceCount"], 1)
            before = feature.call_count
            self.engine.process(request([("a", self.first)], []))
            self.assertEqual(feature.call_count, before)
        for frame in results["frames"][:2]:
            self.assertEqual([x["key"] for x in frame["matches"]], ["a"])
            self.assertGreater(frame["matches"][0]["score"], .65)
        for frame in results["frames"][2:]:
            self.assertFalse(frame["matches"])
        self.assertTrue(results["frames"][3]["usable"])
        self.assertFalse(results["frames"][4]["usable"])

    def test_duplicate_reference_and_group_portrait_rejected(self):
        obj = request([("a", self.first), ("b", self.first)], [tile(self.second)])
        self.assertEqual(self.engine.process(obj)["frames"][0]["matches"], [])
        group = np.hstack([cv.imread(str(path)) for path in (self.first, self.second)])
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "group.jpg"
            path.write_bytes(cv.imencode(".jpg", group)[1].tobytes())
            self.assertEqual(self.engine.process(request([("g", path)], []))["referenceCount"], 0)


if __name__ == "__main__":
    unittest.main()
