"""Smart X-Ray local OpenCV worker. One JSON request and response per line.

Run in isolated mode with the server-owned interpreter. The parent chooses all
paths. Feature vectors stay in the process, never in messages or on disk.
"""
from __future__ import annotations

import argparse
import base64
from collections import OrderedDict
import hashlib
import json
import math
import os
from pathlib import Path
import re
import stat
import sys

MIB = 1024 * 1024
MAX_LINE = 16 * MIB
MAX_PORTRAITS = 64
MAX_ACTORS = 64
MAX_FRAMES = 16
MAX_MATCHES = 8
MODELS = {
    "face_detection_yunet_2023mar.onnx":
        "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4",
    "face_recognition_sface_2021dec.onnx":
        "0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79",
}


class BudgetExceeded(Exception):
    """Terminate this worker before publishing any results for the request."""


if os.name == "nt":
    # A Windows venv can launch the interpreter through a separate stub.
    # Measure the actual worker, not just the parent-visible stub's memory.
    import ctypes

    class ProcessMemory(ctypes.Structure):
        _fields_ = [
            ("size", ctypes.c_uint32), ("page_faults", ctypes.c_uint32),
            ("peak", ctypes.c_size_t), ("working_set", ctypes.c_size_t),
            ("other_counters", ctypes.c_size_t * 6),
        ]

    def working_set():
        info = ProcessMemory()
        info.size = ctypes.sizeof(info)
        if not ctypes.windll.psapi.GetProcessMemoryInfo(
                ctypes.c_void_p(-1), ctypes.byref(info), info.size):
            raise OSError("process counters unavailable")
        return info.working_set

else:
    def working_set():
        with open("/proc/self/statm", "rb") as stream:
            return int(stream.read(256).split()[1]) * os.sysconf("SC_PAGE_SIZE")


def check_budget():
    if working_set() > memory_limit:
        raise BudgetExceeded


def load_libraries(threads: int, memory_mb: int):
    """Apply image allocation limits before importing OpenCV."""
    global cv, np, memory_limit
    memory_limit = memory_mb * MIB
    for key in ("OPENBLAS_NUM_THREADS", "OMP_NUM_THREADS", "MKL_NUM_THREADS"):
        os.environ[key] = "1"
    budget = min(96, max(8, memory_mb // 5)) * MIB
    os.environ["OPENCV_IO_MAX_IMAGE_PIXELS"] = str(budget // 3)
    os.environ["OPENCV_IO_MAX_IMAGE_WIDTH"] = "16384"
    os.environ["OPENCV_IO_MAX_IMAGE_HEIGHT"] = "16384"
    os.environ["OPENCV_LOG_LEVEL"] = "SILENT"
    import cv2 as cv
    import numpy as np
    cv.setNumThreads(max(1, min(8, threads)))
    cv.ocl.setUseOpenCL(False)


def checked_file(name: str, limit: int):
    if (not isinstance(name, str) or len(name) > 4096 or not os.path.isabs(name)
            or name.startswith(("//", "\\")) or "\x00" in name):
        raise ValueError("local file expected")
    info = os.stat(name, follow_symlinks=False)
    if not stat.S_ISREG(info.st_mode) or not 0 < info.st_size <= limit:
        raise ValueError("invalid file")
    return name, info.st_size, info.st_mtime_ns


def model_files(directory: Path):
    for name, expected in MODELS.items():
        path = str(directory / name)
        checked_file(path, 48 * MIB)
        digest = hashlib.sha256()
        with open(path, "rb") as stream:
            for block in iter(lambda: stream.read(MIB), b""):
                digest.update(block)
        if digest.hexdigest() != expected:
            raise ValueError("wrong model")
        yield path


def integer(value, low, high):
    if type(value) is not int or not low <= value <= high:
        raise ValueError("integer out of bounds")
    return value


def decode(data: bytes, portrait=False):
    jpeg = data.startswith(b"\xff\xd8\xff")
    png = data.startswith(b"\x89PNG\r\n\x1a\n")
    webp = data.startswith(b"RIFF") and data[8:12] == b"WEBP"
    if not jpeg and not (portrait and (png or webp)):
        raise ValueError("unknown image format")
    # No VideoCapture, filesystem image plugins, temporary images or network IO.
    image = cv.imdecode(np.frombuffer(data, np.uint8), cv.IMREAD_COLOR | cv.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("invalid image")
    check_budget()
    return image


def read_image(info, portrait=False):
    path, size, changed = info
    with open(path, "rb") as stream:
        current = os.fstat(stream.fileno())
        if (current.st_size, current.st_mtime_ns) != (size, changed):
            raise ValueError("image changed")
        return decode(stream.read(size), portrait)


def identify(feature, keys, vectors, threshold, margin, twin_groups=(), twin_margin=.15):
    """Top-1 with an absolute score floor and a runner-up margin between actors.

    keys is aligned with vectors: several reference images may name the same
    actor. Each actor is represented by its best matching image, so a second
    image of the winner can never become its own runner-up.
    """
    if not keys:
        return None
    scores = vectors @ feature
    if not np.isfinite(scores).all():
        return None
    best = {}
    for key, value in zip(keys, scores):
        value = float(value)
        if key not in best or value > best[key]:
            best[key] = value
    ranked = sorted(best.items(), key=lambda item: item[1], reverse=True)
    key, score = ranked[0]
    if score < threshold:
        return None
    if len(ranked) > 1:
        runner_up = ranked[1][0]
        required = margin
        if any(key in group and runner_up in group for group in twin_groups):
            required = max(required, twin_margin)
        if score - ranked[1][1] < required:
            return None
    return key, min(1., score)


class Engine:
    def __init__(self, models):
        yunet, sface = model_files(models)
        self.detector = cv.FaceDetectorYN.create(yunet, "", (320, 320), 0.85, 0.3, 500)
        self.recognizer = cv.FaceRecognizerSF.create(sface, "")
        self.references = OrderedDict()
        self.sheet = self.sheet_id = None

    def frame(self, frame):
        if frame.get("jpeg") is not None:
            data = frame["jpeg"]
            if frame.get("path") is not None or not isinstance(data, str) or len(data) > 1398104:
                raise ValueError("invalid inline JPEG")
            return decode(base64.b64decode(data, validate=True))

        columns = integer(frame["columns"], 1, 64)
        rows = integer(frame["rows"], 1, 64)
        index = integer(frame["index"], 0, columns * rows - 1)
        info = checked_file(frame["path"], 16 * MIB)
        if self.sheet_id != info:
            self.sheet_id = self.sheet = None
            self.sheet = read_image(info)
            self.sheet_id = info
        height, width = self.sheet.shape[:2]
        if height % rows or width % columns:
            raise ValueError("incomplete tile grid")
        h, w = height // rows, width // columns
        row, col = divmod(index, columns)
        return self.sheet[row*h:(row+1)*h, col*w:(col+1)*w]

    def detect(self, image):
        height, width = image.shape[:2]
        if max(height, width) > 640:
            factor = 640 / max(height, width)
            image = cv.resize(image, None, fx=factor, fy=factor, interpolation=cv.INTER_AREA)
        height, width = image.shape[:2]
        if max(height, width) < 128 or min(height, width) < 72:
            raise ValueError("image too small")
        self.detector.setInputSize((width, height))
        _, faces = self.detector.detect(image)
        return image, [] if faces is None else faces

    def feature(self, image, face):
        # Reject tiny, truncated or unreliable detections before running SFace.
        height, width = image.shape[:2]
        x, y, w, h = face[:4]
        if (not np.isfinite(face).all() or w < 32 or h < 36
                or x < -0.12*w or y < -0.12*h or x + 0.88*w > width or y + 0.88*h > height
                or np.linalg.norm(face[4:6] - face[6:8]) < 12):
            return None
        aligned = self.recognizer.alignCrop(image, face)
        vec = self.recognizer.feature(aligned).reshape(-1)
        norm = np.linalg.norm(vec)
        return vec / norm if math.isfinite(norm) and norm > 1e-6 else None

    def portrait(self, path):
        info = checked_file(path, 8 * MIB)
        if info in self.references:
            self.references.move_to_end(info)
            return self.references[info]
        image, faces = self.detect(read_image(info, portrait=True))
        # A poster or group portrait must never silently select the first face.
        vector = None
        if len(faces) == 1 and faces[0][-1] >= 0.90:
            vector = self.feature(image, faces[0])
        self.references[info] = vector
        if len(self.references) > 96:
            self.references.popitem(last=False)
        return vector

    def scan(self, frame, keys, vectors, threshold, margin, twin_groups=(), twin_margin=.15):
        image, faces = self.detect(self.frame(frame))
        found = {}
        usable = len(faces) == 0
        # Bound inference time on crowded shots and prefer larger faces.
        for face in sorted(faces, key=lambda f: f[2] * f[3], reverse=True)[:MAX_MATCHES]:
            feature = self.feature(image, face)
            if feature is None:
                continue
            usable = True
            result = identify(feature, keys, vectors, threshold, margin, twin_groups, twin_margin)
            if result is not None:
                key, score = result
                found[key] = max(score, found.get(key, 0))
        return usable, [{"key": k, "score": s} for k, s in found.items()]

    def process(self, obj):
        check_budget()
        portraits, frames = obj["portraits"], obj["frames"]
        threshold, margin = float(obj["threshold"]), float(obj["margin"])
        twin_margin = float(obj.get("twinMargin", .15))
        raw_groups = obj.get("twinGroups", [])
        if raw_groups is None:
            raw_groups = []
        if (not isinstance(portraits, list) or len(portraits) > MAX_PORTRAITS
                or not isinstance(frames, list) or len(frames) > MAX_FRAMES
                or not 0.40 <= threshold <= 1 or not 0.01 <= margin <= 1
                or not 0.10 <= twin_margin <= 1 or not isinstance(raw_groups, list)
                or len(raw_groups) > MAX_ACTORS // 2):
            raise ValueError("invalid request")
        actors = set()
        for p in portraits:
            key = p["key"]
            if not isinstance(key, str) or not re.fullmatch(r"[a-zA-Z0-9_-]{1,80}", key):
                raise ValueError("invalid key")
            actors.add(key)
        if len(actors) > MAX_ACTORS:
            raise ValueError("too many actors")
        twin_groups = []
        grouped = set()
        for group in raw_groups:
            if (not isinstance(group, list) or not 2 <= len(group) <= MAX_ACTORS
                    or any(not isinstance(key, str) or key not in actors or key in grouped
                           for key in group)):
                raise ValueError("invalid twin group")
            unique = frozenset(group)
            if len(unique) != len(group):
                raise ValueError("invalid twin group")
            grouped.update(group)
            twin_groups.append(unique)
        refs = []
        for p in portraits:
            key = p["key"]
            try:
                vec = self.portrait(p["path"])
                if vec is not None:
                    refs.append((key, vec))
            except (OSError, ValueError, cv.error):
                continue
            check_budget()
        # One score per embedded reference image; keys identify the actor. The
        # same key may occur several times and different keys may share a path.
        keys = [key for key, _ in refs]
        vectors = np.array([vec for _, vec in refs], dtype=np.float32)
        output = []
        for frame in frames:
            time = integer(frame["atMs"], 0, 172_800_000)
            usable, matches = False, []
            if keys:
                try:
                    usable, matches = self.scan(frame, keys, vectors, threshold, margin,
                                                twin_groups, twin_margin)
                except (KeyError, OSError, TypeError, ValueError, cv.error):
                    pass
            output.append({"atMs": time, "usable": usable, "matches": matches})
            check_budget()
        return {"ok": True, "referenceCount": len(refs), "frames": output}


def respond(obj):
    print(json.dumps(obj, separators=(",", ":"), allow_nan=False), flush=True)


def run(engine, stream):
    while line := stream.readline(MAX_LINE + 1):
        if len(line) > MAX_LINE:
            while line and not line.endswith(b"\n"):
                line = stream.readline(MAX_LINE + 1)
            respond({"ok": False, "error": "size"})
            continue
        try:
            respond(engine.process(json.loads(line)))
        except (BudgetExceeded, MemoryError):
            respond({"ok": False, "error": "budget"})
            return 3
        except (ValueError, KeyError, TypeError, OverflowError, RecursionError):
            respond({"ok": False, "error": "request"})
        except Exception:
            respond({"ok": False, "error": "inference"})
    return 0


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--models", type=Path, required=True)
    parser.add_argument("--threads", type=int, default=1)
    parser.add_argument("--memory-mb", type=int, default=512)
    args = parser.parse_args()
    # Keep errors from native libraries, including incidental filenames, private.
    with open(os.devnull, "w") as quiet:
        os.dup2(quiet.fileno(), sys.stderr.fileno())
    try:
        load_libraries(args.threads, args.memory_mb)
        engine = Engine(args.models)
    except Exception:
        respond({"ok": False, "error": "initialization"})
        return 2
    return run(engine, sys.stdin.buffer)


if __name__ == "__main__":
    sys.exit(main())
