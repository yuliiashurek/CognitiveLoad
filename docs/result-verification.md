# Measurement protocol 2 — extension 0.7.0

New recordings require reviewed result conditions. The automatic screen recognizer described below remains a legacy reader, not the authoring workflow for a new confirmed step reference.

## Recording a precise reference

1. Perform the step and select **Визначити ознаки результату**.
2. Review proposed changes, or select **Показати всі доступні ознаки** / **Вибрати елемент на сторінці**.
3. Select only conditions that establish the intended outcome. All selected conditions are required. Text and field values are compared by exact equality fingerprints; boolean states include visible, checked, selected, expanded and loaded.
4. Use **Перевірити умови на поточному стані** against a similar wrong or incomplete state. Return to the correct result before confirming.
5. Confirm. Two fresh checks, separated by 300 ms, must still satisfy the rule. A missing/ambiguous element or incomplete capture is inconclusive, not a participant error.

The picker intercepts its selection click before the application and telemetry. It does not submit forms or add participant actions. Labels remain local; fingerprints are saved instead of field contents (password/hidden/file inputs excluded). Fingerprints are not anonymization against guessing. Stable test IDs are preferred; semantic identity and row/group context are used where available. Unlabelled elements with a non-generated ID can also be selected. A selector is not a proof of a durable server transaction. Cross-origin frames, closed shadow roots and canvas require application-specific integration; unsupported evidence remains inconclusive.

Each step's alternatives retain separate complete rules. Participant metrics select the
confirmed path with the closest semantic action sequence separately for each step.
Similarity uses ordered action names and stable target fingerprints where available;
legacy recordings without target fingerprints use action names. Equal scores use path
number, recording time and ID, never the shortest route. Only paths from the compatible
reference confirmed before session start are eligible (an explicit retrospective
reference remains supported). The same selected path supplies action count and mouse
distance. Task-level relative metrics use sums across the selected per-step references,
not an average of percentages. Mouse distances are measured separately per step, without
connecting points across steps. Selection IDs, similarity and per-step values are stored
with the metric inputs and shown in Metrics Review. Missing source mouse telemetry or an
unfinished step leaves the affected relative comparison unavailable. Existing shortest
route summaries describe the reference recording only; they no longer select the
participant's numerical baseline. Context policy version 10 recalculates older results
when requested. New browser events carry step/path scope; old recordings use checkpoint
boundaries without inventing a missing trajectory.

## Interaction and error semantics

### Table-cell comparisons

Each selected cell in table mode has a comparison selector. Equality remains the default
and old references without an operator retain exact equality. Researchers may choose
`not-empty`, `empty`, `starts-with`, `ends-with`, or `length-equals`; text operands and
the required length can be edited in that row. All selected cells in one row group must
match the same observed table row, and separate groups require distinct rows.

Comparisons trim and collapse whitespace, remain case-sensitive, and count Unicode code
points rather than UTF-16 units. An empty prefix/suffix and a noninteger, negative or
over-4096 length are rejected. Missing/virtualized rows remain inconclusive. Stored rules
contain operand hashes and required character counts, never the raw cell text. Prefix
and suffix evidence is computed locally only for the configured lengths. Reload the
extension and the tested page after updating it to author and evaluate the new operators.

- Raw clicks remain separate from logical actions. Background/text clicks and field focus are not logical actions.
- Button/link/tab/menu/tree activation counts once; nested icons resolve to their control. Nonsemantic custom controls require an explicitly configured significant-action selector.
- Native field `change` counts a committed changed value once; repeated identical changes are ignored. Contenteditable commits on focus loss. ARIA checkbox/radio/switch/option toggles are counted when their state actually changes. Accepted HTML drops count once.
- Submit-button activation and its resulting form submit are one action. Keyboard submission without that activation counts once. A configured action overrides the automatic name rather than emitting a second action.
- `input-activity` contains no key/text/value and is throttled to 250 ms. Together with pointer/click/scroll/meaningful events it resets physical inactivity. Reading without input cannot be distinguished from inactivity by these signals alone.
- Error rules retain administrator-assigned severity. Existing selector rules default to click triggers; `trigger: "visible"` records one episode after a configured error element has remained visible for 500 ms, and rearms after disappearance. System/loading failures are not inferred participant mistakes.
- A derived critical error requires an explicitly incorrect final result. Abandonment or failure to observe completion alone does not create one. Step error severity comes from recorded error events, not path length or an unconfirmed check.

## Metrics and gaze

- Only events/points inside the task time window contribute to calculated metrics.
- Pointer sampling is at most once every 33 ms. Both reference and participant paths break on viewport change, focus loss, pointer exit, document change and gaps over 2 s. No surviving segment means missing normalized path, not a false -100% comparison.
- Logical screen fingerprints no longer include the document instance ID. Fuzzy recognition still has limitations when content changes; reviewed outcome conditions are separate from route recognition.
- Overall elapsed task time remains separate from the newly exposed time to the last observed stable step result. Observation is sampled, not the exact instant of an underlying server operation.
- Gaze predictions are not clamped onto screen edges. Independent validation requires all five usable validation points, mean normalized error <= 0.12 and p95 <= 0.20. These are protocol acceptance thresholds, not a measured accuracy guarantee.
- Calibration occurs in the normal viewport. Reuse requires protocol-2 calibration, the same session/device pixel ratio and geometry within 2%. Larger changes invalidate measured-area samples and require recalibration. Automatic drift estimation without a known target is not implemented.
- Gaze intervals break on invalid/outside samples, loss of focus and gaps over 250 ms. Review exposes observed interval coverage and discontinuity flags; no long dwell is fabricated across missing frames.
- NASA-TLX remains the unweighted average of six scales; its administration protocol is unchanged.

## Upgrade and verification

Deploy the API and web clients together, reload the unpacked extension (0.7.0), then reload target tabs. Re-record references: external artifact versions include `measurement-2`, and survey reference version is `survey-reference-2.0`. Older results are retained and flagged as legacy when recalculated; no new-protocol relative comparison is produced for unmarked old telemetry. Raw events are not rewritten. Metric input policy version is 5.

Tests cover browser field/submit deduplication, picker confirmation, exact field-value comparisons, raw-data validation, inactivity during typing, time boundaries, pointer/gaze discontinuities, offscreen prediction, calibration thresholds and reference compatibility. Physical camera accuracy and third-party websites still require pilot validation with independently labelled correct/incorrect examples.

---

## Historical design: automatic external assessment 0.6.1


This is an optimistic, reference-trained screen recognizer. The researcher demonstrates a correct result once and marks the end of each reference step; no selectors or assertion checkboxes are required. Participants are checked automatically, but advance only after clicking the finish-step button. It does not infer arbitrary task meaning from the instruction or execute website button code.

## Design evidence and choice

Useberry's Single Task documentation describes website success paths, URL matching and interaction triggers; prototype tasks can use target screens and component states. Maze website tests use expected paths; Lyssna's Figma tests use goal screens. These are explicitly defined outcomes, not general-purpose understanding of every website. DOM recording/replay (such as rrweb) reconstructs a screen but does not itself establish business success. Useberry's old DOM-session-recording article is deprecated, so it is a historical description rather than a current product guarantee.

Sources examined: [Useberry tasks](https://useberry.zendesk.com/hc/en-us/articles/28557418285213-Single-Task-block-Unlocking-deep-Insights-through-task-driven-testing), [Useberry deprecated recording](https://useberry.zendesk.com/hc/en-us/articles/21354417612061-What-are-the-Session-Recordings-Deprecated), [Maze paths](https://help.maze.co/articles/3802260279-website-test-setting-success-paths-in-a-website-test), [Maze results](https://help.maze.co/articles/4467546573-understanding-your-live-website-test-results), [Lyssna goal screens](https://help.lyssna.com/en/articles/5442240-figma-prototype-test-sections), [rrweb](https://github.com/rrweb-io/rrweb), [Playwright assertions](https://playwright.dev/docs/test-assertions), [Chrome downloads](https://developer.chrome.com/docs/extensions/reference/api/downloads).

For this application, reference screen transitions are more suitable than exact URLs or copied HTML: IT Enterprise replaces large groups of ordinary divs while retaining the same URL. Combining normalized content, structure, control states, media and action fingerprints recognizes that change. Copying literal HTML would introduce generated IDs, timestamps, sessions and passwords while still not proving a server transaction or a completed download.

## Collection and normalization

The model walks rendered ordinary DOM, open shadow roots and accessible same-origin frames. It ignores hidden subtrees and the extension overlay. It collects short text, words/word pairs, tag/role/type structure and approximate count buckets, selected/checked/expanded/pressed/current states, common selected/active CSS classes, selected option labels and loaded image features. Entered input/textarea values are not collected. Images have load status, aspect ratio, dimensions and a small difference-hash pattern where browser CORS rules allow reading pixels. This is deliberately forgiving image evidence, not image identity proof.

Whitespace, casing, recognizable numeric dates, times, UUIDs and labelled session identifiers are normalized before hashing. Ordinary file names and short business IDs remain meaningful. Locale changes, spelled-out dates and arbitrary site-specific session encodings are not universally normalized. Version 3 does not gate success on the page URL or resource path, so signed links and per-session paths do not invalidate an otherwise matching screen. Origin remains scoped to the authorized site.

Only bounded SHA-256 feature fingerprints are stored, not raw HTML, labels or image pixels. Hashes are not guaranteed anonymization against dictionary guessing. Per screen limits are 384 text, 128 structure, 128 state and 64 media features; traversal is bounded at 6000 nodes/depth 100 and text sampling covers up to 4096 candidate features. Sampling is deterministic rather than limited to the first 384 labels. Cross-origin frames, inaccessible media and traversal limits set an opaque flag. Closed shadow roots cannot generally be inspected. Partial evidence can still be used.

## Automatic rules and decisions

Each version-3 rule contains origin, before/after screen models and up to 100 action fingerprints. Action identity uses a working control's label/role, row context and icon geometry when available; no click coordinates or generated DOM IDs are required. Alternative recordings remain separate rules (OR), never an intersection that discards the distinguishing result. Version-2 reviewed rules are still readable. Legacy weak rules need rerecording.

The evaluator first looks for changed control state and newly introduced text, then loaded media, disappearance of substantial content, and overall resemblance to the final screen relative to the initial screen. Common unchanged navigation does not alone satisfy a changed step. Text has weight .65, structure .20, state .10 and media .05 (renormalized over present channels). Thresholds are heuristic and intentionally optimistic: for example, 55% of added text plus 52% screen similarity can establish a screen-content match. These scores are not calibrated probabilities or measured accuracy.

When the reference itself has no observable screen effect, a matching action plus screen context can count as `action-inferred`. The same fallback is allowed when both expected and actual content are opaque. It does not accept a random click on a visibly different, fully observable screen. A reference already in the target state with no recorded actions may match by a sufficiently rich, similar final screen.

Participants are sampled every 500 ms when visible, after a short action quiet period; captures never overlap. A stable matching result is reported while waiting. Advancement additionally requires an explicit finish-step click; background checks never advance. Failed/missing evidence means waiting, not a participant error. The end-of-step proof is queued before task completion. Reference recording samples for stabilization before saving. Baseline and action fingerprints are persisted with execution-scoped step progress to support full-document transitions; abrupt unload before delivery can still lose the latest action.

## Case analysis and limits

| Situation | Evidence used | Remaining ambiguity |
| --- | --- | --- |
| SPA replaces interface at identical URL | New text, structure, before/after difference | Very fast transient views may not be sampled |
| Session/date/time differs | Normalized text and URL-independent screen model | Unknown locale/date formats can reduce similarity |
| Same file served at another signed/blob path | Screen and loaded media features | Same-looking different resources can pass under optimistic policy |
| Choose row/file A rather than B | Changed row/control state tied to its content | A site exposing no selected state may only offer action evidence |
| Sort table/change generated IDs | Sets of semantic features, not positions | Completely changed data/locale may need another reference |
| Expand/collapse/modal close | Changed state, added or removed text | Icon-only changes with no accessible state are weaker |
| Download/print/save without visible response | Matching action in matching context, explicitly inferred | Does not prove file completion, printer output or durable server save |
| Image preview | Loaded dimensions, image pattern where readable, surrounding content | Same-size/CORS-protected images may be confused |
| Native PDF viewer/canvas/cross-origin frame | Readable surrounding screen and optimistic action fallback | No general inspection of opaque content or browser dialogs |
| Loading/error/missing snapshot | Retry without emitting a participant error | A site's unlabelled stable error page can resemble the target |
| Network or service-worker interruption | Existing durable telemetry outbox and retained progress | Undelivered final action may need repeating |
| Different valid solution path | Final state match; optional alternative recordings | Semantically equivalent but visually unrelated outcomes are not understood |

No universal zero-false-positive/zero-false-negative guarantee is possible from page observations. The user's requested trade-off deliberately favors success when evidence is ambiguous. This policy should be held constant within a study and its accuracy assessed on representative positive/negative executions before interpreting an integral cognitive-load score.

## Metrics and audit

Completion telemetry stores `verificationMethod` and `verificationScore`. Metric inputs preserve these per-step observations, policy version 4 and `screen-v3-optimistic`; quality flag `AutomaticResultInference` distinguishes heuristic success from hard business-state verification. Similarity is not confidence. Existing task success contributes to the eight-metric workflow, but it should be reported as automatically assessed success under this policy.

Stable logical screen visits are emitted independently of step number and URL so SPA revisits can contribute to revisit rate. When these events exist, metric calculation does not also count navigation/checkpoint bookkeeping as visits. Screen clustering currently persists only within a document, so full reloads can split an otherwise identical view; this remains a limitation for revisit analysis. The other seven formulas are not redefined by this change. Timing includes short automatic recognition latency. Quality flags do not establish a scientifically validated integral score.

## Validation and updating

Tests cover actual browser rendering of generic div screens at one URL, dynamic dates, correct/wrong selected rows, shadow roots/frames, participant-controlled advancement after automatic assessment, automatic reference capture and retained explicit reference finish; unit tests cover optimistic action inference, unchanged/wrong screens, dialog removal, legacy rules, delayed/transient matches and normalization. API tests exercise the new hashed screen schema and reject raw text in fingerprints. Architecture tests cover versioned rules and alternatives.

Reload the unpacked extension after building (manifest/protocol version 0.6.1), reload the target page, then record and confirm a fresh reference. The previous database recordings are retained: missing visible content cannot be reconstructed retrospectively from old filtered snapshots. Local server updates must accompany the extension because the older API rejects the new fields.


## Browser camera (0.6.1)

External tasks now use the same local browser gaze model and web calibration as hosted tasks, with no connection bundle or desktop agent. The Join page requests camera permission as soon as preparation begins for an enabled policy. Required camera blocks task start until calibration succeeds; Optional allows an explicit skip. Reference recording does not require gaze. Camera/model initialization failures offer retry. Browser permission itself always remains the participant's choice.

External calibration uses the normal viewport (not fullscreen) to match the target tab. Keep Join open and the target in the same browser window. The extension reports whether the target is active in the focused window and its viewport. Samples are included in target-area gaze metrics only with recent target evidence and compatible viewport geometry; inactive tabs, significant resize or window movement do not invent valid target coordinates. Background browser throttling can reduce sampling frequency. The implementation uses local model inference and sends gaze observations/calibration, not video frames.

Task completion stops the browser runtime, releases camera tracks, flushes gaze and seals the eye-tracking stream before interface completion. Page close stops camera access; closing before saving can still lose the in-memory gaze queue, so the UI asks participants to leave Join open. Browser-camera accuracy remains approximate; tests validate lifecycle and coordinate handling with fixtures, not this user's physical camera or actual calibration accuracy.


### Large pages and custom widgets (extension 0.7.1)

Result observations are collected separately from the bounded legacy telemetry snapshot. SVG definitions, styles, scripts, hidden inputs and the extension overlay are excluded. A legacy snapshot exceeding 500 controls no longer prevents reviewing result conditions. Only observations belonging to the selected assertion keys are sent in reference checkpoints (bounded to 500); the full candidate set stays local.

The picker includes enclosing elements so selecting text or a cell can expose the tab or collection conditions. Native/ARIA state remains preferred; custom title-bearing tab/header controls can also expose active/selected/current CSS state. Collection identity uses column headings and, where present, labelled DOM references to its container. Generated container IDs are resolved locally rather than saved. Ambiguous identities remain inconclusive. These are generic heuristics: the administrator must review both a correct and a similar incorrect state; unsupported widgets do not establish success automatically.

Run `npm run test:result-dom` in browser-extension for real Chromium coverage. Optional HTML file arguments are loaded locally with scripts and external resources removed. This checks DOM evidence, not the original application's runtime or external stylesheet rendering. No private page fixtures are committed.

### Reference panel controls (0.7.2)

Drag the title to move the panel; resize with its bottom-right corner. Reference capture excludes raw browser events, semantic actions, DOM snapshots and step duration while manually paused or while reviewing result conditions. Hovering over the panel also pauses this reference capture. Nested pauses count once; starting the next step/path resets the clock. The pause is for reference authoring, not a participant session pause or a pause of the separate camera stream.

Automatic selection ranks changed positive evidence: selection state, collection visibility, loaded images, headings/dialogs. It selects up to three distinct elements and requires administrator confirmation; insufficient evidence leaves the choice manual. No automatic fallback to click counts or screen similarity is used.

### Panel resizing and search (0.7.3)

All four corner handles resize the panel, preserving the opposite corner and constraining dimensions to the viewport. Search matches all words in the local element/condition label, ignoring case and repeated whitespace. Searching expands the candidate pool to all available conditions; filtering never clears selected assertions. Search and resizing remain reference-authoring interactions excluded from the recorded step.

### Completion modes (0.8.0)

The completion editor uses one radio group: Result, Action, or Action and result. Result tools and the recorded-action selector are shown only when relevant. Manual result tools and secondary recording operations are collapsed. The action selector offers actual trusted activations recorded in this step; selecting an option does not execute the site action. If missing, resume recording, activate the control, then reopen the editor. Native keyboard activation is accepted through its trusted click event.

Reviewed version-2 rules may include mode and actions. Action-only rules have empty assertions and at least one SHA-256 action key; combined rules require both. Legacy rules without these fields retain their result-only interpretation. Deploy the updated server with the extension. A verified activation key uses the exact accessible label, control type, labelled ancestor context and page path (session path tokens redacted). Identical available controls in the same context are ambiguous and cannot supply action proof. Unsupported controls, keyboard handlers that do not dispatch a trusted click, closed shadow DOM, and cross-origin frames are not asserted as observed actions. The action rule proves activation, never physical printing or completion of a browser-owned dialog.

Human-readable action labels remain in the content script only. Protocol payloads contain hashes. Step action evidence resets with the step; paused interactions and programmatic clicks cannot provide a verified activation key.

### Reference panel layout (0.9.0)

The panel starts at 50vh, is draggable, and resizes at all four edges and corners. The overview and step list scroll independently of the completion editor. Action and Result are persistent tabs, not mutually exclusive rule modes: a filled action plus selected assertions produces a combined rule. The complete candidate list is rendered only after opening manual selection (or searching within it). Selected conditions can be removed individually. Page picking remains active for multiple selections until toggled off or Escape; selected cell text/visibility are assertions, not a claim about all table data.

Undo removes the final semantic action from the current unconfirmed reference path and saved progress. It does not undo website changes or delete previously delivered raw telemetry. Confirmed checkpoints are immutable; alternative paths remain available. Next/finish and alternative path controls appear after confirmation.

### Cell assertions and fixed tools (0.9.1)

Action/Result use tab semantics with arrow/Home/End keyboard navigation and selected-tab focus. Only the result list/manual selection body scrolls; the tab strip, result tools and confirmation footer stay outside that scroll area.

A click within native td/th, ARIA cell/gridcell, or a custom column-index/data-column-index cell resolves only to that cell. Its identity includes the selected cell text, column, collection headers and labelled collection context, never the complete row text. Neighbor timestamps may change without invalidating the cell proof. Changed or hidden selected cells do not pass. Indistinguishable repeated cells return no candidates and never fall back to a row or table. Existing row-based references must be reselected to acquire cell-only assertions.


### Table selection (0.10.0)

Selected cells are grouped by their source row. Each group must match a distinct actual row, independently of row order. Only selected columns and normalized text hashes are compared. Unselected timestamps are ignored. Unique column names are preferred; explicit column indices are the fallback. Full grid snapshots stay local. Missing rows in paginated or virtualized grids produce inconclusive evidence, never success. Existing references must be reselected and confirmed to adopt table conditions.

### Reference completion performance (0.13.2)

Each verification capture reads shared table headers, labelled owners and ancestor visibility once, and reuses equality hashes within that capture. The next capture starts fresh, including when two captures overlap while hashing. Candidate lists and recommendations index observations once instead of scanning all observations for every candidate; duplicate identities remain ambiguous. The reference editor shows preparation feedback immediately and waits only the remaining part of the 600 ms settling interval after the last action. Screen stability checks and both fresh confirmation captures remain required.

On a local Chromium fixture with 300 rows and 8 columns, capture time fell from about 3,748 ms to 194 ms; candidate preparation fell from 984 ms to 8 ms. Table metadata scans fell from 4,819 to 2 and document-wide owner scans from 2,412 to 1. These are local component measurements, not a guaranteed completion time for every site. `npm run test:result-dom` reports current timings and checks a scan-count budget plus fresh values, column headers, owners, visibility and loading state. `npm test` covers candidate ambiguity and the full reference confirmation flow.

Build with `npm run build`. After saving any active recording, reload the unpacked extension and the target page to apply 0.13.2. Existing reviewed rules retain their identities and verification semantics; no server change is required.

### Confirmed participant errors (0.10.2)

Policy 7 supersedes the unconfirmed-attempt exclusion below at the user's request: each explicit `verification-unconfirmed` or `failed-completion-attempt` counts once, grouped by task execution and step. Attempts 1–2 are Minor; attempt 3 and later are Major. Earlier attempts retain their original weight (three attempts give weights 1+1+2 with default weights). Success does not erase attempts and does not become failure merely because retries occurred. Technical exceptions, loading without an attempt event, and passive checks do not count. Raw events remain immutable; review, step summaries and CSV derive the classification using the same policy, with existing results refreshed under context policy 7.

An explicit Finish step attempt produces one Minor error only when reviewed criteria return `not-matched` on two captures separated by 300 ms. Automatic screen similarity, missing/ambiguous/virtualized evidence, loading, and capture failures remain inconclusive and do not count as errors. The `error` event carries `kind=failed-completion-attempt`, so both weighted error rate and the step attempt counter use the same event. Repeated explicit attempts count separately; merely working on an unfinished step does not.

Native HTML form validation produces one Minor error per trusted submit activation (submit click or Enter), regardless of the number of invalid fields. Programmatic validation without a recent submit activation is ignored. Values and validation messages are not collected. Custom application error messages require a configured visible-error selector; an arbitrary alert is not automatically an error. These rules apply to future telemetry, not retroactively to old successful runs.

### Gaze calculation policy 6

External gaze uses a participant-page timer while the participant works in another tab. Background timer throttling can yield approximately 1 Hz despite the requested 8 Hz. Measurement pacing now yields 40 ms after slow inference instead of adding 1.5 times the processing duration; batch upload no longer blocks acquisition. This does not guarantee 8 Hz in a background tab.

High-rate dwell retains its 250 ms gap limit. With at least ten distinct timestamps and a median interval in (250, 1000] ms, use an explicitly labelled coarse quadrant residence estimate: only adjacent valid, in-area points in the same quadrant may form an interval, bounded by min(1500 ms, 1.5 × median interval). No extrapolation before/after points, across focus loss, invalid/outside points, quadrant changes, or longer gaps. Consecutive qualifying intervals in the same quadrant are merged. This estimates residence between observations; intervening eye movements cannot be resolved and it is not fixation duration.

`LowFrequencyGazeEstimate` identifies the changed measurement; `DiscontinuousGazeData` remains as a warning about the 250 ms resolution. `InsufficientGazeData` remains when no usable intervals exist. Review and CSV expose the method and median interval. Do not pool coarse estimates with high-rate dwell as identical measures. Policy 6 refreshes cached metric results from raw telemetry without changing raw observations.

Logical screen revisits are currently observed during explicit step checking (or configured logical-state actions/navigation), not continuously throughout external-site work. The step-completion fallback measures repeated step states and cannot establish absence of within-step navigation. `R=(V-U)/V`; an actually recorded A→B→A sequence gives 1/3, while unobserved navigation must not be inferred as zero revisits in reality.
