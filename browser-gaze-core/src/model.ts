export const GAZE_MODEL = {
    id: "mobilegaze-mobileone-s0-gaze360-weights-release",
    sha256: "8b4fdc4e3da44733c9a82e7776b411e4a39f94e8e285aee0fc85a548a55f7d9f",
    preprocessingVersion: "expanded-square-1.20-rgb-imagenet-nchw-448-v1",
    inputSize: 448
} as const;

export const FACE_MODEL = {
    id: "opencv-yunet-2023mar",
    sha256: "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4",
    // The OpenCV wrapper reshapes this graph to 320x320. Direct ORT execution
    // must use the artifact's fixed 640x640 input dimensions.
    inputSize: 640
} as const;

export interface RawGazeObservation {
    capturedAtUnixMs?: number;
    capturedAtEpochMs?: number;
    valid: boolean;
    yawRadians: number | null;
    pitchRadians: number | null;
    faceConfidence: number | null;
    inferenceLatencyMs: number;
    faceDetectionLatencyMs: number;
    invalidReason?: string;
}

export interface CalibrationObservation {
    targetX: number;
    targetY: number;
    yawRadians: number;
    pitchRadians: number;
}

export interface CalibrationModel {
    modelType: "affine-v1" | "polynomial2-v1";
    xCoefficients: number[];
    yCoefficients: number[];
    featureOrder: string[];
}

export interface CalibratedPoint {
    x: number;
    y: number;
    zone2x2: string;
    zone3x3: string;
}
