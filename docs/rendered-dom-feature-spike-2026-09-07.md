# Rendered DOM feature extraction spike — 2026-09-07

## Outcome

The extension now extracts versioned, privacy-safe numeric characteristics from the rendered main-frame light DOM. Snapshots remain local in bounded `chrome.storage.session`; they are not sent to the API or PostgreSQL. No EF model or migration changed, and no ML model was trained.

- Contract: `SchemaVersion = 1`
- Algorithm: `ExtractorVersion = rendered-dom-features/1.0.0-spike`
- Extension: `0.4.0`, protocol remains backward-compatible v2
- Scope: main frame, light DOM rooted at `document.body`
- Storage: at most 100 snapshots per browser producer stream; evictions are counted
- Snapshot sequence is independent from raw browser event sequence

## Feature definitions

Counts below use visible elements unless explicitly stated otherwise. They are interface characteristics and possible future predictors, not direct measurements of cognitive load.

| Feature | Definition and unit | Motivation / limitation |
|---|---|---|
| totalDomNodes | All Element nodes rooted at body, including body and hidden descendants; count | Structural size; framework wrappers can inflate it |
| visibleDomNodes | Elements passing visibility v1; count | Rendered structural size; no occlusion analysis |
| maxDomDepth | Greatest body-relative depth, body = 0; levels | Maximum nesting; framework-dependent |
| meanDomDepth | Arithmetic mean body-relative depth of all elements; levels | Overall nesting; framework-dependent |
| buttonsCount | Visible native button elements; count | Explicit native actions; ARIA buttons remain represented in interactive total |
| linksCount | Visible anchor/area elements with an href attribute; count | Navigation choices; href value is never read or stored |
| inputsCount | Visible input elements except type=hidden; count | Native controls; values are never read |
| selectsCount | Visible select elements; count | Native choice controls |
| textareasCount | Visible textarea elements; count | Multiline controls; values are never read |
| formsCount | Visible form elements; count | Form containers; contents are not collected |
| imagesCount | Visible img elements; count | Native raster/image structure; excludes CSS backgrounds, SVG and canvas |
| interactiveElementsCount | Unique visible, enabled elements passing interactive v1; count | Potential action space, not proof a control functions |
| headingsCount | Visible h1–h6 elements; count | Native content hierarchy |
| listsCount | Visible ul, ol and dl elements; count | Native grouped structure |
| tablesCount | Visible table elements; count | Native tabular structure; CSS grids are not inferred as tables |
| dialogsCount | Unique visible dialog or role=dialog/alertdialog elements; count | Modal/dialog structure |
| navigationLandmarksCount | Unique visible nav or role=navigation elements; count | Navigation structure |
| semanticLandmarksCount | Unique visible main/header/footer/nav/aside/form and allowlisted ARIA landmark roles; count | Semantic page organization; authoring quality varies |
| visibleTextBlocksCount | Experimental count of unique nearest visible block containers containing a non-whitespace text node with non-zero Range geometry | Approximate content structure; sensitive to DOM/CSS wrapping; no text or length retained |
| viewportWidth/Height | `window.innerWidth/innerHeight`; CSS px | Reproducibility context |
| documentWidth/Height | Maximum root/body scroll, offset and client dimension; CSS px | Rendered layout size; may change with lazy rendering |
| scrollablePageRatio | `max(0, documentHeight - viewportHeight) / max(1, viewportHeight)`; ratio | Vertical overflow in viewport units; horizontal overflow omitted |
| interactiveElementsPerViewport | `interactiveCount / max(1, documentHeight / max(1, viewportHeight))`; elements per vertical viewport | Length-normalized control count |
| interactiveDensity | `interactiveCount / visibleDomNodes`, or 0 when empty; fraction | Relative interactive structure |
| iframeElementsCount | All iframe host elements in the light DOM; count | Signals excluded iframe content; contents are never traversed |
| shadowHostCount | Elements exposing a non-null open shadowRoot; count | Signals excluded open Shadow DOM; closed roots cannot be detected |

`devicePixelRatio` is snapshot environment metadata, not a feature.

## Visibility v1

Traversal is iterative and propagates cached ancestor style visibility and inert state. Each reachable element has at most one `getComputedStyle` call; descendants of a hidden ancestor skip style and geometry work. This avoids repeated ancestor traversal.

An element is visible when it is connected under body, no ancestor/current computed style has display:none, visibility:hidden/collapse or opacity:0, it is not a non-visual script/style/template/noscript element or hidden input, and at least one client rect has finite coordinates with positive width and height. Normal-flow rects are not compared with document bounds, so scrolling alone does not alter visibility. A fixed-position rect must intersect the viewport.

The algorithm does not calculate occlusion, clipping paths, opacity perceptual thresholds or exact painted pixels.

## Interactive v1

The allowlist includes native button, anchor/area with href presence, non-hidden input, select, textarea and summary; exact ARIA roles button/link/checkbox/radio/switch/textbox/searchbox/combobox/listbox/option/menuitem/menuitemcheckbox/menuitemradio/tab/treeitem/slider/spinbutton; explicit tabindex attribute with integer value >= 0; and an explicit/root contenteditable region.

Native `:disabled` covers disabled fieldset descendants. `aria-disabled=true` and any inert ancestor exclude the element. Inherited editable descendants are not separately counted. Inline handlers, framework listeners and cursor:pointer are not inspected.

## Experimental text-block rule

The nearest ancestor whose cached computed display is one of `block`, `flow-root`, `flex`, `inline-flex`, `grid`, `inline-grid`, `list-item`, `table`, `table-row`, `table-cell`, or `table-caption` is the block container. Body is the fallback. A container is counted once when a non-whitespace text node has at least one finite, non-zero Range client rect.

Only a boolean non-whitespace test is performed transiently. Text, text length, hash and characters are never emitted or stored. Generated pseudo-content, canvas text and excluded Shadow DOM/iframe text are not represented.

## Trigger and identity semantics

- First document in an execution: one debounced forced `execution-start` snapshot after DOM ready.
- Subsequent full-page document: new documentInstanceId and one `document-ready` snapshot.
- SPA navigation: same documentInstanceId, new snapshot; pageKey changes only when normalized pathname changes. Query/fragment-only navigation does not force an identical vector.
- DOM mutations and viewport changes: 750 ms trailing debounce with a 3 s maximum wait. Identical non-forced vectors are suppressed.
- Scroll does not schedule a snapshot. Lazy-rendering mutations caused by scroll do.
- Snapshot sequence is a separate monotonic counter in the producer stream and never consumes raw telemetry event numbers.

## Privacy

The content script sends the service worker only numeric features, coverage flags, UUIDs, timestamps, trigger, origin and the existing SHA-256-derived pageKey. The service worker supplies trusted Session/execution/producer identity and validates an exact property allowlist, finite values and invariants.

No report field can contain DOM/HTML, selectors, text, text length/hash, input/form values, element IDs/classes, href/src, cookies, query or fragment. The simple-page test deliberately used query and fragment marker values; the report privacy assertion verified both markers were absent.

## Real Chrome measurements

Google Chrome headless used the same bundled production extractor against rendered HTTPS pages at a 1365×768 CSS-pixel viewport and devicePixelRatio 1. The independent native-element audit matched every reported native button/input/link/select/textarea/form/image count.

| Page | Total / visible | Interactive | Button / link / input / image | Max / mean depth | Document px | iframe / open shadow | Duration |
|---|---:|---:|---:|---:|---:|---:|---:|
| example.com simple static | 6 / 6 | 1 | 0 / 1 / 0 / 0 | 3 / 1.67 | 1365×768 | 0 / 0 | 2.9 ms |
| MDN DOM documentation | 1103 / 798 | 214 | 8 / 204 / 0 / 1 | 14 / 8.70 | 1350×21206 | 0 / 48 | 17.1 ms |
| TodoMVC React before mutation | 59 / 43 | 12 | 0 / 11 / 1 / 0 | 5 / 2.95 | 1350×803 | 0 / 0 | 2.0 ms |
| TodoMVC React after native add-item interaction | 64 / 58 | 15 | 0 / 14 / 1 / 0 | 6 / 3.14 | 1350×803 | 0 / 0 | 1.7 ms |

The dynamic test used TodoMVC's native add-item interaction through a real Chrome key event. Before/after retained the same documentInstanceId and pageKey. Eleven feature fields changed, including total/visible nodes, links, interactive total, depth, lists, landmarks and experimental text blocks.

An additional MDN mid-page scroll check retained exactly 1103 total and 798 visible nodes before and after scrolling. This confirms that viewport-relative movement of unchanged normal-flow rects does not alter visibility v1.

The raw ignored measurement artifact is under `artifacts/dom-feature-spike`. It is deliberately excluded from Git.

## Verification

- TypeScript typecheck: passed.
- Extension tests: 21 passed, 0 failed.
- Production extension build: passed.
- Participant Web JavaScript syntax: passed.
- .NET solution build: passed with 0 warnings and 0 errors after stopping old local processes that held build DLLs.
- Database model/migrations: unchanged.

## Known limitations

- Main frame and light DOM only. Open roots are counted but not traversed; closed shadow roots are not detectable.
- No iframe contents, pseudo-elements, canvas/SVG semantics, CSS background images, occlusion or screenshot-based features.
- Visibility and semantic counts depend on page authoring and current responsive viewport.
- Lazy rendering can legitimately change later snapshots.
- Headless and interactive Chrome can differ in fonts, extensions, viewport chrome and responsive layout; environment metadata must accompany results.
- `visibleTextBlocksCount` remains experimental until repeatability is measured across more pages and browser environments.
- The current 100-snapshot local store is a spike buffer, not a durable dataset source.

## Persistence proposal after review

If v1 is accepted, a later `DomFeatureSnapshot` table can belong to the Browser TelemetryStream/SessionInterfaceExecution with unique `(TelemetryStreamId, SnapshotSequenceNumber)`, immutable snapshot UUID, document instance, schema/extractor versions, client/server timestamps, origin/pageKey, devicePixelRatio, trigger, duration, coverage JSONB and versioned features JSONB. JSONB avoids a migration for every extractor version; stable feature versions can later be exposed through typed SQL views for statistical analysis. No such table or migration has been created in this checkpoint.
