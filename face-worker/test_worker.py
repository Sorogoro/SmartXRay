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


def request(portraits, frames, twin_groups=None, twin_margin=None):
    payload = {"portraits": [{"key": key, "path": str(path)} for key, path in portraits],
               "frames": frames, "threshold": .55, "margin": .10}
    if twin_groups is not None:
        payload["twinGroups"] = twin_groups
    if twin_margin is not None:
        payload["twinMargin"] = twin_margin
    return payload


def tile(image, index=0, columns=1):
    return {"atMs": index * 10000, "path": str(image), "columns": columns, "rows": 1, "index": index}


class WorkerTests(unittest.TestCase):
    def test_actor_score_aggregation_threshold_and_margin(self):
        x = np.array([1., 0.])
        def identify(keys, scores):
            return worker.identify(x, keys, np.array([[s, 0.] for s in scores]), .55, .1)
        # Two different actors too close, a tie, a non-finite score and the absolute floor.
        self.assertIsNone(identify(["a", "b"], [.73, .65]))
        self.assertIsNone(identify(["a", "b"], [.80, .80]))
        self.assertIsNone(identify(["a", "b"], [.85, np.nan]))
        self.assertIsNone(identify(["a", "b"], [.54, .10]))
        self.assertIsNone(identify(["a", "a"], [.54, .53]))
        self.assertIsNone(worker.identify(x, [], np.array([]), .55, .1))
        # Distinct actors need a gap of at least 0.10; the nearest actor wins.
        self.assertIsNone(identify(["a", "b"], [.74, .65]))
        self.assertEqual(identify(["a", "b"], [.76, .65]), ("a", .76))
        self.assertEqual(identify(["a", "b"], [.66, .92]), ("b", .92))
        self.assertEqual(identify(["a"], [.66]), ("a", .66))
        self.assertEqual(worker.identify(x, ["a"], np.array([[1.2, 0.]]), .55, .1), ("a", 1.0))

    def test_same_actor_uses_best_image_and_own_images_are_not_runner_up(self):
        x = np.array([1., 0.])
        def identify(keys, scores):
            return worker.identify(x, keys, np.array([[s, 0.] for s in scores]), .55, .1)
        # The maximum over all images of an actor wins, independent of request order.
        self.assertEqual(identify(["a", "a", "b"], [.60, .90, .70]), ("a", .90))
        self.assertEqual(identify(["a", "b", "a"], [.60, .70, .90]), ("a", .90))
        # a's second image (.85) is not an opposing actor; only b (.60) counts as runner-up.
        self.assertEqual(identify(["a", "a", "b"], [.90, .85, .60]), ("a", .90))
        self.assertEqual(identify(["a", "a"], [.90, .85]), ("a", .90))
        # The margin compares a's best (.82) with b's best (.74), not with .80.
        self.assertIsNone(identify(["a", "a", "b"], [.82, .80, .74]))
        # b's best image is the runner-up to a.
        self.assertEqual(identify(["a", "b", "b"], [.80, .60, .65]), ("a", .80))
        self.assertIsNone(identify(["a", "b", "b"], [.80, .60, .72]))
        # A single actor may have many images; no other actor exists to compete with.
        self.assertEqual(identify(["a"] * 64, [.20] * 63 + [.90]), ("a", .90))

    def test_twins_need_the_larger_margin_only_against_each_other(self):
        x = np.array([1., 0.])
        scores = np.array([[.78, 0.], [.66, 0.]])
        twins = [frozenset({"a", "b"})]
        # Ordinary actors: a gap of .12 is sufficient.
        self.assertEqual(worker.identify(x, ["a", "b"], scores, .55, .10), ("a", .78))
        # Documented twins: the same gap is ambiguous and yields no forced assignment.
        self.assertIsNone(worker.identify(x, ["a", "b"], scores, .55, .10, twins, .15))
        # A clearly separated twin may still be matched.
        clear = np.array([[.86, 0.], [.66, 0.]])
        self.assertEqual(worker.identify(x, ["a", "b"], clear, .55, .10, twins, .15), ("a", .86))
        # A non-twin runner-up does not trigger the higher twin margin.
        other = np.array([[.78, 0.], [.66, 0.]])
        self.assertEqual(worker.identify(x, ["a", "c"], other, .55, .10, twins, .15), ("a", .78))
        # A twin group of one actor and a different actor is not a twin comparison.
        self.assertEqual(worker.identify(x, ["a", "c"], other, .55, .10,
                                         [frozenset({"a", "b"})], .15), ("a", .78))

    def test_protocol_validates_and_forwards_twin_groups(self):
        engine = object.__new__(worker.Engine)
        with patch.object(engine, "portrait", return_value=np.array([1., 0.])), \
                patch.object(engine, "scan", return_value=(True, [])) as scan:
            result = engine.process(request([("a", "/a.jpg"), ("b", "/b.jpg")], [tile("/s.jpg")],
                                            [["a", "b"]], .20))
        self.assertTrue(result["ok"])
        self.assertEqual(scan.call_args.args[5:], ([frozenset({"a", "b"})], .20))
        for bad in ([["a"]], [["a", "a"]], [["a", "unknown"]], [["a", "b"], ["b", "c"]], "a",
                    [["a", 7]]):
            with self.assertRaises(ValueError, msg=repr(bad)):
                engine.process(request([("a", "/a.jpg"), ("b", "/b.jpg"), ("c", "/c.jpg")], [], bad))
        with self.assertRaises(ValueError):
            engine.process(request([("a", "/a.jpg"), ("b", "/b.jpg")], [], [["a", "b"]], .09))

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

    def test_frame_returns_at_most_eight_matches_with_actor_keys(self):
        engine = object.__new__(worker.Engine)
        faces = [[0, 0, 100 - i, 100 - i] for i in range(9)]
        keys = [f"k{i}" for i in range(8)]
        vectors = np.eye(8)
        zero = np.zeros(8)
        def toward(actor, score=1.):
            value = zero.copy()
            value[actor] = score
            return value
        # The ninth (smallest) face would match k7 as well, but only the eight largest are processed.
        features = [toward(i) for i in range(8)] + [toward(7)]
        with patch.object(engine, "frame", return_value=None), patch.object(
                engine, "detect", return_value=(None, faces)), patch.object(
                engine, "feature", side_effect=features) as feature:
            usable, matches = engine.scan({}, keys, vectors, .55, .1)
        self.assertTrue(usable)
        self.assertEqual(feature.call_count, 8)
        self.assertEqual([m["key"] for m in matches], keys)
        self.assertEqual(len(matches), 8)
        self.assertTrue(all(m["score"] == 1. for m in matches))

    def test_limits_allow_64_images_and_64_actors_with_duplicate_keys(self):
        engine = object.__new__(worker.Engine)
        # 64 distinct actors with one image each.
        with patch.object(engine, "portrait", return_value=np.array([1., 0.])):
            result = engine.process(request([(f"actor{i}", f"/p/{i}.jpg") for i in range(64)], []))
        self.assertEqual(result, {"ok": True, "referenceCount": 64, "frames": []})
        # 64 images spread over 33 actors (round robin, duplicate keys are not adjacent).
        with patch.object(engine, "portrait", return_value=np.array([1., 0.])):
            result = engine.process(request([(f"actor{i % 33}", f"/p/{i}.jpg") for i in range(64)], []))
        self.assertEqual(result["referenceCount"], 64)
        # 32 actors with two images each.
        refs = [(f"actor{i}", f"/p/{i}.jpg") for i in range(32) for _ in range(2)]
        self.assertEqual(len(refs), 64)
        with patch.object(engine, "portrait", side_effect=lambda path: np.array([1., 0.])) as portrait:
            result = engine.process(request(refs, []))
        self.assertEqual(result, {"ok": True, "referenceCount": 64, "frames": []})
        self.assertEqual(portrait.call_count, 64)
        # One actor with 64 images is allowed as well.
        with patch.object(engine, "portrait", return_value=np.array([1., 0.])):
            result = engine.process(request([("a", f"/p/{i}.jpg") for i in range(64)], []))
        self.assertEqual(result["referenceCount"], 64)

    def test_protocol_rejects_65_actors_or_more_than_64_references(self):
        engine = object.__new__(worker.Engine)
        too_many_actors = request([(f"a{i}", f"/p/{i}.jpg") for i in range(65)], [])
        self.assertEqual(len({p["key"] for p in too_many_actors["portraits"]}), 65)
        with patch.object(engine, "portrait") as portrait:
            with self.assertRaises(ValueError):
                engine.process(too_many_actors)
            portrait.assert_not_called()
        # 65 images for exactly 64 actors exceed the image limit, not the actor limit.
        too_many_images = [("a0", "/p/first.jpg"), ("a0", "/p/second.jpg")]
        too_many_images += [(f"a{i}", f"/p/{i}.jpg") for i in range(1, 64)]
        self.assertEqual(len(too_many_images), 65)
        self.assertEqual(len({key for key, _ in too_many_images}), 64)
        with self.assertRaises(ValueError):
            engine.process(request(too_many_images, []))
        # The protocol error stays terse and the worker recovers for the next line.
        output = io.StringIO()
        valid = json.dumps(request([], [])).encode() + b"\n"
        with contextlib.redirect_stdout(output):
            worker.run(engine, io.BytesIO(json.dumps(too_many_actors).encode() + b"\n" + valid))
        self.assertEqual([json.loads(line) for line in output.getvalue().splitlines()],
                         [{"ok": False, "error": "request"}, {"ok": True, "referenceCount": 0, "frames": []}])

    def test_actor_key_format_duplicates_and_invalid_portrait_paths(self):
        engine = object.__new__(worker.Engine)
        valid = ["a", "a", "A-z_09", "x" * 80]
        def portrait(path):
            if path in ("", "/missing.jpg"):
                raise ValueError("invalid file")
            return np.array([1., 0.])
        with patch.object(engine, "portrait", side_effect=portrait):
            result = engine.process(request(
                [("a", "/ok.jpg"), (valid[2], "/ok2.jpg"), (valid[3], "/ok3.jpg"),
                 ("b", "/missing.jpg"), ("c", ""), (valid[1], "/ok4.jpg")], []))
        # Duplicate keys, boundary lengths and malformed paths: only embedded images count.
        self.assertEqual(result, {"ok": True, "referenceCount": 4, "frames": []})
        for bad in ["", "x" * 81, "bad key", "a.b", "a/b", "ä", "a\n", 7, None]:
            with self.assertRaises(ValueError, msg=repr(bad)):
                engine.process(request([("ok", "/p/a.jpg"), (bad, "/p/b.jpg")], []))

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

    def test_same_actor_multiple_references_and_group_portrait(self):
        results = self.engine.process(request([("a", self.first), ("a", self.second)],
                                             [tile(self.first), tile(self.second)]))
        self.assertEqual(results["referenceCount"], 2)
        for frame in results["frames"]:
            self.assertEqual([x["key"] for x in frame["matches"]], ["a"])
            self.assertGreater(frame["matches"][0]["score"], .65)
        group = np.hstack([cv.imread(str(path)) for path in (self.first, self.second)])
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "group.jpg"
            path.write_bytes(cv.imencode(".jpg", group)[1].tobytes())
            self.assertEqual(self.engine.process(request([("g", path)], []))["referenceCount"], 0)

    def test_margin_is_between_actors_not_between_images(self):
        # Wrong person "b" stays far below a; different views of the same actor still pass.
        results = self.engine.process(request([("a", self.first), ("b", self.other)],
                                              [tile(self.first), tile(self.second)]))
        self.assertEqual(results["referenceCount"], 2)
        for frame in results["frames"]:
            self.assertEqual([x["key"] for x in frame["matches"]], ["a"])
            self.assertGreater(frame["matches"][0]["score"], .65)
        # Two different actors with the identical reference image are ambiguous (margin 0).
        ambiguous = self.engine.process(request([("a", self.first), ("b", self.first)], [tile(self.second)]))
        self.assertEqual(ambiguous["referenceCount"], 2)
        self.assertEqual(ambiguous["frames"][0]["matches"], [])

    def test_64_references_for_32_actors_with_many_images_for_one_actor(self):
        refs = [("a", self.first if i % 2 else self.second) for i in range(33)]
        refs += [(f"b{i}", self.other) for i in range(31)]
        self.assertEqual(len(refs), 64)
        self.assertEqual(len({key for key, _ in refs}), 32)
        results = self.engine.process(request(refs, [tile(self.first), tile(self.second)]))
        self.assertEqual(results["referenceCount"], 64)
        for frame in results["frames"]:
            self.assertEqual([x["key"] for x in frame["matches"]], ["a"])
            self.assertGreater(frame["matches"][0]["score"], .65)


if __name__ == "__main__":
    unittest.main()
