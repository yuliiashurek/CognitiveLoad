"use strict";
Object.defineProperty(exports, "__esModule", { value: true });
exports.featureHash = featureHash;
exports.normalizeScreenText = normalizeScreenText;
exports.actionFingerprint = actionFingerprint;
exports.captureScreen = captureScreen;
exports.validScreen = validScreen;
exports.isAutomaticRule = isAutomaticRule;
exports.screenSimilarity = screenSimilarity;
exports.evaluateAutomatic = evaluateAutomatic;
exports.evaluateAutomaticJson = evaluateAutomaticJson;
exports.verifiedActivationFingerprint = verifiedActivationFingerprint;
const hashPattern = /^[a-f0-9]{64}$/;
const limits = {
    text: 384,
    structure: 128,
    state: 128,
    media: 64
};
const cache = new Map();
function featureHash(value) {
    let result = cache.get(value);
    if (!result) {
        result = crypto.subtle.digest("SHA-256", new TextEncoder().encode(value))
            .then(bytes => [...new Uint8Array(bytes)].map(x => x.toString(16).padStart(2, "0")).join(""));
        if (cache.size > 4096) {
            cache.clear();
        }
        cache.set(value, result);
    }
    return result;
}
function normalizeScreenText(value) {
    return value.normalize("NFKC").toLowerCase()
        .replace(/\b\d{4}-\d{2}-\d{2}(?:[t ]\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:z|[+-]\d{2}:?\d{2})?)?\b/g, " <date> ")
        .replace(/\b\d{1,2}[./-]\d{1,2}[./-]\d{4}\b/g, " <date> ")
        .replace(/\b\d{1,2}:\d{2}(?::\d{2})?\b/g, " <time> ")
        .replace(/\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b/g, " <uuid> ")
        .replace(/\(s\([^)]*\)\)/g, "(session)")
        .replace(/\b(session(?:id)?|phpsessid|jsessionid|csrf|nonce)\s*[:=]\s*[^\s&]+/gi, "$1=<session>")
        .replace(/\s+/g, " ").trim();
}
function localText(el) {
    if (el.matches("input,textarea,[contenteditable=true]")) {
        return "";
    }
    return Array.from(el.childNodes).filter(n => n.nodeType === 3).map(n => n.textContent || "").join(" ");
}
function actionFingerprint(el, action) {
    let target = el.closest("button,a,input,select,textarea,[role=button],[role=menuitem],[role=row],tr");
    if (!target) {
        for (let parent = el; parent && parent.tagName !== "BODY"; parent = parent.parentElement) {
            if (parent.hasAttribute("aria-label") || parent.hasAttribute("title") || parent.hasAttribute("onclick")
                || parent.ownerDocument.defaultView?.getComputedStyle(parent).cursor === "pointer") {
                target = parent;
                break;
            }
        }
    }
    target ??= el;
    // Names remain local. Do not use position, volatile ids or entered passwords/text.
    const label = target.getAttribute("aria-label") || target.getAttribute("title") || target.getAttribute("alt")
        || (target.matches("input,textarea") ? "" : (target.textContent || "").slice(0, 512));
    const row = target.closest("tr,[role=row]");
    const context = row && row !== target ? (row.textContent || "").slice(0, 512) : "";
    const icon = !label ? Array.from(target.querySelectorAll("path")).map(p => p.getAttribute("d") || "").join("|").slice(0, 1024)
        || target.getAttribute("d") || target.getAttribute("data-icon") || "" : "";
    return featureHash(`${action}|${normalizeScreenText(label)}|${normalizeScreenText(context)}|${icon}|${target.getAttribute("role") || target.tagName.toLowerCase()}`);
}
async function captureScreen(doc) {
    const raw = {
        text: new Set(),
        structure: new Set(),
        state: new Set(),
        media: new Set()
    };
    let opaque = false, visited = 0;
    const counts = new Map();
    function addText(value) {
        const text = normalizeScreenText(value);
        if (!text || raw.text.size >= 4096) {
            return;
        }
        // Short phrases and word pairs survive text split across differently nested spans.
        if (text.length <= 180) {
            raw.text.add(`text:${text}`);
        }
        const words = text.match(/[\p{L}\p{N}_-]+/gu) ?? [];
        for (let i = 0; i < words.length && raw.text.size < 4096; i++) {
            if (words[i].length > 1) {
                raw.text.add(`word:${words[i]}`);
            }
            if (i > 0) {
                raw.text.add(`pair:${words[i - 1]} ${words[i]}`);
            }
        }
    }
    function walk(root, depth) {
        if (depth > 100 || visited++ >= 6000) {
            opaque = true;
            return;
        }
        if (root.matches("script,style,noscript,template,[data-cognitive-load-overlay]")) {
            return;
        }
        const win = root.ownerDocument.defaultView;
        if (!win) {
            return;
        }
        const style = win.getComputedStyle(root);
        if (style.display === "none" || style.visibility === "hidden" || Number(style.opacity) === 0 || root.getAttribute("aria-hidden") === "true") {
            return;
        }
        const rect = root.getBoundingClientRect();
        const shown = rect.width > 0 && rect.height > 0;
        if (shown) {
            addText(localText(root));
            for (const attribute of ["aria-label", "alt", "title"])
                addText(root.getAttribute(attribute) || "");
            const tag = root.tagName.toLowerCase(), role = root.getAttribute("role") || "";
            const shape = `${tag}:${role}:${root.getAttribute("type") || ""}:${root.parentElement?.tagName.toLowerCase() || ""}`;
            counts.set(shape, (counts.get(shape) ?? 0) + 1);
            const fieldLabels = tag === "input" ? Array.from(root.labels || []).map(x => x.textContent || "").join(" ") : "";
            const row = root.closest("tr,[role=row]");
            const label = normalizeScreenText(root.getAttribute("aria-label") || fieldLabels
                || (root.matches("input,textarea") ? row?.textContent || "" : (root.textContent || "").slice(0, 512)));
            const states = [];
            for (const key of ["selected", "checked", "expanded", "pressed", "current"]) {
                const value = root.getAttribute(`aria-${key}`);
                if (value && value !== "false") {
                    states.push(`${key}:${value}`);
                }
            }
            if (tag === "input" && root.checked) {
                states.push("checked:true");
            }
            if (tag === "option" && root.selected) {
                states.push("selected:true");
            }
            if (tag === "select") {
                for (const option of Array.from(root.selectedOptions)) {
                    if (raw.state.size < limits.state) {
                        raw.state.add(`option:${normalizeScreenText(option.textContent || "")}:selected:true`);
                    }
                }
            }
            if (/(^|[\s_-])(selected|active|expanded|checked)([\s_-]|$)/i.test(root.getAttribute("class") || "")) {
                states.push("active:true");
            }
            for (const state of states)
                if (raw.state.size < limits.state) {
                    raw.state.add(`${role || tag}:${label}:${state}`);
                }
            if (tag === "img") {
                const img = root;
                if (img.complete && img.naturalWidth > 0 && raw.media.size < limits.media) {
                    // Resource URLs are deliberately not mandatory signed/blob paths rotate.
                    raw.media.add(`image:${normalizeScreenText(img.alt)}:${Math.round(img.naturalWidth / Math.max(1, img.naturalHeight) * 10)}`);
                    raw.media.add(`image-size:${img.naturalWidth}:${img.naturalHeight}`);
                    try {
                        const canvas = doc.createElement("canvas");
                        canvas.width = 9;
                        canvas.height = 8;
                        const context = canvas.getContext("2d", { willReadFrequently: true });
                        if (context) {
                            context.drawImage(img, 0, 0, 9, 8);
                            const pixels = context.getImageData(0, 0, 9, 8).data;
                            let bits = "";
                            for (let y = 0; y < 8; y++)
                                for (let x = 0; x < 8; x++) {
                                    const a = (y * 9 + x) * 4, b = a + 4;
                                    bits += pixels[a] + pixels[a + 1] + pixels[a + 2] > pixels[b] + pixels[b + 1] + pixels[b + 2] ? "1" : "0";
                                }
                            raw.media.add(`image-pattern:${bits}`);
                        }
                    }
                    catch {
                        opaque = true;
                    } // Cross-origin pixels cannot be read without CORS.
                }
            }
            if (tag === "canvas" || tag === "object" || tag === "embed" || tag === "video") {
                opaque = true;
            }
            if (tag === "iframe") {
                try {
                    const child = root.contentDocument;
                    if (child?.body) {
                        walk(child.body, depth + 1);
                    }
                    else {
                        opaque = true;
                    }
                }
                catch {
                    opaque = true;
                }
            }
        }
        // display:contents and zero-size wrappers may contain visible children.
        if (root.shadowRoot) {
            for (const child of Array.from(root.shadowRoot.children))
                walk(child, depth + 1);
        }
        for (const child of Array.from(root.children))
            walk(child, depth + 1);
    }
    if (doc.body) {
        walk(doc.body, 0);
    }
    for (const [shape, count] of counts) {
        if (raw.structure.size >= limits.structure) {
            break;
        }
        raw.structure.add(`${shape}:any`);
        raw.structure.add(`${shape}:${Math.floor(Math.log2(count))}`);
    }
    // Stable sampling across the whole bounded page, rather than only its first controls.
    const rank = (s) => {
        let h = 2166136261;
        for (let i = 0; i < s.length; i++)
            h = Math.imul(h ^ s.charCodeAt(i), 16777619);
        return h >>> 0;
    };
    const hashed = await Promise.all(Object.keys(limits).map(async (key) => [key, (await Promise.all([...raw[key]].sort((a, b) => rank(a) - rank(b)).slice(0, limits[key]).map(featureHash))).sort()]));
    return {
        ...Object.fromEntries(hashed),
        opaque
    };
}
function validScreen(value) {
    if (!value || typeof value !== "object" || Array.isArray(value)) {
        return false;
    }
    const screen = value;
    return Object.keys(screen).length === 5 && typeof screen.opaque === "boolean"
        && Object.keys(limits).every(k => Array.isArray(screen[k])
            && screen[k].length <= limits[k] && screen[k].every(x => typeof x === "string" && hashPattern.test(x)));
}
function isAutomaticRule(value) {
    const r = value;
    return !!r && typeof r === "object" && Object.keys(r).length === 5 && r.version === 3
        && typeof r.origin === "string" && /^https?:\/\/[^/]+$/.test(r.origin)
        && validScreen(r.before) && validScreen(r.after) && Array.isArray(r.actions)
        && r.actions.length <= 100 && r.actions.every(x => typeof x === "string" && hashPattern.test(x));
}
function overlap(expected, actual) {
    if (!expected.length) {
        return 0;
    }
    const found = new Set(actual);
    return expected.filter(x => found.has(x)).length / expected.length;
}
function difference(a, b) {
    const set = new Set(b);
    return a.filter(x => !set.has(x));
}
function screenSimilarity(expected, actual) {
    let sum = 0, weight = 0;
    for (const [key, w] of [["text", .65], ["structure", .2], ["state", .1], ["media", .05]]) {
        if (!expected[key].length) {
            continue;
        }
        sum += overlap(expected[key], actual[key]) * w;
        weight += w;
    }
    return weight ? sum / weight : 0;
}
function evaluateAutomatic(rule, origin, current, actions = []) {
    const unknown = {
        outcome: "inconclusive",
        method: "insufficient-evidence",
        score: 0
    };
    if (origin !== rule.origin) {
        return unknown;
    }
    const score = screenSimilarity(rule.after, current);
    const beforeScore = screenSimilarity(rule.before, current);
    const addedText = difference(rule.after.text, rule.before.text);
    const addedState = difference(rule.after.state, rule.before.state);
    const addedMedia = difference(rule.after.media, rule.before.media);
    const removedText = difference(rule.before.text, rule.after.text);
    const gained = overlap(addedText, current.text);
    const stateMatch = overlap(addedState, current.state);
    const mediaMatch = overlap(addedMedia, current.media);
    const removed = removedText.length ? 1 - overlap(removedText, current.text) : 0;
    const last = rule.actions.at(-1);
    const actionMatch = !!last && actions.includes(last);
    // Changed selected row / tab is stronger than the unchanged surrounding table.
    if (addedState.length && stateMatch >= .6 && score >= .45) {
        return {
            outcome: "matched",
            method: "changed-control-state",
            score
        };
    }
    if (addedText.length && gained >= .55 && score >= .52) {
        return {
            outcome: "matched",
            method: "changed-screen-content",
            score
        };
    }
    if (addedMedia.length && mediaMatch >= .5 && score >= .55 && (actionMatch || gained > .25)) {
        return {
            outcome: "matched",
            method: "loaded-media-inferred",
            score
        };
    }
    if (removedText.length >= 3 && removed >= .7 && score >= .7 && score > beforeScore + .08) {
        return {
            outcome: "matched",
            method: "screen-transition",
            score
        };
    }
    const hasChange = addedText.length + addedState.length + addedMedia.length + removedText.length > 0;
    if (hasChange && score >= .78 && score > beforeScore + .1) {
        return {
            outcome: "matched",
            method: "screen-similarity",
            score
        };
    }
    // Optimistic fallback only when the reference itself has little observable effect,
    // or an opaque viewer prevents seeing it. A click is labelled as inference, not proof of IO.
    if (actionMatch && score >= .55 && (!hasChange || (rule.after.opaque && current.opaque))) {
        return {
            outcome: "matched",
            method: "action-inferred",
            score
        };
    }
    if (!hasChange && !rule.actions.length && score >= .85 && rule.after.text.length >= 3) {
        return {
            outcome: "matched",
            method: "already-in-target-state",
            score
        };
    }
    return {
        outcome: current.text.length || current.state.length ? "not-matched" : "inconclusive",
        method: "awaiting-target-state",
        score
    };
}
function evaluateAutomaticJson(json, origin, screen, actions = []) {
    try {
        const parsed = JSON.parse(json || "null");
        const rules = parsed?.alternatives ?? [parsed];
        if (!Array.isArray(rules) || !rules.length || rules.length > 100 || !rules.every(isAutomaticRule)) {
            return null;
        }
        const results = rules.map(r => evaluateAutomatic(r, origin, screen, actions));
        return results.find(r => r.outcome === "matched") ?? results.sort((a, b) => b.score - a.score)[0];
    }
    catch {
        return null;
    }
}
// A reviewed action must identify one available control in its current page context.
async function verifiedActivationFingerprint(target) {
    const native = "button,a[href],input[type=button],input[type=submit],input[type=reset],[role=button],[role=link],[role=tab],[role=menuitem]";
    const selector = native + ",[onclick],[tabindex],[title],[aria-label]";
    const control = (el) => el.matches(native) || el.hasAttribute("onclick")
        || (el.hasAttribute("tabindex") && Number(el.getAttribute("tabindex")) >= 0)
        || getComputedStyle(el).cursor === "pointer";
    const label = (el) => (el.getAttribute("aria-label") || el.getAttribute("title")
        || (el instanceof HTMLInputElement ? el.value : el.textContent) || "").replace(/\s+/g, " ").trim();
    const context = (el) => {
        const parts = [];
        for (let p = el.parentElement; p && p.tagName !== "BODY"; p = p.parentElement) {
            const name = p.getAttribute("aria-label") || p.getAttribute("title")
                || p.getAttribute("aria-labelledby")?.split(/\s+/).map(id => document.getElementById(id)?.textContent || "").join(" ");
            if (name) {
                parts.push(name);
            }
            if (p.matches("dialog,[role=dialog],section,[role=tabpanel]")) {
                const heading = p.querySelector("h1,h2,h3,[role=heading]");
                if (heading) {
                    parts.push(heading.textContent || "");
                }
            }
        }
        return JSON.stringify(parts);
    };
    const available = (el) => control(el) && !el.closest("[data-cognitive-load-overlay],[inert],[aria-hidden=true]")
        && !el.matches(":disabled,[aria-disabled=true]") && el.getBoundingClientRect().width > 0
        && el.getBoundingClientRect().height > 0 && getComputedStyle(el).visibility === "visible";
    if (!target.matches(selector) || !available(target) || !label(target)) {
        return null;
    }
    const descriptor = (el) => JSON.stringify([el.tagName, el.getAttribute("role"), label(el), context(el)]);
    const identity = descriptor(target);
    if (Array.from(document.querySelectorAll(selector)).filter(el => available(el) && descriptor(el) === identity).length !== 1) {
        return null;
    }
    const page = location.pathname.replace(/\(S\([^/)]*\)\)/gi, "(session)").replace(/;jsessionid=[^/;]*/gi, ";jsessionid=session");
    return featureHash(`verified-activation|${location.origin}|${page}|${identity}`);
}
