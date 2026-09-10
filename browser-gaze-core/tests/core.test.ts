import assert from "node:assert/strict";
import test from "node:test";
import { aggregatePoint, decodeAngle, evaluatePoint, expandedSquare, fitCalibration, predict, rgbaToImageNetNchw } from "../src/index";

test("preprocessing uses RGB ImageNet NCHW parity", () => {
    const value=rgbaToImageNetNchw(new Uint8ClampedArray([255,128,0,255]),1,1);
    assert.ok(Math.abs(value[0]-(1-.485)/.229)<1e-6);
    assert.ok(Math.abs(value[1]-(128/255-.456)/.224)<1e-6);
    assert.ok(Math.abs(value[2]-(0-.406)/.225)<1e-6);
});
test("face crop is expanded square and clamped",()=>assert.deepEqual(expandedSquare({x:0,y:0,width:100,height:80},640,480),{x:0,y:0,width:110,height:100}));
test("angle decoding matches expected bin",()=>{ const logits=Array(90).fill(-100); logits[45]=100; assert.ok(Math.abs(decodeAngle(logits))<1e-8); });
test("affine calibration predicts coordinates and zones",()=>{
 const values=[{targetX:.1,targetY:.1,yawRadians:-1,pitchRadians:-1},{targetX:.9,targetY:.1,yawRadians:1,pitchRadians:-1},{targetX:.1,targetY:.9,yawRadians:-1,pitchRadians:1},{targetX:.9,targetY:.9,yawRadians:1,pitchRadians:1}];
 const p=predict(fitCalibration(values),0,0); assert.ok(Math.abs(p.x-.5)<1e-6); assert.match(p.zone2x2,/^[01]:[01]$/); assert.equal(p.zone3x3,"1:1");
});
test("quality rejects tracking loss and accepts stable samples",()=>{
 const stable=Array.from({length:16},(_,i)=>({valid:true,yawRadians:.1+i*.001,pitchRadians:.2+i*.001,faceConfidence:.9}));
 assert.equal(evaluatePoint(stable).accepted,true); assert.equal(evaluatePoint(stable.slice(0,2)).accepted,false);
 assert.equal(aggregatePoint(.5,.5,stable).targetX,.5);
});
