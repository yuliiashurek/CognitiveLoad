import assert from "node:assert/strict";
import test from "node:test";
import { HostedGazeAdapter, type GazeRuntime, type GazeTransport } from "../src/gaze-adapter";
import type { RawGazeObservation } from "@cognitive-load/browser-gaze-core";
import type { ProducerConnection, SessionCredential, SessionInterface } from "../src/hosted-model";

test("gaze sequence is monotonic, retry keeps IDs, and stop releases camera before seal",async()=>{
 const lifecycle:string[]=[],sent:any[][]=[];let calibrationArtifact:any;let fail=true,callback:((v:RawGazeObservation)=>void|Promise<void>)|undefined;
 const connection:ProducerConnection={sessionId:"11111111-1111-1111-1111-111111111111",sessionInterfaceExecutionId:"22222222-2222-2222-2222-222222222222",producerStreamId:"33333333-3333-3333-3333-333333333333",producerType:"EyeTracking",rawToken:"memory-only",expiresAt:new Date(Date.now()+60000).toISOString()};
 const transport:GazeTransport={listStreams:async()=>[],registerStream:async()=>connection,rotateStream:async()=>connection,registerEpoch:async()=>{},registerCalibration:async(_c,artifact)=>{calibrationArtifact=artifact},
  sendGazeBatch:async(_c,items)=>{sent.push(items as any[]);if(fail){fail=false;throw new Error("network");}return{acceptedCount:items.length,duplicateCount:0,highestAcceptedSequence:(items.at(-1) as any).sequenceNumber,directive:"continue"}},
  seal:async()=>{lifecycle.push("seal")}};
 const runtime:GazeRuntime={start:value=>{callback=value},stop:()=>lifecycle.push("camera-stop")};
 const credential:SessionCredential={sessionId:connection.sessionId,token:"session"};
 const execution:SessionInterface={executionId:connection.sessionInterfaceExecutionId,name:"Hosted",deliveryMode:"Hosted",externalStartUrl:null,hostedRunPath:"/run/x",hostedTemplateKey:"cognitive-load-demo-v1",status:2,tasks:[]};
 const calibration={id:"44444444-4444-4444-4444-444444444444",clientCreatedAt:"2026-01-01T00:00:00.000Z",devicePixelRatio:1,model:{modelType:"affine-v1" as const,xCoefficients:[.5,.1,0],yCoefficients:[.5,0,.1],featureOrder:["1","yaw","pitch"]},quality:{},viewportWidth:1000,viewportHeight:800,fullscreen:true};
 const adapter=new HostedGazeAdapter(credential,execution,transport,runtime,calibration);await adapter.prepare();
 assert.equal(calibrationArtifact.clientCreatedAt,calibration.clientCreatedAt);
 assert.equal(calibrationArtifact.qualityMetadata.devicePixelRatio,calibration.devicePixelRatio);
 adapter.start();
 const sample:RawGazeObservation={valid:true,yawRadians:.1,pitchRadians:.2,faceConfidence:.9,inferenceLatencyMs:12,faceDetectionLatencyMs:4};
 await callback!(sample);await callback!(sample);await assert.rejects(adapter.flush());const ids=sent[0].map(x=>x.id);await adapter.flush();
 assert.deepEqual(sent[1].map(x=>x.id),ids);assert.deepEqual(sent[1].map(x=>x.sequenceNumber),[1,2]);
 await adapter.stopFlushSeal();assert.deepEqual(lifecycle,["camera-stop","seal"]);
 // External camera uses the target viewport, never the hidden Join page rectangle.
 let measurement={active:false,width:1000,height:800,scrollX:0,scrollY:0};
 const external=new HostedGazeAdapter(credential,execution,transport,runtime,calibration,{},undefined,()=>measurement);
 await external.prepare();external.start();
 await callback!(sample);
 measurement={...measurement,active:true};await callback!(sample);
 measurement={...measurement,height:1200};await callback!(sample);
 await external.flush();
 const measured=sent.at(-1)!;
 assert.equal(measured[0].isInsideMeasuredArea,false);
 assert.equal(measured[1].isInsideMeasuredArea,true);
 assert.equal(measured[1].zone2x2,"1:1");
 assert.equal(measured[2].isInsideMeasuredArea,false,"resized target must not reuse incompatible calibration");
 await external.stopFlushSeal();
 const count=sent.length;await callback!(sample);await external.flush();assert.equal(sent.length,count,"late inference after stop must not append rows after seal");
});
