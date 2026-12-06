from __future__ import annotations

import json
import hashlib
import logging
import os
import uuid
from pathlib import Path, PurePosixPath
from threading import RLock
from typing import Any

import faiss
import numpy as np

logger = logging.getLogger(__name__)


def normalize_image_path(value: str) -> str:
    normalized = value.replace("\\", "/")
    parts = PurePosixPath(normalized).parts
    if (
        len(parts) != 3
        or parts[0] != "gallery"
        or not parts[1].startswith("PET")
        or not parts[1][3:].isdigit()
        or not parts[2]
        or parts[2] in {".", ".."}
    ):
        raise ValueError("Gallery image path is invalid.")
    return "/".join(parts)


class GalleryIndex:
    def __init__(
        self,
        index_path: Path,
        mapping_path: Path,
        state_path: Path,
        gallery_dir: Path,
    ) -> None:
        self._index_path = index_path
        self._mapping_path = mapping_path
        self._state_path = state_path
        self._gallery_dir = gallery_dir
        self._lock = RLock()
        self.index, self.entries, self.next_id = self._load()

    @property
    def vector_count(self) -> int:
        with self._lock:
            return self.index.ntotal

    @property
    def dimension(self) -> int:
        with self._lock:
            return self.index.d

    @property
    def is_consistent(self) -> bool:
        with self._lock:
            return self.index.ntotal == len(self.entries) == len(self._index_ids(self.index))

    def search(self, embedding: np.ndarray, top_k: int) -> list[dict[str, Any]]:
        with self._lock:
            if self.index.ntotal == 0:
                return []

            query = np.asarray(embedding, dtype=np.float32).reshape(1, -1)
            similarities, vector_ids = self.index.search(
                query,
                min(top_k, self.index.ntotal),
            )
            pet_results: dict[str, dict[str, Any]] = {}
            for vector_id, similarity in zip(vector_ids[0], similarities[0]):
                entry = self.entries.get(int(vector_id))
                if entry is None:
                    continue

                pet_id = entry["pet_id"]
                score = float(similarity)
                if pet_id not in pet_results or score > pet_results[pet_id]["similarity"]:
                    pet_results[pet_id] = {
                        "pet_id": pet_id,
                        "similarity": score,
                        "image": entry["images"][0],
                    }

            return sorted(
                pet_results.values(),
                key=lambda item: item["similarity"],
                reverse=True,
            )[:5]

    def upsert_image(
        self,
        pet_code: str,
        image_path: str,
        image_hash: str,
        embedding: np.ndarray,
    ) -> bool:
        image_path = normalize_image_path(image_path)
        if PurePosixPath(image_path).parts[1] != pet_code:
            raise ValueError("Gallery image does not belong to the requested pet.")

        with self._lock:
            try:
                entries = self._copy_entries()
                index = self.index
                existing_id = next(
                    (
                        vector_id
                        for vector_id, entry in entries.items()
                        if entry["pet_id"] == pet_code and image_path in entry["images"]
                    ),
                    None,
                )
                if existing_id is not None:
                    existing = entries[existing_id]
                    if existing["sha256"] == image_hash:
                        return False
                    existing["images"].remove(image_path)
                    if not existing["images"]:
                        self._remove_vectors(index, [existing_id])
                        del entries[existing_id]

                duplicate_id = next(
                    (
                        vector_id
                        for vector_id, entry in entries.items()
                        if entry["pet_id"] == pet_code and entry["sha256"] == image_hash
                    ),
                    None,
                )
                if duplicate_id is not None:
                    entries[duplicate_id]["images"].append(image_path)
                    self._commit(index, entries, self.next_id)
                    return True

                vector_id = self.next_id
                vector = np.asarray(embedding, dtype=np.float32).reshape(1, -1)
                if vector.shape[1] != index.d:
                    raise ValueError("Embedding dimension does not match the FAISS index.")
                index.add_with_ids(vector, np.asarray([vector_id], dtype=np.int64))
                entries[vector_id] = {
                    "pet_id": pet_code,
                    "images": [image_path],
                    "sha256": image_hash,
                }
                self._commit(index, entries, vector_id + 1)
                return True
            except Exception:
                self._restore_committed_state()
                raise

    def delete_image(self, pet_code: str, image_path: str) -> bool:
        image_path = normalize_image_path(image_path)
        if PurePosixPath(image_path).parts[1] != pet_code:
            raise ValueError("Gallery image does not belong to the requested pet.")

        with self._lock:
            try:
                entries = self._copy_entries()
                index = self.index
                vector_id = next(
                    (
                        key
                        for key, entry in entries.items()
                        if entry["pet_id"] == pet_code and image_path in entry["images"]
                    ),
                    None,
                )
                if vector_id is None:
                    return False

                entries[vector_id]["images"].remove(image_path)
                if not entries[vector_id]["images"]:
                    self._remove_vectors(index, [vector_id])
                    del entries[vector_id]
                self._commit(index, entries, self.next_id)
                return True
            except Exception:
                self._restore_committed_state()
                raise

    def delete_pet(self, pet_code: str) -> int:
        with self._lock:
            try:
                entries = self._copy_entries()
                index = self.index
                vector_ids = [
                    vector_id
                    for vector_id, entry in entries.items()
                    if entry["pet_id"] == pet_code
                ]
                if not vector_ids:
                    return 0

                self._remove_vectors(index, vector_ids)
                for vector_id in vector_ids:
                    del entries[vector_id]
                self._commit(index, entries, self.next_id)
                return len(vector_ids)
            except Exception:
                self._restore_committed_state()
                raise

    def _load(self) -> tuple[Any, dict[int, dict[str, Any]], int]:
        if self._state_path.exists():
            return self._load_snapshot()

        index = faiss.read_index(str(self._index_path))
        with self._mapping_path.open("r", encoding="utf-8") as file:
            mapping = json.load(file)

        if not isinstance(mapping, list) or len(mapping) != index.ntotal:
            raise ValueError("Legacy FAISS index and mapping do not match.")

        legacy_ids = self._index_ids(index)
        if legacy_ids is None:
            legacy_ids = list(range(index.ntotal))
            vectors = index.reconstruct_n(0, index.ntotal)
            index_map = faiss.IndexIDMap2(faiss.IndexFlatIP(index.d))
            if index.ntotal:
                index_map.add_with_ids(
                    np.asarray(vectors, dtype=np.float32),
                    np.asarray(legacy_ids, dtype=np.int64),
                )
            index = index_map

        entries: dict[int, dict[str, Any]] = {}
        for vector_id, item in zip(legacy_ids, mapping):
            image_path = normalize_image_path(str(item["image"]))
            pet_code = str(item["pet_id"])
            entries[int(vector_id)] = {
                "pet_id": pet_code,
                "images": [image_path],
                "sha256": self._hash_existing_image(image_path),
            }

        next_id = max(entries, default=-1) + 1
        self._write_snapshot(index, entries, next_id)
        return index, entries, next_id

    def _load_snapshot(self) -> tuple[Any, dict[int, dict[str, Any]], int]:
        with self._state_path.open("r", encoding="utf-8") as file:
            manifest = json.load(file)
        if manifest.get("version") != 1:
            raise ValueError("Gallery index state manifest has an unsupported version.")

        index_path = self._snapshot_file(manifest["index_file"])
        mapping_path = self._snapshot_file(manifest["mapping_file"])
        index = faiss.read_index(str(index_path))
        with mapping_path.open("r", encoding="utf-8") as file:
            payload = json.load(file)
        if payload.get("version") != 2:
            raise ValueError("Gallery mapping has an unsupported version.")

        entries = {
            int(item["id"]): {
                "pet_id": str(item["pet_id"]),
                "images": [normalize_image_path(path) for path in item["images"]],
                "sha256": str(item["sha256"]),
            }
            for item in payload["entries"]
        }
        ids = self._index_ids(index)
        if ids is None or set(ids) != set(entries) or index.ntotal != len(entries):
            raise ValueError("FAISS index and gallery mapping are inconsistent.")
        return index, entries, int(payload["next_id"])

    def _commit(
        self,
        index: Any,
        entries: dict[int, dict[str, Any]],
        next_id: int,
    ) -> None:
        self._write_snapshot(index, entries, next_id)
        self.index = index
        self.entries = entries
        self.next_id = next_id

    def _restore_committed_state(self) -> None:
        self.index, self.entries, self.next_id = self._load_snapshot()

    def _write_snapshot(
        self,
        index: Any,
        entries: dict[int, dict[str, Any]],
        next_id: int,
    ) -> None:
        directory = self._state_path.parent
        directory.mkdir(parents=True, exist_ok=True)
        previous_manifest = None
        if self._state_path.exists():
            with self._state_path.open("r", encoding="utf-8") as file:
                previous_manifest = json.load(file)

        generation = uuid.uuid4().hex
        index_name = f"{self._index_path.stem}.{generation}{self._index_path.suffix}"
        mapping_name = f"{self._mapping_path.stem}.{generation}{self._mapping_path.suffix}"
        index_path = directory / index_name
        mapping_path = directory / mapping_name
        index_tmp = directory / f".{index_name}.tmp"
        mapping_tmp = directory / f".{mapping_name}.tmp"
        manifest_tmp = directory / f".{self._state_path.name}.{generation}.tmp"

        try:
            faiss.write_index(index, str(index_tmp))
            payload = {
                "version": 2,
                "next_id": next_id,
                "entries": [
                    {
                        "id": vector_id,
                        "pet_id": entry["pet_id"],
                        "images": entry["images"],
                        "sha256": entry["sha256"],
                    }
                    for vector_id, entry in sorted(entries.items())
                ],
            }
            with mapping_tmp.open("w", encoding="utf-8") as file:
                json.dump(payload, file, ensure_ascii=False, separators=(",", ":"))
                file.flush()
                os.fsync(file.fileno())

            os.replace(index_tmp, index_path)
            os.replace(mapping_tmp, mapping_path)
            with manifest_tmp.open("w", encoding="utf-8") as file:
                json.dump(
                    {
                        "version": 1,
                        "index_file": index_name,
                        "mapping_file": mapping_name,
                    },
                    file,
                    separators=(",", ":"),
                )
                file.flush()
                os.fsync(file.fileno())
            os.replace(manifest_tmp, self._state_path)
        finally:
            for temporary_path in (index_tmp, mapping_tmp, manifest_tmp):
                if temporary_path.exists():
                    temporary_path.unlink()

        if previous_manifest:
            for key in ("index_file", "mapping_file"):
                old_path = self._snapshot_file(previous_manifest[key])
                if old_path not in (index_path, mapping_path):
                    try:
                        old_path.unlink(missing_ok=True)
                    except OSError:
                        logger.warning("Could not remove previous gallery snapshot %s", old_path)

    def _snapshot_file(self, name: str) -> Path:
        if Path(name).name != name or name in {".", ".."}:
            raise ValueError("Gallery snapshot manifest contains an invalid file name.")
        return self._state_path.parent / name

    @staticmethod
    def _index_ids(index: Any) -> list[int] | None:
        if not hasattr(index, "id_map"):
            return None
        return [
            int(vector_id)
            for vector_id in faiss.vector_to_array(index.id_map).tolist()
        ]

    @staticmethod
    def _remove_vectors(index: Any, vector_ids: list[int]) -> None:
        removed = index.remove_ids(np.asarray(vector_ids, dtype=np.int64))
        if removed != len(vector_ids):
            raise RuntimeError("FAISS did not remove the expected gallery vectors.")

    def _copy_entries(self) -> dict[int, dict[str, Any]]:
        return {
            vector_id: {
                **entry,
                "images": list(entry["images"]),
            }
            for vector_id, entry in self.entries.items()
        }

    def _hash_existing_image(self, image_path: str) -> str:
        parts = PurePosixPath(image_path).parts
        source_path = self._gallery_dir / parts[1] / parts[2]
        if not source_path.is_file():
            return ""
        return hashlib.sha256(source_path.read_bytes()).hexdigest()


def write_gallery_snapshot(
    index: Any,
    entries: dict[int, dict[str, Any]],
    next_id: int,
    index_path: Path,
    mapping_path: Path,
    state_path: Path,
) -> None:
    store = GalleryIndex.__new__(GalleryIndex)
    store._index_path = index_path
    store._mapping_path = mapping_path
    store._state_path = state_path
    store._write_snapshot(index, entries, next_id)
