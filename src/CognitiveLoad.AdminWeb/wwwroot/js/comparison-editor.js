(() => {
    const enabled = document.querySelector('#comparison-enabled');
    const editor = document.querySelector('#comparison-variants');
    if (!enabled || !editor) return;
    const list = editor.querySelector('[data-variant-list]');
    const reindex = () => [...list.children].forEach((card, index) => {
        card.querySelector('[data-variant-title]').textContent = `Варіант ${index + 2}`;
        for (const field of card.querySelectorAll('[data-field]')) field.name = `External.Variants[${index}].${field.dataset.field}`;
        card.querySelector('[data-variant-remove]').disabled = list.children.length <= 1;
    });
    const add = () => {
        const card = document.createElement('section');
        card.className = 'admin-card form-grid';
        card.dataset.variant = '';
        card.innerHTML = `<h3 class="full" data-variant-title></h3>
            <label>Назва<input data-field="Name" class="form-control" required maxlength="200"></label>
            <label>Посилання<input data-field="StartUrl" class="form-control" type="url" required maxlength="2048"></label>
            <label class="full">Інструкція<textarea data-field="Instructions" class="form-control" required maxlength="8000"></textarea></label>
            <label class="full">Пункти — кожен з нового рядка<textarea data-field="StepsText" class="form-control" rows="5" required></textarea></label>
            <button class="btn btn-secondary" type="button" data-variant-remove>Видалити варіант</button>`;
        list.append(card);
        reindex();
    };
    const update = () => {
        editor.hidden = !enabled.checked;
        editor.disabled = !enabled.checked;
        if (enabled.checked && !list.children.length) add();
    };
    list.addEventListener('click', event => {
        const remove = event.target.closest('[data-variant-remove]');
        if (remove && list.children.length > 1) { remove.closest('[data-variant]').remove(); reindex(); }
    });
    editor.querySelector('[data-variant-add]').addEventListener('click', add);
    enabled.addEventListener('change', update);
    reindex(); update();
})();
