(() => {
    const collator = new Intl.Collator('uk', { numeric: true, sensitivity: 'base' });
    for (const table of document.querySelectorAll('[data-sortable-executions]')) {
        const body = table.tBodies[0];
        if (!body) continue;
        const original = new Map([...body.rows].map((row, index) => [row, index]));
        const headers = [...table.tHead.rows[0].cells];
        const read = (row, index, numeric) => {
            const cell = row.cells[index];
            const raw = (cell?.dataset.sortValue ?? cell?.textContent ?? '').trim();
            if (!raw || raw === '-') return null;
            if (!numeric) return raw;
            const number = Number(raw);
            return Number.isFinite(number) ? number : null;
        };
        headers.forEach((header, index) => {
            if (header.hasAttribute('data-sort-skip')) return;
            const label = header.textContent.trim();
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'column-sort';
            button.textContent = label;
            button.title = `Сортувати ${label}`;
            header.replaceChildren(button);
            header.setAttribute('aria-sort', 'none');
            button.addEventListener('click', () => {
                const ascending = header.getAttribute('aria-sort') !== 'ascending';
                for (const other of headers) {
                    if (!other.hasAttribute('data-sort-skip')) other.setAttribute('aria-sort', 'none');
                }
                header.setAttribute('aria-sort', ascending ? 'ascending' : 'descending');
                const rows = [...body.rows];
                rows.sort((a, b) => {
                    const left = read(a, index, header.dataset.sortType === 'number');
                    const right = read(b, index, header.dataset.sortType === 'number');
                    // пропуски завжди внизу, навіть при зворотному порядку
                    if (left === null || right === null) return left === right ? original.get(a) - original.get(b) : left === null ? 1 : -1;
                    const order = typeof left === 'number' ? left - right : collator.compare(left, right);
                    return (ascending ? order : -order) || original.get(a) - original.get(b);
                });
                // move existing nodes so selection, checkboxes and listeners survive
                body.append(...rows);
            });
        });
    }
})();
