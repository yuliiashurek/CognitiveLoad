# Automatic external result assessment — extension 0.6.1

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
