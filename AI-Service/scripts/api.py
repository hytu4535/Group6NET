import asyncio
import hashlib
import os
import re
import secrets
import uuid
from pathlib import Path
from typing import Annotated

import cv2
import numpy as np
import onnxruntime as ort
from fastapi import Depends, FastAPI, File, Header, HTTPException, UploadFile
from pet_detector import DogCatDetector
from gallery_index import GalleryIndex
from runtime_paths import (
    DETECTOR_MODEL_PATH,
    GALLERY_DIR,
    INDEX_PATH,
    MAPPING_PATH,
    MODEL_PATH,
    RECOGNITION_DIR,
    STATE_PATH,
)

# ============================================================
# CONFIG
# ============================================================

MATCH_THRESHOLD = 0.75
MAYBE_THRESHOLD = 0.60

TOP_K = 30
MAX_LIVE_FRAME_BYTES = 5 * 1024 * 1024
MAX_GALLERY_IMAGE_BYTES = 5 * 1024 * 1024
IMAGE_EXTENSIONS = {
    "image/jpeg": ".jpg",
    "image/png": ".png",
    "image/webp": ".webp",
}
GALLERY_EXTENSIONS = {".jpg", ".jpeg", ".png", ".webp"}
GALLERY_API_KEY = os.getenv("PET_AI_API_KEY", "")


def store_recognition_image(image_bytes: bytes, content_type: str) -> str:
    RECOGNITION_DIR.mkdir(parents=True, exist_ok=True)
    extension = IMAGE_EXTENSIONS.get(content_type.lower(), ".img")
    image_path = RECOGNITION_DIR / f"{uuid.uuid4().hex}{extension}"
    with image_path.open("xb") as image_file:
        image_file.write(image_bytes)
    return image_path.name


# ============================================================
# LOAD MODEL
# ============================================================

print("[INFO] Loading ONNX model...")

session = ort.InferenceSession(
    str(MODEL_PATH),
    providers=["CPUExecutionProvider"]
)

input_name = session.get_inputs()[0].name

print(f"[OK] Model loaded: {MODEL_PATH}")

print("[INFO] Loading dog/cat detector...")
pet_detector = DogCatDetector(DETECTOR_MODEL_PATH)
print(f"[OK] Detector loaded: {DETECTOR_MODEL_PATH}")


# ============================================================
# LOAD FAISS
# ============================================================

print("[INFO] Loading FAISS index and mapping...")
gallery_index = GalleryIndex(INDEX_PATH, MAPPING_PATH, STATE_PATH, GALLERY_DIR)
print(f"[OK] FAISS loaded: {gallery_index.vector_count} vectors")


# ============================================================
# FASTAPI
# ============================================================

app = FastAPI(
    title="Pet Recognition AI",
    description="AI service for individual pet recognition",
    version="1.0.0"
)


# ============================================================
# IMAGE PREPROCESSING
# ============================================================

def preprocess_image(image_bytes: bytes) -> np.ndarray:
    """
    Convert uploaded image into model input:
    RGB -> resize 224x224 -> ImageNet normalization
    """

    image_array = np.frombuffer(image_bytes, dtype=np.uint8)

    image = cv2.imdecode(
        image_array,
        cv2.IMREAD_COLOR
    )

    if image is None:
        raise ValueError("Cannot read image")

    # BGR -> RGB
    image = cv2.cvtColor(
        image,
        cv2.COLOR_BGR2RGB
    )

    # Resize
    image = cv2.resize(
        image,
        (224, 224)
    )

    # float32
    image = image.astype(np.float32) / 255.0

    # ImageNet normalization
    mean = np.array(
        [0.485, 0.456, 0.406],
        dtype=np.float32
    )

    std = np.array(
        [0.229, 0.224, 0.225],
        dtype=np.float32
    )

    image = (image - mean) / std

    # HWC -> CHW
    image = np.transpose(
        image,
        (2, 0, 1)
    )

    # Add batch dimension
    image = np.expand_dims(
        image,
        axis=0
    )

    return image.astype(np.float32)


# ============================================================
# EMBEDDING
# ============================================================

def extract_embedding(image_bytes: bytes) -> np.ndarray:

    image = preprocess_image(image_bytes)

    output = session.run(
        None,
        {
            input_name: image
        }
    )[0]

    embedding = output[0].astype(np.float32)

    # L2 normalize
    norm = np.linalg.norm(embedding)

    if norm == 0:
        raise ValueError("Embedding norm is zero")

    embedding = embedding / norm

    return embedding


# ============================================================
# SEARCH FAISS
# ============================================================

def search_gallery(
    embedding: np.ndarray,
    top_k: int = TOP_K
):
    return gallery_index.search(embedding, top_k)

# ============================================================
# DETERMINE STATUS
# ============================================================

def determine_status(results):

    if not results:
        return "NOT_RECOGNIZED"

    best_similarity = results[0]["similarity"]

    if best_similarity >= MATCH_THRESHOLD:
        return "MATCH"

    if best_similarity >= MAYBE_THRESHOLD:
        return "MAYBE"

    return "NOT_RECOGNIZED"


def detect_and_recognize_frame(image_bytes: bytes) -> dict:
    image = cv2.imdecode(
        np.frombuffer(image_bytes, dtype=np.uint8),
        cv2.IMREAD_COLOR,
    )
    if image is None:
        raise ValueError("Cannot read camera frame.")

    frame_height, frame_width = image.shape[:2]
    detections = []
    for detection in pet_detector.detect(image):
        left, top, right, bottom = detection.box
        padding = max(2, int(max(right - left, bottom - top) * 0.05))
        crop = image[
            max(0, top - padding):min(frame_height, bottom + padding),
            max(0, left - padding):min(frame_width, right + padding),
        ]
        encoded, crop_bytes = cv2.imencode(
            ".jpg",
            crop,
            [cv2.IMWRITE_JPEG_QUALITY, 92],
        )
        if not encoded:
            raise RuntimeError("The detected pet crop could not be encoded.")

        candidates = search_gallery(
            extract_embedding(crop_bytes.tobytes())
        )
        detections.append(
            {
                "bbox": {
                    "x": left,
                    "y": top,
                    "width": right - left,
                    "height": bottom - top,
                },
                "confidence": detection.confidence,
                "status": determine_status(candidates),
                "candidates": [
                    {
                        "pet_id": candidate["pet_id"],
                        "similarity": candidate["similarity"],
                    }
                    for candidate in candidates
                ],
            }
        )

    return {
        "width": frame_width,
        "height": frame_height,
        "detections": detections,
    }


# ============================================================
# HEALTH
# ============================================================

@app.get("/health")
def health():
    if gallery_index.vector_count == 0 or not gallery_index.is_consistent:
        raise HTTPException(
            status_code=503,
            detail="Model/vector index is not ready or its mapping is inconsistent.",
        )

    return {
        "status": "ok",
        "ready": True,
        "model": "pet-recognition-base",
        "embedding_dimension": gallery_index.dimension,
        "gallery_vectors": gallery_index.vector_count,
        "detector": "YOLOX dog/cat",
    }


def require_gallery_api_key(
    supplied_key: Annotated[str | None, Header(alias="X-Pet-AI-Key")] = None,
) -> None:
    if not GALLERY_API_KEY:
        raise HTTPException(
            status_code=503,
            detail="Gallery synchronization is not configured.",
        )
    if supplied_key is None or not secrets.compare_digest(supplied_key, GALLERY_API_KEY):
        raise HTTPException(status_code=401, detail="Invalid gallery synchronization key.")


def resolve_gallery_image(pet_id: int, image_name: str):
    if pet_id <= 0 or not re.fullmatch(r"[A-Za-z0-9._-]+", image_name):
        raise HTTPException(status_code=400, detail="Invalid pet or image identifier.")
    if Path(image_name).suffix.lower() not in GALLERY_EXTENSIONS:
        raise HTTPException(status_code=400, detail="Unsupported gallery image format.")

    pet_code = f"PET{pet_id:03d}"
    pet_directory = (GALLERY_DIR / pet_code).resolve()
    image_path = (pet_directory / image_name).resolve()
    if image_path.parent != pet_directory:
        raise HTTPException(status_code=400, detail="Invalid gallery image path.")
    return pet_code, image_path, f"gallery/{pet_code}/{image_name}"


@app.put("/api/ai/gallery/pets/{pet_id}/images/{image_name}")
async def register_gallery_image(
    pet_id: int,
    image_name: str,
    _: Annotated[None, Depends(require_gallery_api_key)],
):
    pet_code, image_path, relative_path = resolve_gallery_image(pet_id, image_name)
    try:
        if image_path.stat().st_size > MAX_GALLERY_IMAGE_BYTES:
            raise HTTPException(status_code=413, detail="Gallery image exceeds the 5 MB limit.")
        image_bytes = await asyncio.to_thread(image_path.read_bytes)
    except FileNotFoundError as exception:
        raise HTTPException(status_code=404, detail="Gallery image was not found.") from exception

    try:
        embedding = await asyncio.to_thread(extract_embedding, image_bytes)
    except ValueError as exception:
        raise HTTPException(status_code=400, detail=str(exception)) from exception

    image_hash = hashlib.sha256(image_bytes).hexdigest()
    changed = await asyncio.to_thread(
        gallery_index.upsert_image,
        pet_code,
        relative_path,
        image_hash,
        embedding,
    )
    return {
        "status": "registered" if changed else "unchanged",
        "pet_id": pet_code,
        "image_key": image_name,
        "gallery_vectors": gallery_index.vector_count,
    }


@app.delete("/api/ai/gallery/pets/{pet_id}/images/{image_name}")
async def delete_gallery_image(
    pet_id: int,
    image_name: str,
    _: Annotated[None, Depends(require_gallery_api_key)],
):
    pet_code, _, relative_path = resolve_gallery_image(pet_id, image_name)
    removed = await asyncio.to_thread(
        gallery_index.delete_image,
        pet_code,
        relative_path,
    )
    return {
        "status": "removed" if removed else "unchanged",
        "pet_id": pet_code,
        "image_key": image_name,
        "gallery_vectors": gallery_index.vector_count,
    }


@app.delete("/api/ai/gallery/pets/{pet_id}")
async def delete_gallery_pet(
    pet_id: int,
    _: Annotated[None, Depends(require_gallery_api_key)],
):
    if pet_id <= 0:
        raise HTTPException(status_code=400, detail="Invalid pet identifier.")
    pet_code = f"PET{pet_id:03d}"
    removed = await asyncio.to_thread(gallery_index.delete_pet, pet_code)
    return {
        "status": "removed" if removed else "unchanged",
        "pet_id": pet_code,
        "removed_vectors": removed,
        "gallery_vectors": gallery_index.vector_count,
    }


# ============================================================
# LIVE CAMERA DETECTION
# ============================================================

@app.post("/api/ai/detect-live")
async def detect_live(
    file: Annotated[UploadFile, File()],
):
    if not file.content_type or not file.content_type.startswith("image/"):
        raise HTTPException(
            status_code=400,
            detail="File must be an image.",
        )

    image_bytes = await file.read(MAX_LIVE_FRAME_BYTES + 1)
    if not image_bytes:
        raise HTTPException(status_code=400, detail="Camera frame is empty.")
    if len(image_bytes) > MAX_LIVE_FRAME_BYTES:
        raise HTTPException(status_code=413, detail="Camera frame exceeds the 5 MB limit.")

    try:
        result = await asyncio.to_thread(
            detect_and_recognize_frame,
            image_bytes,
        )
    except ValueError as exception:
        raise HTTPException(
            status_code=400,
            detail=str(exception),
        ) from exception

    return result


# ============================================================
# RECOGNIZE
# ============================================================

@app.post("/api/ai/recognize")
async def recognize(
    file: UploadFile = File(...)
):

    # Check image
    if not file.content_type:
        raise HTTPException(
            status_code=400,
            detail="Missing content type"
        )

    if not file.content_type.startswith("image/"):
        raise HTTPException(
            status_code=400,
            detail="File must be an image"
        )

    try:

        # Read uploaded image
        image_bytes = await file.read()

        if not image_bytes:
            raise HTTPException(
                status_code=400,
                detail="Empty image"
            )

        # Extract embedding
        embedding = extract_embedding(
            image_bytes
        )

        image_key = await asyncio.to_thread(
            store_recognition_image,
            image_bytes,
            file.content_type,
        )

        # Search FAISS
        results = search_gallery(
            embedding
        )

        # Determine status
        status = determine_status(
            results
        )

        # Best candidate
        best = results[0] if results else None

        return {
            "status": status,
            "image_key": image_key,

            "pet_id": (
                best["pet_id"]
                if best
                else None
            ),

            "similarity": (
                best["similarity"]
                if best
                else None
            ),

            "candidates": [
                {
                    "pet_id": item["pet_id"],
                    "similarity": item["similarity"]
                }
                for item in results
            ]
        }

    except HTTPException:
        raise

    except Exception as e:

        raise HTTPException(
            status_code=500,
            detail=str(e)
        )
# ============================================================
# RUN SERVER
# ============================================================

if __name__ == "__main__":
    import uvicorn

    uvicorn.run(
        app,
        host=os.getenv("PET_AI_HOST", "0.0.0.0"),
        port=int(os.getenv("PET_AI_PORT", "8000")),
    )