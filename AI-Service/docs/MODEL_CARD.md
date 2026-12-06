# Biometric-Pet-Identification — Model Card

**Status:** Template (to be filled as models are trained) · Format: Mitchell et al. *Model Cards*.

## Model details
- **Name:** Biometric-Pet-Identification dog re-ID (nose-print + face fusion) — v0 (planned).
- **Type:** Metric-learning embedding model + open-set thresholding head.
- **Architecture:** YOLOv8 detector → backbone (EfficientNet-B0/B2 or ResNeSt) → ArcFace/MagFace head →
  fused embedding → FAISS search → calibrated score. *(Final choices recorded in ADRs + filled here at M2/M4.)*
- **Inputs:** dog face & nose crops from phone photo/video. **Outputs:** identity embedding; at search time,
  ranked candidates + calibrated match probability + open-set verdict.

## Intended use
- **In scope:** assisting reunion of lost dogs and tracing strays to owners; shelter/vet intake matching.
- **Out of scope / prohibited:** any human identification; sole basis for euthanasia/ownership disputes;
  surveillance. Biometric-Pet-Identification output is **decision support**, not proof of ownership.

## Factors
Breed, coat colour/pattern, age, capture quality, lighting, pose. Thai soi/mixed breeds are an explicit
fairness factor (see DATA.md biases).

## Metrics (to be reported — see EVALUATION.md)
Rank-1, Rank-5, mAP (closed-set) · EER, FMR@recall (open-set) · top-K recall (UX) · ECE (calibration) ·
latency on RTX 3060.

## Evaluation data
Held-out **individuals** from PetFace (+ unseen set for verification); the Thai bootstrap set for
real-capture stress testing.

## Ethical considerations
- A false "no match" delays reunion; a false match exposes the wrong owner's contact → open-set FMR is
  the safety-critical metric, gated low.
- Owner contact is PDPA-sensitive; revealed only on a confident match.

## Caveats & recommendations
Cold-start: matching needs a populated gallery (mitigated by the 2026 registration wave). Cats are
unsupported by the identity embedding model in v1. Models trained on research-only datasets cannot ship
commercially without re-licensing/retraining.

## Camera prototype (2026)
- The camera flow sends one JPEG frame at a time to the OpenCV Zoo YOLOX-S COCO detector, draws each
  bounding box and detection confidence, and shows the corresponding identity candidates from the
  embedding/FAISS search. Webcam frames are processed in memory and are not saved. The detector is for
  localization only; it does not identify individuals.
- The YOLOX model is licensed under Apache-2.0; its COCO validation reports AP 66.394 for cat and 60.096
  for dog. These are object-detection metrics, not individual re-identification metrics. Source:
  [OpenCV Zoo YOLOX](https://github.com/opencv/opencv_zoo/tree/main/models/object_detection_yolox);
  the model license is included in `AI-Service/models/object_detection_yolox.LICENSE`.
- The existing `pet-recognition-base.onnx` remains dog-oriented. Cat matches are experimental and have
  not been independently validated. The current gallery has only five identities (three dogs and two cats)
  with studio-style images, so it is not evidence of reliable real-camera recognition.
- A local detector smoke test found an animal box in all five sample identities, but labeled both cat
  samples as `dog`. The class label is not used for identity matching; this only verifies rough localization
  on the gallery images, not reliable cat detection in real webcam scenes.
