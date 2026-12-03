"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.expandedSquare = expandedSquare;
exports.rgbaToImageNetNchw = rgbaToImageNetNchw;
exports.decodeAngle = decodeAngle;
const MEAN = [0.485, 0.456, 0.406];
const STD = [0.229, 0.224, 0.225];
function expandedSquare(face, imageWidth, imageHeight) {
    const side = Math.ceil(Math.max(face.width, face.height) * 1.2);
    const centerX = Math.trunc(face.x + face.width / 2);
    const centerY = Math.trunc(face.y + face.height / 2);
    const left = Math.max(0, centerX - Math.trunc(side / 2));
    const top = Math.max(0, centerY - Math.trunc(side / 2));
    const right = Math.min(imageWidth, centerX - Math.trunc(side / 2) + side);
    const bottom = Math.min(imageHeight, centerY - Math.trunc(side / 2) + side);
    return {
        x: left,
        y: top,
        width: Math.max(0, right - left),
        height: Math.max(0, bottom - top)
    };
}
function rgbaToImageNetNchw(rgba, width, height) {
    const plane = width * height;
    const output = new Float32Array(plane * 3);
    for (let pixel = 0; pixel < plane; pixel++) {
        const source = pixel * 4;
        output[pixel] = (rgba[source] / 255 - MEAN[0]) / STD[0];
        output[plane + pixel] = (rgba[source + 1] / 255 - MEAN[1]) / STD[1];
        output[2 * plane + pixel] = (rgba[source + 2] / 255 - MEAN[2]) / STD[2];
    }
    return output;
}
function decodeAngle(logits) {
    if (logits.length !== 90) {
        throw new Error(`Expected 90 gaze logits, found ${logits.length}.`);
    }
    const max = Math.max(...logits);
    let sum = 0;
    let weighted = 0;
    for (let index = 0; index < logits.length; index++) {
        const probability = Math.exp(logits[index] - max);
        sum += probability;
        weighted += probability * index;
    }
    return ((weighted / sum) * 4 - 180) * Math.PI / 180;
}
