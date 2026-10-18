# PILOT PROTOCOL v1

Audit date: 2026-09-29  
Experiment: `Пілот A/B — Конструктор анкет`  
Experiment ID: `98a3da18-7157-42f8-868d-52a9fcafc137`  
Freeze status: **REFERENCE AND METRIC FORMULAS FROZEN — ready for final control runs.**

## Experiment configuration

- Status: Published.
- Study type: pilot, within-session A/B comparison.
- Delivery: application-owned Hosted interfaces.
- Conditions: `A` (`survey-builder-a-v1`, interface version `1.0.0`) and `B`
  (`survey-builder-b-v1`, interface version `1.0.0`).
- Gaze tracking: Required.
- Post-task assessment: required Raw NASA-TLX after each condition.
- One anonymous Participant belongs to one Session and completes both conditions.
- Participant matching does not require PII: `ParticipantId`, `AnonymousCode` and `SessionId`
  link the two condition rows.

## Participant procedure

1. The participant opens the experiment access link and starts a new Session.
2. The system assigns condition order by Session ordinal: odd ordinal `A → B`, even
   ordinal `B → A`.
3. Before the first measured condition, the participant grants camera permission and
   completes gaze calibration. A compatible calibration is reused only inside the same
   Session for the second condition.
4. The participant reads the task instruction and explicitly starts the measured task.
5. Browser telemetry and gaze telemetry are recorded for the active
   `SessionInterfaceExecution` and associated task execution.
6. The participant creates the required survey and saves it. The final structured state
   is validated against the condition's expected state.
7. Capture follows `stop → flush → seal`; the task is completed and Raw NASA-TLX is
   required before the interface can be completed.
8. Steps 4–7 repeat for the second condition. The Session is completed only after both
   conditions and both assessments are complete.

## Task definition

Both conditions use task key `survey-service-rating-v1`, title
`Створіть анкету «Оцінка сервісу»`, and the same instruction:

> Створіть анкету “Оцінка сервісу” з високим пріоритетом. Анкета має бути активною
> протягом 7 днів, а відповіді — анонімними. Додайте обов’язкове питання
> “Наскільки ви задоволені сервісом?” зі шкалою від 1 до 5. Додайте необов’язкове
> текстове питання “Що варто покращити?”. Збережіть анкету.

The instruction defines the goal and required result but does not prescribe a click path.

The exact expected final state is identical for A and B: title `Оцінка сервісу`, priority
`High`, duration 7 days, anonymous responses enabled, status `Active`, one required
Rating question with range 1–5, and one optional Text question.

## Condition difference

- A presents general settings and questions together in a direct two-card layout.
- B distributes the same controls across `Загальні`, `Елементи`, `Додатково` and
  `Огляд` tabs.
- The controls, permitted values, expected final state and task instruction are the same.
- The measured difference is the organization/navigation of the interface; no additional
  task requirement is introduced in either condition.

## Success and error semantics

- Success: the saved structured survey state exactly matches the expected final state.
- Incorrect final state: task result is `IncorrectResult`; metric calculation adds one
  derived critical error weight when the task finishes unsuccessfully and there was no
  technical failure.
- Minor error: an incorrect value or failed save is corrected immediately (at most one
  intervening significant action).
- Major error: correction occurs after more than one intervening significant action.
- Severity weights are Minor = 1, Major = 2, Critical = 3.

## Counterbalancing

`ConditionOrderPlanner` orders definitions by design order and reverses them for even
assignment ordinals:

- Session ordinal 1: A → B
- Session ordinal 2: B → A
- Session ordinal 3: A → B
- Session ordinal 4: B → A

The actual order is persisted in `SessionInterfaceExecution.PresentationOrder` and exported
as `ExecutionOrder` in dataset/CSV.

## Raw NASA-TLX

Raw NASA-TLX (`NASA-TLX-RAW-1.0`) is collected after each completed task and is linked by
foreign key to that exact `SessionTaskExecution`. The six 0–100 values are Mental Demand,
Physical Demand, Temporal Demand, Performance, Effort and Frustration. Performance keeps
the NASA-TLX direction: 0 is very good and 100 is very poor.

`RawScore = (Mental + Physical + Temporal + Performance + Effort + Frustration) / 6`.

The application refuses to complete an interface or Session while a required assessment
for its completed task is missing.

## Frozen candidate metrics

Metric algorithm version: `1.0`.

| Metric | Source | Unit/range | Reference execution | Formula and direction |
|---|---|---|---|---|
| Task completion time | task start/end | ms, ≥ 0 | No | `T = t_end - t_start`; shorter is faster, but not automatically lower cognitive load. |
| Weighted error rate | semantic error and meaningful-interaction events | ratio, ≥ 0 | No | `Σ severity weights / meaningful actions`; lower means fewer/lighter detected errors per action. |
| Task success | validated final state | binary 0/1 | No | `1` only for a correct final result without task failure. |
| Revisit rate | logical `state-changed` sequence | 0–1 | No | `(all visits - unique states) / all visits`; higher means more repeated state visits. |
| Interaction overhead | meaningful actions | ratio; may be negative | Yes, action count for the same condition | `(actual actions - reference actions) / reference actions`; 0 matches the reference count, positive is more actions. |
| Inactivity ratio | elapsed task interval, semantic interactions, focus and technical-delay intervals | 0–1 | No | `Σ max(0, gap duration - 2000 ms) / task duration`; higher means a larger share of elapsed time beyond the allowed inactivity threshold. |
| Relative mouse path length | normalized pointer samples | ratio; may be negative | Yes, normalized path for the same condition | `(actual normalized path - reference normalized path) / reference normalized path`; 0 matches the reference path. |
| Quadrant gaze dwell duration | valid calibrated gaze samples in the measured area | mean dwell ms, ≥ 0 | No | `sum of stabilized 2×2-quadrant dwell durations / dwell count`; longer is not automatically better or worse. |

Raw NASA-TLX is a separate subjective criterion and is not a ninth automatic metric.

### InactivityRatio freeze note

Frozen behavior: the timeline is split at task start, every semantic
`meaningful-interaction`, and task finish. For every gap, only its excess above the fixed
2000 ms threshold is eligible:

`T_inactive = Σ max(0, gapDuration - 2000 ms)`  
`InactivityRatio = T_inactive / TaskCompletionTime`.

A 1500 ms or 2000 ms gap contributes 0 ms; a 2200 ms gap contributes 200 ms; a 5000 ms
gap contributes 3000 ms. If a 100000 ms task contains 30000 ms of eligible excess,
`InactivityRatio = 0.30`.

After the threshold portion is removed, existing classification rules remain unchanged:
in-app excess is included; out-of-app excess is excluded for this pilot; technical-delay
excess is always excluded. Pointer movement, ordinary clicks and reading time do not reset
the gap unless they are emitted as semantic `meaningful-interaction` events.

## Reference executions

Reference executions are condition-specific through `ExperimentTaskId`, Hosted template
key, interface version/protocol version and expected final state. A reference for A cannot
be selected for B and vice versa. Metrics select only a confirmed reference recorded no
later than the participant Session start.

The current artifacts were genuinely re-recorded and confirmed on 2026-09-30. Both use
artifact version `1.0.0|survey-reference-1.1`, NormalizedViewport trajectories, viewport
1536×738 and DPR 1.25.

- REFERENCE A: **READY** — ID `5d7323fd-b911-4da5-9c05-8bd78f22bfa5`, 12 actions,
  normalized path 4.8670647702.
- REFERENCE B: **READY** — ID `d8e82b66-85fb-486d-82df-e92d485f9e60`, 19 actions,
  normalized path 6.5215064296.

## Dataset and export

One dataset row represents one `SessionTaskExecution`. It includes participant/session
identifiers, anonymous code, interface and condition, task and task key, actual execution
order, timestamps, completion/result/technical status, all eight metrics, the six NASA-TLX
dimensions and RawScore, reference identity/count/path/coordinate metadata, browser/gaze
counts, viewport/DPR and quality flags. CSV uses UTF-8 BOM and semicolon delimiter for
Ukrainian/European Excel locales.

## Existing technical failure/status handling

Automatically persisted/detectable:

- Session and task/interface statuses expose InProgress, Completed, Failed/Skipped and
  Abandoned/Cancelled states.
- Browser event type `technical-failure`, when emitted, sets dataset `TechnicalFailure` and
  metric quality flag `TechnicalFailure`.
- Telemetry streams persist Prepared/Active/Stopping/Sealed/Revoked, final sequence numbers,
  sequence incompleteness and DOM snapshot incompleteness.
- Missing/invalid metric inputs produce explicit quality flags, including insufficient gaze,
  invalid gaze, insufficient mouse data, missing viewport metadata and focus loss.
- Network/server failures keep telemetry in a bounded local outbox and surface a retry/error
  state; completion follows stop/flush/seal in the normal UI flow.

Detected in UI but not currently promoted automatically to dataset `TechnicalFailure`:

- camera unavailable or permission denied;
- gaze runtime unavailable;
- calibration quality failure;
- a stream left unsealed after an interrupted browser/session;
- API failure before a technical-failure event can be persisted.

These states remain observable through Session/stream status and logs, but automated
classification is partial.

## Evidence from the two existing verification Sessions

- Session `8901f7e1-867f-4496-9499-3b0e63e4d3cf`: A → B, Completed, two Raw NASA-TLX
  assessments, both Browser and EyeTracking streams sealed for each condition.
- Session `a37a69f4-748a-4f34-ba3e-4700ccd7d88e`: B → A, Completed, two Raw NASA-TLX
  assessments, both Browser and EyeTracking streams sealed for each condition.
- Dataset currently contains 2 participants, 4 completed executions, 4 assessments and no
  persisted technical failure. The newer Session has all eight automatic metric values for
  both conditions.

## Decisions required before participant collection

1. Define manual research exclusion rules for abandoned/incomplete Sessions, camera or
   calibration failures, unsealed/incomplete telemetry streams, excessive invalid gaze,
   missing metrics and protocol deviations.
2. Define whether verification/control Sessions are excluded from the real-participant
   analysis (they are already marked `IsVerification`).
3. Perform two final control Sessions in the required A→B and B→A order before opening
   participant collection.

