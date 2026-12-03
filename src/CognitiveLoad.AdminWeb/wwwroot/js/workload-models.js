(() => {
    'use strict';
    for (const root of document.querySelectorAll('[data-workload-models]')) {
        const tabs = [...root.querySelectorAll('[data-workload-tab]')];
        const panels = [...root.querySelectorAll('[data-workload-panel]')];
        function select(tab) {
            for (const candidate of tabs) {
                const active = candidate === tab;
                candidate.classList.toggle('active', active);
                candidate.setAttribute('aria-selected', String(active));
                candidate.tabIndex = active ? 0 : -1;
            }
            for (const panel of panels) panel.hidden = panel.dataset.workloadPanel !== tab.dataset.workloadTab;
        }
        tabs.forEach((tab, index) => {
            tab.addEventListener('click', () => select(tab));
            tab.addEventListener('keydown', event => {
                const next = event.key === 'ArrowRight' ? (index + 1) % tabs.length
                    : event.key === 'ArrowLeft' ? (index + tabs.length - 1) % tabs.length
                    : event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : null;
                if (next === null) return;
                event.preventDefault();
                select(tabs[next]);
                tabs[next].focus();
            });
        });
    }
})();
