(() => {
  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\dom-feature-model.ts
  var DOM_FEATURE_SCHEMA_VERSION = 1;
  var DOM_FEATURE_EXTRACTOR_VERSION = "rendered-dom-features/1.0.0-spike";

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\telemetry-model.ts
  function createClientTimestamp() {
    const monotonicOffsetMs = performance.now();
    return {
      unixTimeMs: Date.now(),
      timeOriginMs: performance.timeOrigin,
      monotonicOffsetMs
    };
  }
  function sanitizeElementDescriptor(input) {
    return {
      elementInstanceId: boundedString(input.elementInstanceId, 64),
      tag: boundedString(input.tag.toLowerCase(), 32),
      role: nullableBoundedString(input.role, 64),
      type: nullableBoundedString(input.type, 32),
      domDepth: Math.max(0, Math.min(512, Math.trunc(finite(input.domDepth)))),
      rect: {
        x: finite(input.rect.x),
        y: finite(input.rect.y),
        width: Math.max(0, finite(input.rect.width)),
        height: Math.max(0, finite(input.rect.height))
      }
    };
  }
  function pagePayload(page) {
    return {
      origin: page.origin,
      pageKey: page.pageKey
    };
  }
  function finite(value) {
    return Number.isFinite(value) ? value : 0;
  }
  function boundedString(value, maxLength) {
    return value.slice(0, maxLength);
  }
  function nullableBoundedString(value, maxLength) {
    return value === null ? null : boundedString(value, maxLength);
  }

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\dom-features.ts
  var excludedVisualTags = /* @__PURE__ */ new Set(["SCRIPT", "STYLE", "TEMPLATE", "NOSCRIPT"]);
  var interactiveRoles = /* @__PURE__ */ new Set([
    "button",
    "link",
    "checkbox",
    "radio",
    "switch",
    "textbox",
    "searchbox",
    "combobox",
    "listbox",
    "option",
    "menuitem",
    "menuitemcheckbox",
    "menuitemradio",
    "tab",
    "treeitem",
    "slider",
    "spinbutton"
  ]);
  var landmarkRoles = /* @__PURE__ */ new Set([
    "banner",
    "complementary",
    "contentinfo",
    "form",
    "main",
    "navigation",
    "region",
    "search"
  ]);
  var nativeLandmarkTags = /* @__PURE__ */ new Set(["MAIN", "HEADER", "FOOTER", "NAV", "ASIDE", "FORM"]);
  var blockDisplays = /* @__PURE__ */ new Set([
    "block",
    "flow-root",
    "flex",
    "inline-flex",
    "grid",
    "inline-grid",
    "list-item",
    "table",
    "table-row",
    "table-cell",
    "table-caption"
  ]);
  var DOM_FEATURE_COVERAGE = {
    frameScope: "main-frame-only",
    domScope: "light-dom-only",
    iframeContentsTraversed: false,
    shadowDomTraversed: false,
    shadowHostDetection: "open-only"
  };
  function extractDomFeatureSnapshot(documentInstanceId, page, trigger, featureRoot) {
    const root = featureRoot ?? document.body;
    if (!root || !root.isConnected) {
      return null;
    }
    const startedAt = performance.now();
    const elements = [];
    const depths = /* @__PURE__ */ new Map();
    const states = /* @__PURE__ */ new Map();
    let maxDomDepth = 0;
    let depthSum = 0;
    const stack = [
      {
        element: root,
        depth: 0,
        ancestorVisible: true,
        ancestorInert: false
      }
    ];
    while (stack.length > 0) {
      const { element, depth, ancestorVisible, ancestorInert } = stack.pop();
      elements.push(element);
      depths.set(element, depth);
      depthSum += depth;
      maxDomDepth = Math.max(maxDomDepth, depth);
      const ownInert = element.hasAttribute("inert");
      const inert = ancestorInert || ownInert;
      let display = "";
      let styleVisible = false;
      let visible = false;
      if (ancestorVisible && !excludedVisualTags.has(element.tagName)) {
        const style = getComputedStyle(element);
        display = style.display;
        styleVisible = style.display !== "none" && style.visibility !== "hidden" && style.visibility !== "collapse" && Number.parseFloat(style.opacity || "1") !== 0;
        visible = styleVisible && hasVisibleGeometry(element, style.position === "fixed");
      }
      states.set(element, {
        visible,
        inert,
        display
      });
      const childrenMayBeVisible = ancestorVisible && !excludedVisualTags.has(element.tagName) && styleVisible;
      const children = Array.from(element.children);
      for (let index = children.length - 1; index >= 0; index--) {
        stack.push({
          element: children[index],
          depth: depth + 1,
          ancestorVisible: childrenMayBeVisible,
          ancestorInert: inert
        });
      }
    }
    const visibleElements = elements.filter((element) => states.get(element)?.visible === true);
    const interactiveElements = visibleElements.filter((element) => isInteractive(element, states.get(element)));
    const viewportWidth = finiteDimension(window.innerWidth);
    const viewportHeight = finiteDimension(window.innerHeight);
    const documentWidth = featureRoot ? elementDimension(root, "width") : documentDimension("width");
    const documentHeight = featureRoot ? elementDimension(root, "height") : documentDimension("height");
    const verticalViewportCount = Math.max(1, documentHeight / Math.max(1, viewportHeight));
    const features = {
      totalDomNodes: elements.length,
      visibleDomNodes: visibleElements.length,
      maxDomDepth,
      meanDomDepth: elements.length === 0 ? 0 : depthSum / elements.length,
      buttonsCount: countTag(visibleElements, "BUTTON"),
      linksCount: visibleElements.filter(
        (element) => (element.tagName === "A" || element.tagName === "AREA") && element.hasAttribute("href")
      ).length,
      inputsCount: visibleElements.filter((element) => element.tagName === "INPUT" && inputType(element) !== "hidden").length,
      selectsCount: countTag(visibleElements, "SELECT"),
      textareasCount: countTag(visibleElements, "TEXTAREA"),
      formsCount: countTag(visibleElements, "FORM"),
      imagesCount: countTag(visibleElements, "IMG"),
      interactiveElementsCount: interactiveElements.length,
      headingsCount: visibleElements.filter((element) => /^H[1-6]$/.test(element.tagName)).length,
      listsCount: visibleElements.filter((element) => ["UL", "OL", "DL"].includes(element.tagName)).length,
      tablesCount: countTag(visibleElements, "TABLE"),
      dialogsCount: visibleElements.filter(
        (element) => element.tagName === "DIALOG" || ["dialog", "alertdialog"].includes(normalizedRole(element))
      ).length,
      navigationLandmarksCount: visibleElements.filter(
        (element) => element.tagName === "NAV" || normalizedRole(element) === "navigation"
      ).length,
      semanticLandmarksCount: visibleElements.filter(
        (element) => nativeLandmarkTags.has(element.tagName) || landmarkRoles.has(normalizedRole(element))
      ).length,
      visibleTextBlocksCount: countVisibleTextBlocks(root, states),
      viewportWidth,
      viewportHeight,
      documentWidth,
      documentHeight,
      scrollablePageRatio: Math.max(0, documentHeight - viewportHeight) / Math.max(1, viewportHeight),
      interactiveElementsPerViewport: interactiveElements.length / verticalViewportCount,
      interactiveDensity: visibleElements.length === 0 ? 0 : interactiveElements.length / visibleElements.length,
      iframeElementsCount: countTag(elements, "IFRAME"),
      shadowHostCount: elements.filter((element) => element.shadowRoot !== null).length
    };
    return {
      documentInstanceId,
      clientTimestamp: createClientTimestamp(),
      origin: page.origin,
      pageKey: page.pageKey,
      trigger,
      schemaVersion: DOM_FEATURE_SCHEMA_VERSION,
      extractorVersion: DOM_FEATURE_EXTRACTOR_VERSION,
      devicePixelRatio: finiteNonNegative(window.devicePixelRatio),
      extractionDurationMs: finiteNonNegative(performance.now() - startedAt),
      coverage: DOM_FEATURE_COVERAGE,
      features
    };
  }
  function hasFiniteNonZeroRect(rect) {
    return Number.isFinite(rect.x) && Number.isFinite(rect.y) && Number.isFinite(rect.width) && Number.isFinite(rect.height) && rect.width > 0 && rect.height > 0;
  }
  function fixedRectIntersectsViewport(rect, viewportWidth, viewportHeight) {
    return rect.right > 0 && rect.bottom > 0 && rect.left < viewportWidth && rect.top < viewportHeight;
  }
  function hasVisibleGeometry(element, fixed) {
    for (const rect of Array.from(element.getClientRects())) {
      if (!hasFiniteNonZeroRect(rect)) {
        continue;
      }
      if (!fixed || fixedRectIntersectsViewport(rect, window.innerWidth, window.innerHeight)) {
        return true;
      }
    }
    return false;
  }
  function isInteractive(element, state) {
    if (!state.visible || state.inert || element.matches(":disabled") || normalizedAttribute(element, "aria-disabled") === "true") {
      return false;
    }
    const tag = element.tagName;
    if (tag === "BUTTON" || tag === "SELECT" || tag === "TEXTAREA" || tag === "SUMMARY") {
      return true;
    }
    if ((tag === "A" || tag === "AREA") && element.hasAttribute("href")) {
      return true;
    }
    if (tag === "INPUT" && inputType(element) !== "hidden") {
      return true;
    }
    if (interactiveRoles.has(normalizedRole(element))) {
      return true;
    }
    if (element.hasAttribute("tabindex")) {
      const tabIndex = Number.parseInt(element.getAttribute("tabindex") ?? "", 10);
      if (Number.isFinite(tabIndex) && tabIndex >= 0) {
        return true;
      }
    }
    return element.hasAttribute("contenteditable") && element.isContentEditable && !element.parentElement?.isContentEditable;
  }
  function countVisibleTextBlocks(root, states) {
    const containers = /* @__PURE__ */ new Set();
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let node;
    while ((node = walker.nextNode()) !== null) {
      if (!(node instanceof Text) || !/\S/u.test(node.data)) {
        continue;
      }
      let container2 = node.parentElement;
      while (container2 && container2 !== root && !blockDisplays.has(states.get(container2)?.display ?? "")) {
        container2 = container2.parentElement;
      }
      if (!container2 || states.get(container2)?.visible !== true || !textNodeHasVisibleGeometry(node)) {
        continue;
      }
      containers.add(container2);
    }
    return containers.size;
  }
  function textNodeHasVisibleGeometry(node) {
    const range = document.createRange();
    range.selectNodeContents(node);
    const visible = Array.from(range.getClientRects()).some(hasFiniteNonZeroRect);
    range.detach();
    return visible;
  }
  function countTag(elements, tag) {
    return elements.filter((element) => element.tagName === tag).length;
  }
  function normalizedRole(element) {
    return normalizedAttribute(element, "role");
  }
  function normalizedAttribute(element, name) {
    return (element.getAttribute(name) ?? "").trim().toLowerCase();
  }
  function inputType(element) {
    return element instanceof HTMLInputElement ? element.type.toLowerCase() : "";
  }
  function documentDimension(axis) {
    const root = document.documentElement;
    const body = document.body;
    const suffix = axis === "width" ? "Width" : "Height";
    return finiteDimension(Math.max(
      Number(root[`scroll${suffix}`]) || 0,
      Number(root[`offset${suffix}`]) || 0,
      Number(root[`client${suffix}`]) || 0,
      Number(body?.[`scroll${suffix}`]) || 0,
      Number(body?.[`offset${suffix}`]) || 0,
      Number(body?.[`client${suffix}`]) || 0
    ));
  }
  function elementDimension(element, axis) {
    const html = element;
    const suffix = axis === "width" ? "Width" : "Height";
    const rect = element.getBoundingClientRect();
    return finiteDimension(Math.max(
      Number(html[`scroll${suffix}`]) || 0,
      Number(html[`offset${suffix}`]) || 0,
      Number(html[`client${suffix}`]) || 0,
      axis === "width" ? rect.width : rect.height
    ));
  }
  function finiteDimension(value) {
    return Math.max(0, Math.round(finiteNonNegative(value)));
  }
  function finiteNonNegative(value) {
    return Number.isFinite(value) ? Math.max(0, value) : 0;
  }

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\identity.ts
  var DocumentIdentity = class {
    documentInstanceId;
    constructor(createId = () => crypto.randomUUID()) {
      this.documentInstanceId = createId();
    }
  };
  var ElementIdentity = class {
    identifiers = /* @__PURE__ */ new WeakMap();
    nextElementNumber = 1;
    get(element) {
      const existing = this.identifiers.get(element);
      if (existing) {
        return existing;
      }
      const created = `element-${this.nextElementNumber++}`;
      this.identifiers.set(element, created);
      return created;
    }
  };
  function getElementType(element) {
    return element instanceof HTMLInputElement || element instanceof HTMLButtonElement || element instanceof HTMLSelectElement || element instanceof HTMLTextAreaElement ? element.type : null;
  }
  function getDomDepth(element) {
    let depth = 0;
    let current = element;
    while (current.parentElement) {
      depth++;
      current = current.parentElement;
    }
    return depth;
  }

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\privacy.ts
  function normalizePathname(pathname) {
    const normalized = pathname.normalize("NFC").replace(/\/{2,}/g, "/");
    return normalized.length > 1 ? normalized.replace(/\/+$/, "") : normalized;
  }
  async function createPrivacySafePageContext(url) {
    const parsed = new URL(url);
    const normalizedPathname = normalizePathname(parsed.pathname || "/");
    const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(normalizedPathname));
    const truncated = new Uint8Array(digest).slice(0, 16);
    return {
      origin: parsed.origin,
      pageKey: `p1_${toBase64Url(truncated)}`
    };
  }
  function toBase64Url(bytes) {
    let binary = "";
    for (const byte of bytes) {
      binary += String.fromCharCode(byte);
    }
    return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  }

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\sampling.ts
  var POINTER_SAMPLE_INTERVAL_MS = 33;
  var NAVIGATION_CHECK_INTERVAL_MS = 500;
  var IntervalSampler = class {
    constructor(intervalMs) {
      this.intervalMs = intervalMs;
      if (!Number.isFinite(intervalMs) || intervalMs <= 0) {
        throw new Error("Sampling interval must be greater than zero.");
      }
    }
    lastSampleAt = Number.NEGATIVE_INFINITY;
    shouldSample(timestamp) {
      if (!Number.isFinite(timestamp) || timestamp - this.lastSampleAt < this.intervalMs) {
        return false;
      }
      this.lastSampleAt = timestamp;
      return true;
    }
  };

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\snapshot-scheduler.ts
  var SNAPSHOT_DEBOUNCE_MS = 750;
  var SNAPSHOT_MAXIMUM_WAIT_MS = 3e3;
  var triggerPriority = {
    "dom-mutation": 0,
    "viewport-change": 1,
    "document-ready": 2,
    "execution-start": 3,
    "spa-navigation": 4
  };
  function selectHigherPriorityTrigger(current, candidate) {
    return current && triggerPriority[current] >= triggerPriority[candidate] ? current : candidate;
  }
  var SnapshotScheduler = class {
    constructor(capture, debounceMilliseconds = SNAPSHOT_DEBOUNCE_MS, maximumWaitMilliseconds = SNAPSHOT_MAXIMUM_WAIT_MS) {
      this.capture = capture;
      this.debounceMilliseconds = debounceMilliseconds;
      this.maximumWaitMilliseconds = maximumWaitMilliseconds;
    }
    debounceTimer;
    maximumWaitTimer;
    pendingTrigger;
    pendingForced = false;
    schedule(trigger, forced) {
      this.pendingTrigger = selectHigherPriorityTrigger(this.pendingTrigger, trigger);
      this.pendingForced ||= forced;
      if (this.debounceTimer !== void 0) {
        window.clearTimeout(this.debounceTimer);
      }
      this.debounceTimer = window.setTimeout(() => void this.flush(), this.debounceMilliseconds);
      this.maximumWaitTimer ??= window.setTimeout(() => void this.flush(), this.maximumWaitMilliseconds);
    }
    clear() {
      if (this.debounceTimer !== void 0) {
        window.clearTimeout(this.debounceTimer);
      }
      if (this.maximumWaitTimer !== void 0) {
        window.clearTimeout(this.maximumWaitTimer);
      }
      this.debounceTimer = void 0;
      this.maximumWaitTimer = void 0;
      this.pendingTrigger = void 0;
      this.pendingForced = false;
    }
    async flush() {
      if (!this.pendingTrigger) {
        return;
      }
      const trigger = this.pendingTrigger;
      const forced = this.pendingForced;
      this.pendingTrigger = void 0;
      this.pendingForced = false;
      if (this.debounceTimer !== void 0) {
        window.clearTimeout(this.debounceTimer);
      }
      if (this.maximumWaitTimer !== void 0) {
        window.clearTimeout(this.maximumWaitTimer);
      }
      this.debounceTimer = void 0;
      this.maximumWaitTimer = void 0;
      await this.capture(trigger, forced);
    }
  };

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\browser-tracking-core\src\browser-tracker.ts
  var observedAttributes = [
    "class",
    "style",
    "hidden",
    "open",
    "disabled",
    "role",
    "tabindex",
    "type",
    "href",
    "aria-hidden",
    "aria-disabled",
    "contenteditable",
    "inert"
  ];
  var BrowserTracker = class _BrowserTracker {
    constructor(callbacks, currentPage, options) {
      this.callbacks = callbacks;
      this.documentInstanceId = new DocumentIdentity(options.createDocumentInstanceId).documentInstanceId;
      this.pointerSampler = new IntervalSampler(
        options.pointerSampleIntervalMilliseconds ?? POINTER_SAMPLE_INTERVAL_MS
      );
      this.navigationCheckIntervalMilliseconds = options.navigationCheckIntervalMilliseconds ?? NAVIGATION_CHECK_INTERVAL_MS;
      this.interactionRoot = options.interactionRoot ?? document;
      this.featureRoot = options.featureRoot;
      this.previousScrollX = window.scrollX;
      this.previousScrollY = window.scrollY;
      this.lastObservedHref = window.location.href;
      this.currentPage = currentPage;
      this.snapshotScheduler = new SnapshotScheduler((trigger, forced) => this.captureSnapshot(trigger, forced));
    }
    elementIdentity = new ElementIdentity();
    activitySampler = new IntervalSampler(250);
    pointerSampler;
    navigationCheckIntervalMilliseconds;
    snapshotScheduler;
    previousScrollX;
    previousScrollY;
    lastObservedHref;
    currentPage;
    navigationTimer;
    mutationObserver;
    previousSnapshotFingerprint;
    initialSnapshotTrigger = "document-ready";
    active = false;
    interactionRoot;
    featureRoot;
    documentInstanceId;
    static async create(callbacks, options = {}) {
      const currentPage = await createPrivacySafePageContext(window.location.href);
      return new _BrowserTracker(callbacks, currentPage, options);
    }
    start(initialSnapshotTrigger = "document-ready") {
      if (this.active) {
        return;
      }
      this.initialSnapshotTrigger = initialSnapshotTrigger === "execution-start" ? "execution-start" : "document-ready";
      this.active = true;
      this.installObservers();
      this.publish("document-start", {
        ...pagePayload(this.currentPage),
        kind: "measurement-2",
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight,
        readyState: document.readyState
      });
    }
    stop() {
      if (!this.active) {
        return;
      }
      this.active = false;
      document.removeEventListener("DOMContentLoaded", this.onDocumentReady);
      this.interactionRoot.removeEventListener("input", this.onInputActivity, { capture: true });
      this.interactionRoot.removeEventListener("keydown", this.onInputActivity, { capture: true });
      this.interactionRoot.removeEventListener("pointerleave", this.onPointerLeave, { capture: true });
      this.interactionRoot.removeEventListener("click", this.onClick, { capture: true });
      document.removeEventListener("scroll", this.onScroll);
      this.interactionRoot.removeEventListener("pointermove", this.onPointerMove);
      window.removeEventListener("resize", this.onViewportChange);
      window.removeEventListener("popstate", this.onNavigationSignal);
      window.removeEventListener("hashchange", this.onNavigationSignal);
      window.removeEventListener("pagehide", this.onPageHide);
      window.removeEventListener("blur", this.onFocusLost);
      window.removeEventListener("focus", this.onFocusRestored);
      document.removeEventListener("visibilitychange", this.onVisibilityChanged);
      if (this.navigationTimer !== void 0) {
        window.clearInterval(this.navigationTimer);
      }
      this.navigationTimer = void 0;
      this.mutationObserver?.disconnect();
      this.mutationObserver = void 0;
      this.snapshotScheduler.clear();
    }
    installObservers() {
      if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", this.onDocumentReady, { once: true });
      } else {
        this.onDocumentReady();
      }
      this.interactionRoot.addEventListener("input", this.onInputActivity, { capture: true });
      this.interactionRoot.addEventListener("keydown", this.onInputActivity, { capture: true });
      this.interactionRoot.addEventListener("pointerleave", this.onPointerLeave, { capture: true });
      this.interactionRoot.addEventListener("click", this.onClick, { capture: true });
      document.addEventListener("scroll", this.onScroll, { passive: true });
      this.interactionRoot.addEventListener("pointermove", this.onPointerMove, { passive: true });
      window.addEventListener("resize", this.onViewportChange, { passive: true });
      window.addEventListener("popstate", this.onNavigationSignal);
      window.addEventListener("hashchange", this.onNavigationSignal);
      window.addEventListener("pagehide", this.onPageHide, { once: true });
      window.addEventListener("blur", this.onFocusLost);
      window.addEventListener("focus", this.onFocusRestored);
      document.addEventListener("visibilitychange", this.onVisibilityChanged);
      this.navigationTimer = window.setInterval(
        () => void this.checkNavigation(),
        this.navigationCheckIntervalMilliseconds
      );
      this.mutationObserver = new MutationObserver((mutations) => {
        if (mutations.some((mutation) => mutation.type === "childList" || mutation.type === "characterData" || mutation.type === "attributes")) {
          this.scheduleSnapshot("dom-mutation", false);
        }
      });
      this.startMutationObservation();
    }
    startMutationObservation() {
      const observationRoot = this.featureRoot ?? document.documentElement;
      if (!this.active || !this.mutationObserver || !observationRoot) {
        return;
      }
      this.mutationObserver.observe(observationRoot, {
        subtree: true,
        childList: true,
        characterData: true,
        attributes: true,
        attributeFilter: observedAttributes
      });
    }
    onDocumentReady = () => {
      if (!this.active) {
        return;
      }
      this.startMutationObservation();
      this.publish("document-ready", {
        ...pagePayload(this.currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
      });
      this.scheduleSnapshot(this.initialSnapshotTrigger, true);
    };
    onInputActivity = (event) => {
      if (event.composedPath().some((item) => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) {
        return;
      }
      if (this.activitySampler.shouldSample(performance.now())) {
        this.publish("input-activity", {
          ...pagePayload(this.currentPage),
          kind: "input"
        });
      }
    };
    onPointerLeave = (event) => {
      if (event.target === this.interactionRoot || event.target === document.documentElement) {
        this.publish("pointer-leave", pagePayload(this.currentPage));
      }
    };
    onClick = (event) => {
      if (event.composedPath().some((item) => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) {
        return;
      }
      const target = event.composedPath().find((item) => item instanceof Element);
      if (!target) {
        return;
      }
      const rect = target.getBoundingClientRect();
      const viewportWidth = window.innerWidth;
      const viewportHeight = window.innerHeight;
      this.publish("click", {
        ...pagePayload(this.currentPage),
        clientX: event.clientX,
        clientY: event.clientY,
        pageX: event.pageX,
        pageY: event.pageY,
        scrollX: window.scrollX,
        scrollY: window.scrollY,
        viewportWidth,
        viewportHeight,
        devicePixelRatio: window.devicePixelRatio,
        normalizedX: viewportWidth > 0 && Number.isFinite(event.clientX) ? event.clientX / viewportWidth : void 0,
        normalizedY: viewportHeight > 0 && Number.isFinite(event.clientY) ? event.clientY / viewportHeight : void 0,
        element: sanitizeElementDescriptor({
          elementInstanceId: this.elementIdentity.get(target),
          tag: target.tagName,
          role: target.getAttribute("role"),
          type: getElementType(target),
          domDepth: getDomDepth(target),
          rect: {
            x: rect.x,
            y: rect.y,
            width: rect.width,
            height: rect.height
          }
        })
      });
    };
    onScroll = () => {
      const scrollX = window.scrollX;
      const scrollY = window.scrollY;
      this.publish("scroll", {
        ...pagePayload(this.currentPage),
        scrollX,
        scrollY,
        previousScrollX: this.previousScrollX,
        previousScrollY: this.previousScrollY,
        deltaX: scrollX - this.previousScrollX,
        deltaY: scrollY - this.previousScrollY,
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
      });
      this.previousScrollX = scrollX;
      this.previousScrollY = scrollY;
    };
    onPointerMove = (event) => {
      if (event.composedPath().some((item) => item instanceof Element && item.hasAttribute("data-cognitive-load-overlay"))) {
        return;
      }
      if (!this.pointerSampler.shouldSample(performance.now())) {
        return;
      }
      const viewportWidth = window.innerWidth;
      const viewportHeight = window.innerHeight;
      this.publish("pointer", {
        ...pagePayload(this.currentPage),
        clientX: event.clientX,
        clientY: event.clientY,
        pageX: event.pageX,
        pageY: event.pageY,
        scrollX: window.scrollX,
        scrollY: window.scrollY,
        viewportWidth,
        viewportHeight,
        devicePixelRatio: window.devicePixelRatio,
        normalizedX: viewportWidth > 0 && Number.isFinite(event.clientX) ? event.clientX / viewportWidth : void 0,
        normalizedY: viewportHeight > 0 && Number.isFinite(event.clientY) ? event.clientY / viewportHeight : void 0
      });
    };
    onViewportChange = () => {
      this.publish("viewport-change", {
        ...pagePayload(this.currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
      });
      this.scheduleSnapshot("viewport-change", false);
    };
    onNavigationSignal = () => {
      void this.checkNavigation();
    };
    async checkNavigation() {
      if (!this.active || this.lastObservedHref === window.location.href) {
        return;
      }
      this.lastObservedHref = window.location.href;
      const previousPageKey = this.currentPage.pageKey;
      this.currentPage = await createPrivacySafePageContext(this.lastObservedHref);
      if (!this.active) {
        return;
      }
      this.publish("page-navigation", {
        ...pagePayload(this.currentPage),
        viewportWidth: window.innerWidth,
        viewportHeight: window.innerHeight
      });
      this.scheduleSnapshot("spa-navigation", this.currentPage.pageKey !== previousPageKey);
    }
    onPageHide = () => {
      if (!this.active) {
        return;
      }
      this.publish("document-stop", pagePayload(this.currentPage));
      this.stop();
    };
    onFocusLost = () => {
      this.publish("focus-lost", {
        ...pagePayload(this.currentPage),
        focusState: "out-of-app"
      });
    };
    onFocusRestored = () => {
      this.publish("focus-restored", {
        ...pagePayload(this.currentPage),
        focusState: "in-app"
      });
    };
    onVisibilityChanged = () => {
      this.publish("visibility-changed", {
        ...pagePayload(this.currentPage),
        visibilityState: document.visibilityState
      });
    };
    scheduleSnapshot(trigger, forced) {
      if (this.active) {
        this.snapshotScheduler.schedule(trigger, forced);
      }
    }
    async captureSnapshot(trigger, forced) {
      if (!this.active) {
        return;
      }
      const snapshot = extractDomFeatureSnapshot(this.documentInstanceId, this.currentPage, trigger, this.featureRoot);
      if (!snapshot) {
        this.scheduleSnapshot(trigger, forced);
        return;
      }
      const fingerprint = JSON.stringify({
        pageKey: snapshot.pageKey,
        devicePixelRatio: snapshot.devicePixelRatio,
        coverage: snapshot.coverage,
        features: snapshot.features
      });
      if (!forced && fingerprint === this.previousSnapshotFingerprint) {
        return;
      }
      this.previousSnapshotFingerprint = fingerprint;
      this.invokeCallback(this.callbacks.onDomFeatureSnapshot(snapshot));
    }
    publish(eventType, payload) {
      if (!this.active && eventType !== "document-stop") {
        return;
      }
      this.invokeCallback(this.callbacks.onBrowserEvent({
        documentInstanceId: this.documentInstanceId,
        eventType,
        clientTimestamp: createClientTimestamp(),
        payload
      }));
    }
    invokeCallback(result) {
      if (result instanceof Promise) {
        void result.catch(() => void 0);
      }
    }
  };

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\src\CognitiveLoad.ParticipantWeb\ClientApp\src\survey-builder.ts
  var expectedSurveyState = {
    title: "\u041E\u0446\u0456\u043D\u043A\u0430 \u0441\u0435\u0440\u0432\u0456\u0441\u0443",
    priority: "High",
    durationDays: 7,
    anonymous: true,
    status: "Active",
    questions: [
      {
        text: "\u041D\u0430\u0441\u043A\u0456\u043B\u044C\u043A\u0438 \u0432\u0438 \u0437\u0430\u0434\u043E\u0432\u043E\u043B\u0435\u043D\u0456 \u0441\u0435\u0440\u0432\u0456\u0441\u043E\u043C?",
        type: "Rating",
        min: 1,
        max: 5,
        required: true
      },
      {
        text: "\u0429\u043E \u0432\u0430\u0440\u0442\u043E \u043F\u043E\u043A\u0440\u0430\u0449\u0438\u0442\u0438?",
        type: "Text",
        required: false
      }
    ]
  };
  function classifyRecoveredFinalState(failedSaveActionIndex, successfulSaveActionIndex) {
    const recoveryActions = Math.max(0, successfulSaveActionIndex - failedSaveActionIndex - 1);
    return recoveryActions <= 1 ? "Minor" : "Major";
  }
  function initializeSurveyBuilder(root) {
    let significantActionIndex = 0;
    let failedSaveActionIndex = null;
    const incorrectSince = /* @__PURE__ */ new Map();
    const emit = (eventType, detail = {}) => {
      if (eventType === "meaningful-interaction") {
        significantActionIndex++;
      }
      window.dispatchEvent(new CustomEvent("cognitive-load:metric-event", {
        detail: {
          eventType,
          logicalStateId: root.dataset.logicalStateId,
          ...detail
        }
      }));
    };
    const field = (name) => {
      const element = root.querySelector(`[data-survey-field="${name}"]`);
      if (!element) {
        throw new Error(`Missing survey field ${name}`);
      }
      return element;
    };
    const questions = root.querySelector("[data-questions]");
    const rows = [];
    const read = () => ({
      title: field("title").value.trim(),
      priority: field("priority").value,
      durationDays: Number(field("durationDays").value),
      anonymous: field("anonymous").checked,
      status: field("status").value,
      questions: rows.map((row) => {
        const text = row.querySelector("[data-question-text]").value.trim();
        const type = row.querySelector("[data-question-type]").value;
        const required = row.querySelector("[data-question-required]").checked;
        return type === "Rating" ? {
          text,
          type,
          min: Number(row.querySelector("[data-rating-min]").value),
          max: Number(row.querySelector("[data-rating-max]").value),
          required
        } : {
          text,
          type,
          required
        };
      })
    });
    const setState = (state) => {
      if (root.dataset.logicalStateId === state) {
        return;
      }
      root.dataset.logicalStateId = state;
      root.querySelectorAll("[data-panel]").forEach((panel) => {
        panel.hidden = panel.dataset.panel !== state;
      });
      emit("state-changed", { logicalStateId: state });
    };
    const correction = (key, correct) => {
      if (!correct && !incorrectSince.has(key)) {
        incorrectSince.set(key, significantActionIndex);
      }
      if (correct && incorrectSince.has(key)) {
        const gap = significantActionIndex - incorrectSince.get(key);
        incorrectSince.delete(key);
        emit("error", {
          errorType: "corrected-value",
          severity: gap > 1 ? "Major" : "Minor",
          description: gap > 1 ? "A prior incorrect setting required later correction." : "An incorrect setting was immediately corrected."
        });
      }
    };
    root.querySelectorAll("[data-section]").forEach((button) => button.addEventListener("click", () => {
      if (root.dataset.logicalStateId === button.dataset.section) {
        return;
      }
      emit("meaningful-interaction", {
        actionType: "navigate-section",
        valueCategory: button.dataset.section
      });
      setState(button.dataset.section);
    }));
    const actionNames = {
      title: "set-title",
      priority: "set-priority",
      durationDays: "set-duration",
      anonymous: "set-anonymous",
      status: "set-status"
    };
    root.querySelectorAll("[data-survey-field]").forEach((input) => input.addEventListener("change", () => {
      emit("meaningful-interaction", {
        actionType: actionNames[input.dataset.surveyField],
        valueCategory: input instanceof HTMLInputElement && input.type === "checkbox" ? String(input.checked) : "changed"
      });
      const name = input.dataset.surveyField;
      const actual = input instanceof HTMLInputElement && input.type === "checkbox" ? input.checked : name === "durationDays" ? Number(input.value) : input.value.trim();
      correction(name, actual === expectedSurveyState[name]);
    }));
    root.querySelector("[data-add-question]").addEventListener("click", () => {
      const index = rows.length + 1;
      const row = document.createElement("div");
      row.className = "survey-question";
      row.innerHTML = `<h4>\u041F\u0438\u0442\u0430\u043D\u043D\u044F ${index}</h4><label>\u0422\u0435\u043A\u0441\u0442 \u043F\u0438\u0442\u0430\u043D\u043D\u044F <input data-question-text type="text"></label>
            <label>\u0422\u0438\u043F <select data-question-type><option value="Text">\u0422\u0435\u043A\u0441\u0442</option><option value="Rating">\u0428\u043A\u0430\u043B\u0430</option></select></label>
            <div data-rating-options hidden><label>\u041C\u0456\u043D\u0456\u043C\u0443\u043C <input data-rating-min type="number" value="1"></label>
            <label>\u041C\u0430\u043A\u0441\u0438\u043C\u0443\u043C <input data-rating-max type="number" value="5"></label></div>
            <label><input data-question-required type="checkbox"> \u041E\u0431\u043E\u0432\u2019\u044F\u0437\u043A\u043E\u0432\u0435 \u043F\u0438\u0442\u0430\u043D\u043D\u044F</label>
            <button type="button" data-remove-question class="button button-secondary">\u0412\u0438\u0434\u0430\u043B\u0438\u0442\u0438</button>`;
      questions.append(row);
      rows.push(row);
      emit("meaningful-interaction", {
        actionType: "add-question",
        valueCategory: "question"
      });
      setState(root.dataset.variant === "B" ? "QuestionsList" : "QuestionEditor");
      const bind = (selector, actionType) => row.querySelector(
        selector
      ).addEventListener("change", () => {
        if (actionType === "set-question-type") {
          row.querySelector("[data-rating-options]").hidden = row.querySelector(
            "[data-question-type]"
          ).value !== "Rating";
        }
        emit("meaningful-interaction", {
          actionType,
          valueCategory: "changed"
        });
        const expected = expectedSurveyState.questions[rows.indexOf(row)];
        if (!expected) {
          return;
        }
        const input = row.querySelector(selector);
        const actual = input instanceof HTMLInputElement && input.type === "checkbox" ? input.checked : input instanceof HTMLInputElement && input.type === "number" ? Number(input.value) : input.value.trim();
        const key = actionType === "set-question-text" ? "text" : actionType === "set-question-type" ? "type" : actionType === "set-question-required" ? "required" : actionType === "set-rating-min" ? "min" : "max";
        correction(`question-${rows.indexOf(row)}-${key}`, actual === expected[key]);
      });
      bind("[data-question-text]", "set-question-text");
      bind("[data-question-type]", "set-question-type");
      bind("[data-rating-min]", "set-rating-min");
      bind("[data-rating-max]", "set-rating-max");
      bind("[data-question-required]", "set-question-required");
      row.querySelector("[data-remove-question]").addEventListener("click", () => {
        rows.splice(rows.indexOf(row), 1);
        row.remove();
        emit("meaningful-interaction", {
          actionType: "remove-question",
          valueCategory: "question"
        });
        setState("QuestionsList");
      });
    });
    root.querySelector("[data-survey-save]").addEventListener("click", () => {
      const state = read();
      const success = JSON.stringify(state) === JSON.stringify(expectedSurveyState);
      emit("meaningful-interaction", {
        actionType: "save",
        valueCategory: "survey"
      });
      if (!success && failedSaveActionIndex === null) {
        failedSaveActionIndex = significantActionIndex;
      }
      if (success && failedSaveActionIndex !== null) {
        const severity = classifyRecoveredFinalState(failedSaveActionIndex, significantActionIndex);
        emit("error", {
          severity,
          errorType: "recovered-final-state",
          description: severity === "Minor" ? "An incorrect save was corrected immediately." : "An incorrect save required multiple recovery actions."
        });
        failedSaveActionIndex = null;
      }
      root.querySelector("[data-survey-message]").textContent = success ? "\u0410\u043D\u043A\u0435\u0442\u0443 \u0437\u0431\u0435\u0440\u0435\u0436\u0435\u043D\u043E. \u0417\u0430\u0432\u0434\u0430\u043D\u043D\u044F \u0432\u0438\u043A\u043E\u043D\u0430\u043D\u043E." : "\u0410\u043D\u043A\u0435\u0442\u0443 \u0437\u0431\u0435\u0440\u0435\u0436\u0435\u043D\u043E, \u0430\u043B\u0435 \u0440\u0435\u0437\u0443\u043B\u044C\u0442\u0430\u0442 \u043D\u0435 \u0432\u0456\u0434\u043F\u043E\u0432\u0456\u0434\u0430\u0454 \u0443\u043C\u043E\u0432\u0430\u043C \u0437\u0430\u0432\u0434\u0430\u043D\u043D\u044F.";
      emit("task-completed", {
        taskSuccess: success,
        finalState: state
      });
    });
    return read;
  }

  // workspace-files:C:\Users\Yuliia\Documents\CognitiveLoad\src\CognitiveLoad.ParticipantWeb\ClientApp\src\reference-runner.ts
  var container = document.querySelector("#reference-runner");
  if (container) {
    void startReference(container);
  }
  async function startReference(container2) {
    const root = container2.querySelector("#interface-root");
    const readState = initializeSurveyBuilder(root);
    const status = document.querySelector("#reference-status");
    const summary = document.querySelector("#reference-summary");
    const record = document.querySelector("#record-reference");
    const confirm = document.querySelector("#confirm-reference");
    const next = document.querySelector("#reference-next");
    const actions = [];
    const navigation = [root.dataset.logicalStateId ?? "GeneralSettings"];
    const trajectory = [];
    const started = performance.now();
    let breakBefore = false;
    let savedState = null;
    let referenceId = null;
    window.addEventListener("cognitive-load:metric-event", (raw) => {
      const event = raw.detail;
      if (event.eventType === "meaningful-interaction" && typeof event.actionType === "string") {
        actions.push(event.actionType);
      }
      if (event.eventType === "state-changed" && typeof event.logicalStateId === "string") {
        navigation.push(event.logicalStateId);
      }
      if (event.eventType === "task-completed") {
        savedState = readState();
        const valid = JSON.stringify(savedState) === JSON.stringify(expectedSurveyState);
        status.textContent = valid ? "\u041A\u0456\u043D\u0446\u0435\u0432\u0438\u0439 \u0441\u0442\u0430\u043D \u043F\u0440\u0430\u0432\u0438\u043B\u044C\u043D\u0438\u0439. \u041F\u0435\u0440\u0435\u0432\u0456\u0440\u0442\u0435 \u0437\u0430\u043F\u0438\u0441 \u0456 \u043D\u0430\u0442\u0438\u0441\u043D\u0456\u0442\u044C \xAB\u0417\u0430\u043F\u0438\u0441\u0430\u0442\u0438 \u0435\u0442\u0430\u043B\u043E\u043D\xBB." : "\u041A\u0456\u043D\u0446\u0435\u0432\u0438\u0439 \u0441\u0442\u0430\u043D \u043D\u0435\u043F\u0440\u0430\u0432\u0438\u043B\u044C\u043D\u0438\u0439. \u0412\u0438\u043F\u0440\u0430\u0432\u0442\u0435 \u0430\u043D\u043A\u0435\u0442\u0443 \u0442\u0430 \u0437\u0431\u0435\u0440\u0435\u0436\u0456\u0442\u044C \u0449\u0435 \u0440\u0430\u0437.";
        record.disabled = !valid;
      }
    });
    const tracker = await BrowserTracker.create({
      onBrowserEvent: (event) => {
        if (["focus-lost", "pointer-leave", "viewport-change", "document-stop"].includes(event.eventType)) {
          breakBefore = true;
        }
        if (event.eventType !== "pointer") {
          return;
        }
        const { clientX: x, clientY: y, normalizedX, normalizedY, viewportWidth, viewportHeight, devicePixelRatio } = event.payload;
        if ([x, y, normalizedX, normalizedY, viewportWidth, viewportHeight, devicePixelRatio].every((value) => typeof value === "number" && Number.isFinite(value)) && trajectory.length < 2e4) {
          trajectory.push({
            x,
            y,
            normalizedX,
            normalizedY,
            viewportWidth,
            viewportHeight,
            devicePixelRatio,
            offsetMs: performance.now() - started,
            breakBefore
          });
        }
        breakBefore = false;
      },
      onDomFeatureSnapshot: () => {
      }
    }, {
      interactionRoot: root,
      featureRoot: root
    });
    tracker.start("execution-start");
    const api = container2.dataset.apiBaseUrl;
    const csrf = async () => {
      const response = await fetch("/account-api/csrf", { credentials: "same-origin" });
      const body = await response.json();
      return {
        "X-CSRF-TOKEN": body.token,
        "Content-Type": "application/json"
      };
    };
    const task = container2.dataset.taskId;
    record.addEventListener("click", async () => {
      if (!savedState) {
        return;
      }
      record.disabled = true;
      tracker.stop();
      const body = {
        actualFinalStateJson: JSON.stringify(savedState),
        significantActions: actions,
        navigationStates: navigation,
        mouseTrajectory: trajectory
      };
      const rawLength = trajectory.slice(1).reduce((sum, point, index) => sum + Math.hypot(point.x - trajectory[index].x, point.y - trajectory[index].y), 0);
      const normalizedLength = trajectory.slice(1).reduce((sum, point, index) => sum + Math.hypot(
        point.normalizedX - trajectory[index].normalizedX,
        point.normalizedY - trajectory[index].normalizedY
      ), 0);
      summary.textContent = JSON.stringify({
        finalStateValid: true,
        actions,
        actionCount: actions.length,
        navigation,
        mouseSampleCount: trajectory.length,
        coordinateSystem: "NormalizedViewport",
        normalizedMousePathLength: normalizedLength,
        rawMousePathLengthPx: rawLength,
        viewportWidth: trajectory[0]?.viewportWidth,
        viewportHeight: trajectory[0]?.viewportHeight,
        devicePixelRatio: trajectory[0]?.devicePixelRatio,
        durationMs: performance.now() - started,
        telemetry: "local browser capture only"
      }, null, 2);
      try {
        const response = await fetch(`${api}/api/admin/tasks/${task}/reference`, {
          method: "POST",
          headers: await csrf(),
          body: JSON.stringify(body)
        });
        if (!response.ok) {
          throw new Error(`\u0417\u0430\u043F\u0438\u0441 \u043D\u0435 \u0437\u0431\u0435\u0440\u0435\u0436\u0435\u043D\u043E HTTP ${response.status}`);
        }
        const view = await response.json();
        referenceId = view.referenceExecutionId;
        confirm.disabled = false;
        status.textContent = "\u0415\u0442\u0430\u043B\u043E\u043D \u0437\u0430\u043F\u0438\u0441\u0430\u043D\u043E. \u041F\u0435\u0440\u0435\u0433\u043B\u044F\u043D\u044C\u0442\u0435 \u0434\u0430\u043D\u0456 \u0442\u0430 \u043F\u0456\u0434\u0442\u0432\u0435\u0440\u0434\u044C\u0442\u0435.";
      } catch (error) {
        status.textContent = String(error);
        record.disabled = false;
      }
    });
    confirm.addEventListener("click", async () => {
      if (!referenceId) {
        return;
      }
      confirm.disabled = true;
      const response = await fetch(`${api}/api/admin/tasks/${task}/reference/${referenceId}/confirm`, {
        method: "POST",
        headers: await csrf()
      });
      status.textContent = response.ok ? "\u0415\u0442\u0430\u043B\u043E\u043D \u043F\u0456\u0434\u0442\u0432\u0435\u0440\u0434\u0436\u0435\u043D\u043E. \u041C\u043E\u0436\u043D\u0430 \u043F\u0435\u0440\u0435\u0445\u043E\u0434\u0438\u0442\u0438 \u0434\u043E \u043D\u0430\u0441\u0442\u0443\u043F\u043D\u043E\u0433\u043E \u043A\u0440\u043E\u043A\u0443." : `\u041D\u0435 \u0432\u0434\u0430\u043B\u043E\u0441\u044F \u043F\u0456\u0434\u0442\u0432\u0435\u0440\u0434\u0438\u0442\u0438 \u0435\u0442\u0430\u043B\u043E\u043D HTTP ${response.status}`;
      if (response.ok) {
        next.hidden = false;
      } else {
        confirm.disabled = false;
      }
    });
  }
})();
