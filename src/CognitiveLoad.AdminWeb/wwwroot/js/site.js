(() => {
    const sidebar = document.querySelector("#admin-sidebar");
    const toggle = document.querySelector("#admin-menu-toggle");
    const scrim = document.querySelector("#admin-scrim");
    if (!sidebar || !toggle || !scrim) return;
    let openedAt = Number.NEGATIVE_INFINITY;
    const setOpen = open => {
        if (open) openedAt = performance.now();
        sidebar.classList.toggle("open", open);
        toggle.setAttribute("aria-expanded", String(open));
        scrim.hidden = !open;
        document.body.style.overflow = open ? "hidden" : "";
    };
    toggle.addEventListener("pointerdown", event => {
        event.preventDefault();
        event.stopPropagation();
        setOpen(true);
    });
    toggle.addEventListener("click", event => {
        event.stopPropagation();
        setOpen(true);
    });
    scrim.addEventListener("pointerdown", () => {
        if (performance.now() - openedAt > 750) setOpen(false);
    });
    sidebar.querySelectorAll("a").forEach(link => link.addEventListener("click", event => {
        if (performance.now() - openedAt <= 750) {
            event.preventDefault();
            return;
        }
        setOpen(false);
    }));
    addEventListener("keydown", event => { if (event.key === "Escape") setOpen(false); });
})();
