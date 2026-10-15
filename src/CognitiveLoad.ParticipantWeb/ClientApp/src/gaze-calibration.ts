import { aggregatePoint, evaluatePoint, fitCalibration, validationError, type BrowserGazeRuntime, type RawGazeObservation } from "@cognitive-load/browser-gaze-core";
import type { BrowserCalibration } from "./gaze-adapter";

const CALIBRATION_POINTS=[[.1,.1],[.5,.1],[.9,.1],[.1,.5],[.5,.5],[.9,.5],[.1,.9],[.5,.9],[.9,.9]] as const;
const VALIDATION_POINTS=[[.25,.25],[.75,.25],[.5,.5],[.25,.75],[.75,.75]] as const;
export class CalibrationQualityError extends Error { public constructor(public readonly detail:string){super("calibration-quality-failed");} }

export class CalibrationController {
    private samples:RawGazeObservation[]|null=null;
    public constructor(private readonly runtime:BrowserGazeRuntime,private readonly overlay:HTMLElement,private readonly dot:HTMLElement,private readonly prompt:HTMLElement,
        private readonly onProgress?:(message:string,point?:number,total?:number)=>void, private readonly fullscreen = true){}

    public async run():Promise<BrowserCalibration>{
        this.overlay.hidden=false;
        if (this.fullscreen) await this.overlay.requestFullscreen?.();
        const all:ReturnType<typeof aggregatePoint>[]=[];
        let rejected=0,repeats=0;
        this.runtime.start(value=>{this.samples?.push(value);});
        try{
            for(let index=0;index<CALIBRATION_POINTS.length;index++){
                let accepted=false;
                let lastDetail="";
                for(let attempt=1;attempt<=5&&!accepted;attempt++){
                    this.prompt.textContent=`Дивіться на точку (${index+1} з 9)`;
                    this.onProgress?.(`Calibration point ${index+1}/9`,index+1,9);
                    const [x,y]=CALIBRATION_POINTS[index]; this.place(x,y);
                    await wait(800); this.samples=[]; await wait(2800);
                    const captured=this.samples; this.samples=null;
                    const quality=evaluatePoint(captured); accepted=quality.accepted;
                    if(accepted) all.push(aggregatePoint(x,y,captured));
                    else { rejected++; lastDetail=`точка ${index+1}: ${quality.validCount}/${captured.length} samples; ${quality.reasons.join(",")}`; this.onProgress?.(`Calibration point ${index+1} rejected: ${quality.reasons.join(",")}`,index+1,9); if(attempt<5){repeats++; this.prompt.textContent="Точка була нестабільною. Подивіться на неї ще раз."; await wait(700); } }
                }
                if(!accepted)throw new CalibrationQualityError(lastDetail);
            }
            const model=fitCalibration(all);
            const validation:ReturnType<typeof aggregatePoint>[]=[];
            this.prompt.textContent="Перевіряємо калібрування";
            this.onProgress?.("Calibration validation");
            for(const [x,y] of VALIDATION_POINTS){ this.place(x,y); await wait(500); this.samples=[]; await wait(1600); const captured=this.samples; this.samples=null; if(evaluatePoint(captured).validCount>=5)validation.push(aggregatePoint(x,y,captured)); }
            const metrics=validationError(model,validation);
            if(validation.length<3||metrics.p95>.65)throw new CalibrationQualityError(`validation: ${validation.length}/5 points; p95=${Number.isFinite(metrics.p95)?metrics.p95.toFixed(3):"n/a"}`);
            return {id:crypto.randomUUID(),clientCreatedAt:new Date().toISOString(),devicePixelRatio:globalThis.devicePixelRatio??1,
                model,viewportWidth:innerWidth,viewportHeight:innerHeight,fullscreen:document.fullscreenElement===this.overlay,
                quality:{schemaVersion:1,calibrationPoints:9,validationPoints:validation.length,rejectedMeasurements:rejected,repeatedMeasurements:repeats,
                    meanNormalizedError:metrics.mean,medianNormalizedError:metrics.median,p95NormalizedError:metrics.p95}};
        }finally{
            this.runtime.pause(); this.samples=null; this.overlay.hidden=true;
            if(this.fullscreen && document.fullscreenElement===this.overlay)await document.exitFullscreen().catch(()=>undefined);
        }
    }
    private place(x:number,y:number):void{this.dot.style.left=`${x*100}%`;this.dot.style.top=`${y*100}%`;}
}
function wait(ms:number):Promise<void>{return new Promise(resolve=>globalThis.setTimeout(resolve,ms));}
