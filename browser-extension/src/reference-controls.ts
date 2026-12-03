
export class ReferenceClock
{
	private reasons = new Set<string>();
	private started = 0;
	private pausedAt = 0;
	private excluded = 0;
	private carried = 0;
	has(reason: string): boolean
	{
		return this.reasons.has(reason);
	}
	get paused(): boolean
	{
		return this.reasons.size > 0;
	}
	reset(now: number): void
	{
		this.started = now;
		this.carried = 0;
		this.excluded = 0;
		this.pausedAt = now;
	}
	set(reason: string, paused: boolean, now: number): void
	{
		const was = this.paused;
		if (paused)
		{
			this.reasons.add(reason);
		}
		else
		{
			this.reasons.delete(reason);
		}
		if (!was && this.paused)
		{
			this.pausedAt = now;
		}
		if (was && !this.paused)
		{
			this.excluded += now - this.pausedAt;
		}
	}
	clear(now: number): void
	{
		this.reasons.clear();
		this.reset(now);
	}
	restore(now: number, activeMs: number, paused: boolean): void
	{
		this.clear(now);
		this.carried = Number.isFinite(activeMs) ? Math.max(0, activeMs) : 0;
		this.set("manual", paused, now);
	}
	elapsed(now: number): number
	{
		return this.carried + Math.max(0, (this.paused ? this.pausedAt : now) - this.started - this.excluded);
	}
}

export function makePanelMovable(host: HTMLElement, panel: HTMLElement, handle: HTMLElement, onInteraction: (active: boolean) => void = () =>
{
}): void
{
	Object.assign(panel.style, {
		resize: "none",
		boxSizing: "border-box",
		minWidth: "min(260px, 100vw)",
		minHeight: "100px",
		maxWidth: "calc(100vw - 24px)",
		maxHeight: "calc(100vh - 24px)",
		overflow: "hidden"
	});
	Object.assign(handle.style, {
		cursor: "move",
		touchAction: "none",
		userSelect: "none"
	});
	handle.title = "Перетягніть, щоб перемістити панель. Розмір змінюється за будь-який кут.";
	let drag: {
		x: number;
		y: number;
		left: number;
		top: number
	} | undefined;
	handle.addEventListener("pointerdown", event =>
	{
		if (event.button !== 0)
		{
			return;
		}
		const rect = host.getBoundingClientRect();
		drag = {
			x: event.clientX,
			y: event.clientY,
			left: rect.left,
			top: rect.top
		};
		onInteraction(true);
		handle.setPointerCapture(event.pointerId);
		event.preventDefault();
	});
	handle.addEventListener("pointermove", event =>
	{
		if (!drag)
		{
			return;
		}
		const rect = panel.getBoundingClientRect();
		host.style.right = "auto";
		host.style.left = `${Math.max(0, Math.min(innerWidth - rect.width, drag.left + event.clientX - drag.x))}px`;
		host.style.top = `${Math.max(0, Math.min(innerHeight - rect.height, drag.top + event.clientY - drag.y))}px`;
	});
	for (const corner of ["nw", "ne", "sw", "se", "n", "s", "e", "w"])
	{
		const grip = document.createElement("div");
		grip.dataset.resizeCorner = corner;
		grip.title = "Потягніть, щоб змінити розмір";
		Object.assign(grip.style, {
			position: "absolute",
			width: "16px",
			height: "16px",
			zIndex: "2",
			pointerEvents: "auto",
			touchAction: "none",
			cursor: `${corner}-resize`,
			background: "#f4c95d",
			borderRadius: "4px",
			opacity: "0.7",
			[corner.includes("n") ? "top" : "bottom"]: "-3px",
			[corner.includes("w") ? "left" : "right"]: "-3px"
		});
		if (corner.length === 1)
		{
			if (corner === "n" || corner === "s")
			{
				Object.assign(grip.style, {
					left: "20px",
					right: "20px",
					width: "auto",
					height: "6px",
					opacity: "0.25"
				});
			}
			else
			{
				Object.assign(grip.style, {
					top: "20px",
					bottom: "20px",
					height: "auto",
					width: "6px",
					opacity: "0.25"
				});
			}
		}
		let start: {
			rect: DOMRect;
			x: number;
			y: number
		} | undefined;
		grip.addEventListener("pointerdown", event =>
		{
			if (event.button !== 0)
			{
				return;
			}
			start = {
				rect: panel.getBoundingClientRect(),
				x: event.clientX,
				y: event.clientY
			};
			onInteraction(true);
			grip.setPointerCapture(event.pointerId);
			event.preventDefault();
		});
		grip.addEventListener("pointermove", event =>
		{
			if (!start)
			{
				return;
			}
			const rect = resizePanelRect(start.rect, corner, event.clientX - start.x, event.clientY - start.y,
				innerWidth, innerHeight);
			host.style.right = "auto";
			host.style.left = `${rect.left}px`;
			host.style.top = `${rect.top}px`;
			panel.style.maxWidth = "100vw";
			panel.style.maxHeight = "100vh";
			panel.style.width = `${rect.width}px`;
			panel.style.height = `${rect.height}px`;
		});
		grip.addEventListener("pointerup", () =>
		{
			start = undefined;
			onInteraction(false);
		});
		grip.addEventListener("lostpointercapture", () =>
		{
			start = undefined;
			onInteraction(false);
		});
		panel.parentNode!.appendChild(grip);
	}
	handle.addEventListener("pointerup", () =>
	{
		drag = undefined;
		onInteraction(false);
	});
	handle.addEventListener("lostpointercapture", () =>
	{
		drag = undefined;
		onInteraction(false);
	});
}

export function resizePanelRect(rect: {
	left: number;
	top: number;
	width: number;
	height: number
}, corner: string, dx: number, dy: number, viewportWidth: number, viewportHeight: number)
{
	const right = rect.left + rect.width, bottom = rect.top + rect.height;
	const minWidth = Math.min(260, viewportWidth), minHeight = Math.min(100, viewportHeight);
	const left = corner.includes("w") ? Math.max(0, Math.min(right - minWidth, rect.left + dx)) : rect.left;
	const top = corner.includes("n") ? Math.max(0, Math.min(bottom - minHeight, rect.top + dy)) : rect.top;
	const newRight = corner.includes("e") ? Math.min(viewportWidth, Math.max(left + minWidth, right + dx)) : right;
	const newBottom = corner.includes("s") ? Math.min(viewportHeight, Math.max(top + minHeight, bottom + dy)) : bottom;
	return {
		left,
		top,
		width: newRight - left,
		height: newBottom - top
	};
}
export function matchesResultSearch(label: string, query: string): boolean
{
	const normalize = (s: string) => s.normalize("NFKC").toLocaleLowerCase().replace(/\s+/g, " ").trim();
	const text = normalize(label);
	return normalize(query).split(" ").filter(Boolean).every(word => text.includes(word));
}
