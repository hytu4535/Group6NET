from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from threading import Lock

import cv2
import numpy as np

_INPUT_SIZE = 640
_STRIDES = (8, 16, 32)


@dataclass(frozen=True)
class PetDetection:
    confidence: float
    box: tuple[int, int, int, int]


class DogCatDetector:
    def __init__(
        self,
        model_path: Path,
        confidence_threshold: float = 0.35,
        nms_threshold: float = 0.5,
    ) -> None:
        self.net = cv2.dnn.readNetFromONNX(str(model_path))
        self.confidence_threshold = confidence_threshold
        self.nms_threshold = nms_threshold
        self._inference_lock = Lock()

        grids = []
        strides = []
        for stride in _STRIDES:
            grid_size = _INPUT_SIZE // stride
            grid_x, grid_y = np.meshgrid(
                np.arange(grid_size),
                np.arange(grid_size),
            )
            grids.append(
                np.stack((grid_x, grid_y), axis=-1).reshape(-1, 2)
            )
            strides.append(
                np.full(grid_size * grid_size, stride, dtype=np.float32)
            )

        self._grids = np.concatenate(grids).astype(np.float32)
        self._strides = np.concatenate(strides)

    def detect(self, image: np.ndarray) -> list[PetDetection]:
        height, width = image.shape[:2]
        if height == 0 or width == 0:
            return []

        scale = min(_INPUT_SIZE / height, _INPUT_SIZE / width)
        resized_width = max(1, int(width * scale))
        resized_height = max(1, int(height * scale))

        rgb_image = cv2.cvtColor(image, cv2.COLOR_BGR2RGB)
        resized = cv2.resize(
            rgb_image,
            (resized_width, resized_height),
            interpolation=cv2.INTER_LINEAR,
        )
        padded = np.full(
            (_INPUT_SIZE, _INPUT_SIZE, 3),
            114.0,
            dtype=np.float32,
        )
        padded[:resized_height, :resized_width] = resized
        input_blob = np.transpose(padded, (2, 0, 1))[None, ...]

        with self._inference_lock:
            self.net.setInput(input_blob)
            output = self.net.forward()

        predictions = np.asarray(output, dtype=np.float32).reshape(-1, 85)
        if predictions.shape[0] != self._grids.shape[0]:
            raise RuntimeError("Unexpected YOLOX detector output shape.")

        predictions[:, :2] = (
            predictions[:, :2] + self._grids
        ) * self._strides[:, None]
        predictions[:, 2:4] = (
            np.exp(np.clip(predictions[:, 2:4], -20, 20))
            * self._strides[:, None]
        )

        class_scores = predictions[:, 4:5] * predictions[:, 5:]
        pet_class_ids = np.argmax(class_scores[:, [15, 16]], axis=1)
        scores = class_scores[np.arange(len(class_scores)), 15 + pet_class_ids]
        boxes = np.empty((len(predictions), 4), dtype=np.float32)
        boxes[:, 0] = predictions[:, 0] - predictions[:, 2] / 2
        boxes[:, 1] = predictions[:, 1] - predictions[:, 3] / 2
        boxes[:, 2:] = predictions[:, 2:4]

        detections = []
        for pet_class_id, class_id in enumerate((15, 16)):
            candidate_indices = np.flatnonzero(
                (pet_class_ids == pet_class_id)
                & (scores >= self.confidence_threshold)
            )
            if not len(candidate_indices):
                continue

            class_boxes = boxes[candidate_indices].tolist()
            class_scores_list = scores[candidate_indices].tolist()
            kept_indices = cv2.dnn.NMSBoxes(
                class_boxes,
                class_scores_list,
                self.confidence_threshold,
                self.nms_threshold,
            )
            if kept_indices is None or len(kept_indices) == 0:
                continue

            for kept_index in np.asarray(kept_indices).reshape(-1):
                prediction_index = candidate_indices[int(kept_index)]
                x, y, box_width, box_height = boxes[prediction_index]
                left = max(0, int(x / scale))
                top = max(0, int(y / scale))
                right = min(width, int((x + box_width) / scale))
                bottom = min(height, int((y + box_height) / scale))
                if right <= left or bottom <= top:
                    continue

                detections.append(
                    PetDetection(
                        confidence=float(scores[prediction_index]),
                        box=(left, top, right, bottom),
                    )
                )

        return sorted(
            detections,
            key=lambda detection: detection.confidence,
            reverse=True,
        )
