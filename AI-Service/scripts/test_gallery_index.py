import hashlib
import json
import tempfile
import unittest
from pathlib import Path

import faiss
import numpy as np

from gallery_index import GalleryIndex


class GalleryIndexTests(unittest.TestCase):
    def setUp(self):
        self.temporary_directory = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary_directory.name)
        self.gallery_dir = self.root / "gallery"
        self.pet_dir = self.gallery_dir / "PET001"
        self.pet_dir.mkdir(parents=True)
        self.index_path = self.root / "pets.faiss"
        self.mapping_path = self.root / "mapping.json"
        self.state_path = self.root / "gallery_state.json"

        legacy_index = faiss.IndexFlatIP(2)
        legacy_index.add(np.asarray([[1.0, 0.0]], dtype=np.float32))
        faiss.write_index(legacy_index, str(self.index_path))
        image_bytes = b"existing image"
        (self.pet_dir / "one.jpg").write_bytes(image_bytes)
        self.mapping_path.write_text(
            json.dumps([{
                "pet_id": "PET001",
                "image": "gallery\\PET001\\one.jpg",
            }]),
            encoding="utf-8",
        )
        self.store = GalleryIndex(
            self.index_path,
            self.mapping_path,
            self.state_path,
            self.gallery_dir,
        )

    def tearDown(self):
        self.temporary_directory.cleanup()

    def test_upsert_is_idempotent_and_replaces_only_the_changed_image(self):
        existing_hash = hashlib.sha256(b"existing image").hexdigest()
        self.assertFalse(self.store.upsert_image(
            "PET001",
            "gallery/PET001/one.jpg",
            existing_hash,
            np.asarray([1.0, 0.0], dtype=np.float32),
        ))
        self.assertTrue(self.store.upsert_image(
            "PET001",
            "gallery/PET001/copy.jpg",
            existing_hash,
            np.asarray([1.0, 0.0], dtype=np.float32),
        ))
        self.assertEqual(self.store.vector_count, 1)

        replacement_hash = hashlib.sha256(b"replacement image").hexdigest()
        self.assertTrue(self.store.upsert_image(
            "PET001",
            "gallery/PET001/one.jpg",
            replacement_hash,
            np.asarray([0.0, 1.0], dtype=np.float32),
        ))
        self.assertEqual(self.store.vector_count, 2)

        self.assertTrue(self.store.delete_image("PET001", "gallery/PET001/one.jpg"))
        self.assertEqual(self.store.vector_count, 1)
        self.assertTrue(self.store.delete_image("PET001", "gallery/PET001/copy.jpg"))
        self.assertEqual(self.store.vector_count, 0)

        reloaded = GalleryIndex(
            self.index_path,
            self.mapping_path,
            self.state_path,
            self.gallery_dir,
        )
        self.assertEqual(reloaded.vector_count, 0)
        self.assertTrue(reloaded.is_consistent)

    def test_delete_pet_removes_only_that_pets_vectors(self):
        second_hash = hashlib.sha256(b"another pet image").hexdigest()
        self.store.upsert_image(
            "PET002",
            "gallery/PET002/two.jpg",
            second_hash,
            np.asarray([0.0, 1.0], dtype=np.float32),
        )

        self.assertEqual(self.store.delete_pet("PET001"), 1)
        self.assertEqual(self.store.vector_count, 1)
        self.assertEqual(self.store.delete_pet("PET001"), 0)
        self.assertTrue(self.store.is_consistent)

        reloaded = GalleryIndex(
            self.index_path,
            self.mapping_path,
            self.state_path,
            self.gallery_dir,
        )
        self.assertEqual(reloaded.vector_count, 1)
        self.assertEqual(reloaded.search(np.asarray([0.0, 1.0]), 5)[0]["pet_id"], "PET002")


if __name__ == "__main__":
    unittest.main()
