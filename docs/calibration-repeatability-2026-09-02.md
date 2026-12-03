# Calibration QC / repeatability checkpoint — 2026-09-02

## Реальні проходження

Два незалежні процеси, нові 9-point calibration fits, без перенесення observations/coefficients між runs. Учасниця підтвердила відсутність пропусків точок в обох. Налаштування, gaze model і QC thresholds між ними не змінювалися. Одна людина, один пристрій, короткий часовий інтервал; однакові освітлення й положення камери були інструкцією, а не інструментально виміряною умовою.

- Run 1: `artifacts/tracking-agent/tracking-spike-20260902-175517.json` (20:55:17–20:56:41, Kyiv).
- Run 2: `artifacts/tracking-agent/tracking-spike-20260902-175720.json` (20:57:20–20:58:45, Kyiv).
- Попередні runs із невидимими targets виключені з repeatability comparison. Оригінальні JSON не змінювалися.

## Validation results

| Metric | Run 1 | Run 2 |
|---|---:|---:|
| Calibration model | affine-v1 | affine-v1 |
| Validation samples | 408 | 365 |
| Mean pixel error | 225.03 | 231.21 |
| Median pixel error | 199.34 | 208.04 |
| P95 pixel error | 488.12 | 455.80 |
| Mean normalized error | 0.19645 | 0.21755 |
| 2×2 zone accuracy | 74.51% | 80.82% |
| 3×3 zone accuracy | 39.22% | 44.11% |
| Validation tracking dropout | 0% | 0% |
| Validation processed samples/sec | 27.01 | 24.16 |
| Validation inference mean / P95 (ms) | 26.66 / 34.61 | 30.47 / 55.86 |
| Automatically rejected calibration points | 0 | 0 |
| Repeated measurements | 0 | 0 |

Normalized error = mean Euclidean distance in coordinates normalized independently by screen width and height, not fraction of the physical screen diagonal. Pixel errors use configured calibration canvas 1536×864. Validation throughput is measured during acquisition intervals only; whole-process throughput, including startup/countdown/stabilization, was 16.24 / 15.14 samples/sec. No frames are stored.

### Calibration samples by point (1–9)

- Run 1 total/valid: `66, 69, 75, 64, 71, 69, 70, 70, 69` (623 total); retained after robust aggregation: `65, 69, 68, 64, 70, 69, 68, 69, 67`.
- Run 2 total/valid: `64, 70, 64, 65, 67, 68, 70, 71, 69` (608 total); retained after robust aggregation: `63, 69, 61, 65, 66, 68, 70, 70, 68`.
- Tracking losses: zero in every calibration measurement. Rejection reasons: none in these runs. JSON includes confidence mean/median, yaw/pitch sample standard deviations, radial median deviation, first/last-third median drift, counts and attempts. Confidence is face-detector confidence, not validated gaze accuracy confidence.

## Procedure / fixed settings

- MobileGaze MobileOne-S0 Gaze360 weights + YuNet; webcam 1280×720 requested/captured, nominal 30 FPS. No new CV model or dependency.
- 400 ms target display pause, then 800 ms stabilization excluded from fitting, then 2500 ms acquisition.
- Minimum valid samples 15; valid fraction 0.70; mean face confidence 0.65.
- Maximum yaw/pitch standard deviation 0.35/0.30 rad, radial median deviation 0.30 rad, temporal drift 0.20 rad; up to 5 within-point attempts.
- Cross-point: leave-one-out affine prediction residual in normalized screen coordinates. Largest residual must exceed 0.25, median/MAD robust z-score 3.5 and largest/second-largest ratio 1.35. Repeat only the suspicious point, replace its observation, rerun checks/refit; maximum 3 cross-point repeats. Nothing silently removed.
- Thresholds are exploratory engineering criteria, not scientifically validated limits. They were relaxed during unsuccessful pre-validation debugging on 2026-08-31; on 2026-09-02 a separate unsorted-median bug was fixed. Thresholds were not changed during or between these two runs. This history limits claims about QC selectivity.
- All HighGUI operations now run on one dedicated OS thread. Countdown is independent of webcam frames and holds each number for at least one second after UI pump acknowledgement. Targets remain in memory and acquisition follows acknowledgement; physical visibility still requires participant confirmation.

## Interpretation and limits

Mean error changed by 6.17 px (+2.74%), median by 8.70 px (+4.37%); P95 decreased by 32.32 px (−6.62%). 2×2 accuracy differs by 6.31 percentage points and 3×3 by 4.89 points. This supports short-term repeatability on this setup, not across people, days, illumination or head movement.

Baseline can be retained as an exploratory coarse-zone signal for a prototype. At 74.5–80.8% 2×2 accuracy, roughly one in five to one in four valid samples is assigned to the wrong quadrant: this is not a reliable exact interaction/AOI detector. 3×3 is not practically reliable at 39.2–44.1%; moreover the six validation targets occupy only five of the nine zones. Do not claim full-grid accuracy.

Validation measurements are separate from fitting, but the same pass is used by the existing affine/polynomial model-selection rule. Thus it is a validation-set estimate, not a completely untouched final test set. Affine was selected in both runs; polynomial mean/P95 errors were worse in both. Nearby video samples are correlated, so hundreds of samples do not constitute hundreds of independent participant trials.

No immediate pipeline expansion is justified solely to ship an explicitly exploratory 2×2 prototype. For dependable 3×3, small AOIs or tolerance of natural head motion, these errors justify a separately designed and evaluated head-pose/eye-feature experiment. The two runs do not prove that such an expansion will help. No model-specific tuning was performed using individual validation targets.

QC rejection/anomaly logic is covered by unit tests with fixtures; no live rejection/retry was triggered in these two clean runs, so they do not establish detector sensitivity or false-positive rates. The original display freeze was a software issue, not evidence for loosening scientific criteria or changing gaze models.

## Verification / scope

- Solution build: success, 0 warnings/errors.
- TrackingAgent tests: 14 passed (including UI thread-affinity, responsive pump with blocked worker, command failure propagation and sorted-median regression).
- Architecture tests: 13 passed.
- API integration tests: 13 failed during fixture initialization because Docker endpoint was unavailable; API assertions did not run. No database/schema changes attempted.
- No server/DB integration, new models, NuGet dependencies or Git commit in this checkpoint.
