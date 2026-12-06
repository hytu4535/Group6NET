import hashlib

import faiss
import numpy as np

from gallery_index import write_gallery_snapshot
from pet_embedder import PetEmbedder
from runtime_paths import (
    GALLERY_DIR,
    INDEX_PATH,
    MAPPING_PATH,
    STATE_PATH,
    VECTOR_STORE_DIR,
)


def build_gallery():
    VECTOR_STORE_DIR.mkdir(parents=True, exist_ok=True)
    INDEX_PATH.parent.mkdir(parents=True, exist_ok=True)
    MAPPING_PATH.parent.mkdir(parents=True, exist_ok=True)

    embedder = PetEmbedder()

    vectors = []
    entries = {}
    content_ids = {}
    next_id = 0

    # Mỗi thư mục con = một PetID
    #
    # gallery/
    # ├── PET001/
    # │   ├── 1.jpg
    # │   └── 2.jpg
    # │
    # └── PET002/
    #     └── 1.jpg

    if not GALLERY_DIR.exists():
        print(f"[ERROR] Gallery chưa tồn tại:")
        print(GALLERY_DIR)
        return

    pet_dirs = [
        path
        for path in GALLERY_DIR.iterdir()
        if path.is_dir()
    ]

    if not pet_dirs:
        print("[ERROR] Chưa có Pet nào trong gallery.")
        return

    for pet_dir in sorted(pet_dirs):
        pet_id = pet_dir.name

        image_files = []

        for extension in ("*.jpg", "*.jpeg", "*.png", "*.webp"):
            image_files.extend(
                pet_dir.glob(extension)
            )

        if not image_files:
            print(
                f"[WARNING] {pet_id} không có ảnh."
            )
            continue

        print(f"\nProcessing {pet_id}...")

        for image_path in sorted(image_files):
            try:
                relative_image = image_path.relative_to(GALLERY_DIR.parent).as_posix()
                image_hash = hashlib.sha256(image_path.read_bytes()).hexdigest()
                content_key = (pet_id, image_hash)
                existing_id = content_ids.get(content_key)
                if existing_id is not None:
                    entries[existing_id]["images"].append(relative_image)
                    print(f"  [OK] {image_path.name} (duplicate content)")
                    continue

                embedding = embedder.embed(
                    str(image_path)
                )

                vectors.append(embedding)
                entries[next_id] = {
                    "pet_id": pet_id,
                    "images": [relative_image],
                    "sha256": image_hash,
                }
                content_ids[content_key] = next_id
                next_id += 1

                print(
                    f"  [OK] {image_path.name}"
                )

            except Exception as e:
                print(
                    f"  [ERROR] {image_path.name}: {e}"
                )

    if not vectors:
        print("[ERROR] Không tạo được embedding nào.")
        return

    matrix = np.asarray(
        vectors,
        dtype=np.float32,
    )

    # Embedding đã L2 normalize.
    # Inner Product = cosine similarity.
    dimension = matrix.shape[1]

    index = faiss.IndexIDMap2(faiss.IndexFlatIP(dimension))
    index.add_with_ids(matrix, np.asarray(list(entries), dtype=np.int64))
    write_gallery_snapshot(
        index,
        entries,
        next_id,
        INDEX_PATH,
        MAPPING_PATH,
        STATE_PATH,
    )

    print("\n==============================")
    print("FAISS GALLERY CREATED")
    print("==============================")
    print(f"Vectors : {index.ntotal}")
    print(f"Dimension: {dimension}")
    print(f"State   : {STATE_PATH}")


if __name__ == "__main__":
    build_gallery()