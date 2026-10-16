import { captureQuality, aggregatePoint, evaluatePoint, acceptsValidation, selectCalibration, validationError, type BrowserGazeRuntime, type RawGazeObservation } from "@cognitive-load/browser-gaze-core";
import type { BrowserCalibration } from "./gaze-adapter";

const CALIBRATION_POINTS=[[.1,.1],[.5,.1],[.9,.1],[.1,.5],[.5,.5],[.9,.5],[.1,.9],[.5,.9],[.9,.9]] as const;
export const VALIDATION_POINTS=[[.25,.25],[.75,.25],[.5,.5],[.25,.75],[.75,.75]] as const;
export const REFINEMENT_VALIDATION_POINTS=[[.2,.2],[.8,.2],[.5,.6],[.2,.8],[.8,.8]] as const;
export class CalibrationQualityError extends Error { public constructor(public readonly detail:string){super("calibration-quality-failed");} }

export class CalibrationController {
    private samples:RawGazeObservation[]|null=null;
    public constructor(private readonly runtime:Pick<BrowserGazeRuntime,"start"|"pause">,private readonly overlay:HTMLElement,private readonly dot:HTMLElement,private readonly prompt:HTMLElement,
        private readonly onProgress?:(message:string,point?:number,total?:number)=>void, private readonly fullscreen = false, private readonly requireFrameQuality = false){}

    public async run():Promise<BrowserCalibration>{
        this.overlay.hidden=false;
        if (this.fullscreen) await this.overlay.requestFullscreen?.();
        const all:ReturnType<typeof aggregatePoint>[]=[];
        let rejected=0,repeats=0;
        const capture:RawGazeObservation[]=[];
        this.runtime.start(value=>{capture.push(value);this.samples?.push(value);});
        try{
            for(let index=0;index<CALIBRATION_POINTS.length;index++){
                let accepted=false;
                let lastDetail="";
                for(let attempt=1;attempt<=5&&!accepted;attempt++){
                    this.prompt.textContent=`Дивіться на точку (${index+1} з 9)`;
                    this.onProgress?.(`Calibration point ${index+1}/9`,index+1,9);
                    const [x,y]=CALIBRATION_POINTS[index]; this.place(x,y);
                    await wait(600);
                    const captured=await this.collect(1600);
                    const quality=evaluatePoint(captured); accepted=quality.accepted;
                    if(accepted) all.push(aggregatePoint(x,y,captured));
                    else { rejected++; lastDetail=`точка ${index+1}: ${quality.validCount}/${captured.length} samples; ${quality.reasons.join(",")}`; this.onProgress?.(`Calibration point ${index+1} rejected: ${quality.reasons.join(",")}`,index+1,9); if(attempt<5){repeats++; this.prompt.textContent="Точка була нестабільною. Подивіться на неї ще раз."; await wait(700); } }
                }
                if(!accepted)throw new CalibrationQualityError(lastDetail);
            }
            const result=await validateAndRefineCalibration(all,async(points,refining)=>{
                const validation:ReturnType<typeof aggregatePoint>[]=[];
                this.onProgress?.(refining ? "Calibration refinement validation" : "Calibration validation");
                for(let index=0;index<points.length;index++){
                    const [x,y]=points[index];
                    this.prompt.textContent=`${refining ? "Уточнюємо точність" : "Перевірка точності"}: дивіться на точку (${index+1} з 5)`;
                    this.place(x,y); await wait(600);
                    const captured=await this.collect(1600);
                    const quality=evaluatePoint(captured);
                    if(!quality.accepted)throw new CalibrationQualityError(`перевірка, точка ${index+1}: ${quality.validCount}/${captured.length} samples; ${quality.reasons.join(",")}`);
                    validation.push(aggregatePoint(x,y,captured));
                }
                return validation;
            });
            const {model,metrics,validation,refined}=result;
            if(!acceptsValidation(metrics, validation.length))throw new CalibrationQualityError(`validation: ${validation.length}/5 points; mean=${Number.isFinite(metrics.mean)?metrics.mean.toFixed(3):"n/a"}; p95=${Number.isFinite(metrics.p95)?metrics.p95.toFixed(3):"n/a"}; model=${model.modelType}; refined=${refined}`);
            const acquisition=captureQuality(capture);
            if(this.requireFrameQuality && !acquisition.accepted)throw new CalibrationQualityError("capture-rate");
            return {id:crypto.randomUUID(),clientCreatedAt:new Date().toISOString(),devicePixelRatio:globalThis.devicePixelRatio??1,
                model,viewportWidth:innerWidth,viewportHeight:innerHeight,fullscreen:document.fullscreenElement===this.overlay,
                quality:{acquisition,schemaVersion:3,calibrationPoints:refined ? 14 : 9,refinementPasses:refined ? 1 : 0,validationPoints:validation.length,rejectedMeasurements:rejected,repeatedMeasurements:repeats,
                    meanNormalizedError:metrics.mean,medianNormalizedError:metrics.median,p95NormalizedError:metrics.p95}};
        }finally{
            this.runtime.pause(); this.samples=null; this.overlay.hidden=true;
            if(this.fullscreen && document.fullscreenElement===this.overlay)await document.exitFullscreen().catch(()=>undefined);
        }
    }
    private async collect(minimumMs:number):Promise<RawGazeObservation[]>{
        this.samples=[];
        try { return await collectCalibrationSamples(()=>this.samples!,minimumMs); }
        finally { this.samples=null; }
    }
    private place(x:number,y:number):void{this.dot.style.left=`${x*100}%`;this.dot.style.top=`${y*100}%`;}
}
function wait(ms:number):Promise<void>{return new Promise(resolve=>globalThis.setTimeout(resolve,ms));}

// The camera/model rate is an upper bound, not a guaranteed frame rate.
// Wait for enough evidence, with a bound so a disconnected camera cannot hang the flow.
export async function collectCalibrationSamples(read:()=>RawGazeObservation[],minimumMs:number,
    delay:(ms:number)=>Promise<void>=wait):Promise<RawGazeObservation[]>{
    for(let elapsed=0;elapsed<8000;){
        await delay(200);elapsed+=200;
        const samples=read();
        if(elapsed>=minimumMs && evaluatePoint(samples).validCount>=16)return [...samples];
    }
    return [...read()];
}
export function calibrationFailureMessage(error:unknown):string {
    if(!(error instanceof CalibrationQualityError))return "Сталася технічна помилка калібрування. Повторіть підключення камери та спробу.";
    const detail=error.detail;
    if(detail.includes("capture-rate"))return "Камера або модель не забезпечує потрібну частоту: необхідно щонайменше 5 вимірювань/с та 80% розпізнаних кадрів. Закрийте зайві програми й повторіть перевірку перед дослідженням.";
    if(detail.includes("tracking-loss") || detail.includes("low-confidence"))return "Камера недостатньо стабільно розпізнавала обличчя. Розташуйте його повністю в кадрі, перевірте відблиски та повторіть спробу.";
    if(detail.includes("insufficient-valid-samples"))return "Не вдалося зібрати достатньо вимірювань. Обробка камери може бути повільною. Закрийте зайві програми та повторіть спробу.";
    if(detail.includes("unstable-signal"))return "Напрямок погляду був нестабільним. Тримайте голову нерухомо й дивіться на точку до її переміщення.";
    const mean=/mean=([0-9.]+)/.exec(detail)?.[1], p95=/p95=([0-9.]+)/.exec(detail)?.[1];
    const measured=mean && p95 ? ` Середня похибка: ${Number(mean).toFixed(3)} (межа 0.150); найбільша з 5 точок: ${Number(p95).toFixed(3)} (межа 0.250).` : "";
    return (detail.includes("refined=true") ? "Автоматичне уточнення завершено, але потрібну точність погляду не підтверджено. Це може бути обмеженням поточного сигналу камери або моделі; повторення тих самих дій не гарантує покращення." : "Точки пройдено, але контрольна перевірка не підтвердила потрібну точність погляду.")+measured;
}

type Observation=ReturnType<typeof aggregatePoint>;
type Targets=readonly (readonly [number,number])[];
// At most one refinement. Its first validation becomes training data, and MUST
// be replaced by fresh measurements at different targets for final acceptance.
export async function validateAndRefineCalibration(training:readonly Observation[],
    capture:(targets:Targets,refining:boolean)=>Promise<Observation[]>){
    let model=selectCalibration(training);
    let validation=await capture(VALIDATION_POINTS,false);
    let metrics=validationError(model,validation);
    let refined=false;
    if(validation.length===5 && !acceptsValidation(metrics,validation.length)){
        model=selectCalibration([...training,...validation]);
        refined=true;
        validation=await capture(REFINEMENT_VALIDATION_POINTS,true);
        metrics=validationError(model,validation);
    }
    return {model,validation,metrics,refined};
}
