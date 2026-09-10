# Browser gaze core

Browser-only local webcam gaze prototype. It contains capture, YuNet face detection,
the MobileOne-S0 Gaze360 ONNX inference port, C#-compatible preprocessing and affine
calibration. It deliberately has no Session, API, credential, or PostgreSQL knowledge.

Frames are processed in memory and are neither persisted nor uploaded. The runtime is
single-flight and defaults to 8 requested samples/second.

The model files remain local development artifacts under
`src/CognitiveLoad.TrackingAgent/models`. Their provenance and SHA-256 values are in
that directory's `manifest.json`. The upstream repository is MIT, but its release does
not state a separate weights licence; therefore the build does not copy model weights
into source control or a public deployment bundle. A redistribution decision is still
required before deployment.
