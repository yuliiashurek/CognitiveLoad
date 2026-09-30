import assert from "node:assert/strict";
import test from "node:test";
import { canReuseCalibration } from "../src/session-calibration";

const calibration={
    id:"44444444-4444-4444-4444-444444444444",clientCreatedAt:"2026-01-01T00:00:00.000Z",devicePixelRatio:1,
    model:{modelType:"affine-v1" as const,xCoefficients:[.5,.1,0],yCoefficients:[.5,0,.1],featureOrder:["1","yaw","pitch"]},
    quality:{},viewportWidth:1200,viewportHeight:800,fullscreen:true
};

test("calibration is reusable only within the same Session and compatible display",()=>{
    const stored={sessionId:"session-a",calibration};
    assert.equal(canReuseCalibration(stored,"session-a",{width:1200,height:800,devicePixelRatio:1}),true);
    assert.equal(canReuseCalibration(stored,"session-b",{width:1200,height:800,devicePixelRatio:1}),false);
    assert.equal(canReuseCalibration(stored,"session-a",{width:1200,height:650,devicePixelRatio:1}),true,
        "fullscreen calibration must survive the browser chrome height change");
    assert.equal(canReuseCalibration(stored,"session-a",{width:900,height:800,devicePixelRatio:1}),false);
    assert.equal(canReuseCalibration(stored,"session-a",{width:1200,height:800,devicePixelRatio:2}),false);
});
