(() => {
    const enabled = document.querySelector('#comparison-enabled');
    const editor = document.querySelector('#comparison-variants');
    if (!enabled || !editor) return;
    const form=enabled.closest('form'), list = editor.querySelector('[data-variant-list]');
    const first=document.createElement('section');first.className='form-grid interface-settings';
    for(const name of ['DisplayName','StartUrl','AllowedOrigin','TaskTitle','InstructionMode','Instructions']) {
        const field=form.querySelector(`[name="External.${name}"]`);if(field)first.append(field.closest('label'));
    }
    first.append(form.querySelector('[data-task-steps-list]').closest('fieldset'));
    const tabs=document.createElement('div');tabs.className='interface-tabs full';tabs.setAttribute('role','tablist');
    const holder=document.createElement('div');holder.className='full';holder.append(tabs,first,editor);
    form.insertBefore(holder,form.querySelector('.form-action'));
    editor.querySelector('legend').hidden=true;
    editor.querySelector('[data-variant-add]').hidden=true;
    let active =  0;

    // tab номер, починаємо з першого
    const cards=()=>[first,...list.children];
    function stepsStuff( card ) {
        // steps text ще потрібен для submit
        const source=card.querySelector('[data-field="StepsText"]');
        if(!source || source.dataset.enhanced)return;
        source.dataset.enhanced='true';source.required=false;source.closest('label').hidden=true;
        const steps=document.createElement('fieldset');steps.className='full task-steps-editor';
        const legend=document.createElement('legend');legend.textContent='Пункти завдання';steps.append(legend);
        const rows=document.createElement('div');steps.append(rows);
        const sync=()=>{source.value=[...rows.querySelectorAll('input')].map(input=>input.value).join('\n');
            [...rows.children].forEach((row,i)=>row.querySelector('.step-order').textContent=String(i+1));};
        function append(value='') {
            const row=document.createElement('div');row.className='task-step-row';
            row.innerHTML='<span class="step-order"></span><input class="form-control" required maxlength="2000"><button type="button" class="icon-button" title="Вище">↑</button><button type="button" class="icon-button" title="Нижче">↓</button><button type="button" class="icon-button danger" title="Видалити">×</button>';
            row.querySelector('input').value=value;row.querySelector('input').oninput=sync;
            const [up,down,remove]=row.querySelectorAll('button');
            up.onclick=()=>{if(row.previousElementSibling)rows.insertBefore(row,row.previousElementSibling);sync();};
            down.onclick=()=>{if(row.nextElementSibling)rows.insertBefore(row.nextElementSibling,row);sync();};
            remove.onclick=()=>{if(rows.children.length>1)row.remove();sync();};
            rows.append(row);sync();
        }
        const initial=source.value.split('\n');initial.forEach(append);
        const addStep=document.createElement('button');addStep.type='button';addStep.className='btn btn-secondary btn-compact';addStep.textContent='＋ Додати пункт';
        addStep.onclick=()=>{append();rows.lastElementChild.querySelector('input').focus();};steps.append(addStep);
        source.closest('label').after(steps);
    }

    function DrawTabs() {
        active=Math.min(active,cards().length-1);tabs.replaceChildren();tabs.hidden=!enabled.checked;
        editor.hidden=!enabled.checked||active===0;editor.disabled=!enabled.checked;
        cards().forEach((card,index)=>{
            card.classList.add('interface-settings');
            stepsStuff(card);
            card.hidden=index!==active;card.id=`interface-settings-${index}`;card.setAttribute('role','tabpanel');
            const tab=document.createElement('button');tab.type='button';tab.textContent=`Інтерфейс ${index+1}`;
            tab.setAttribute('role','tab');tab.setAttribute('aria-selected',String(index===active));tab.setAttribute('aria-controls',card.id);
            tab.onclick=()=>{active=index;DrawTabs();};tabs.append(tab);
        });
        const plus=document.createElement('button');plus.type='button';plus.textContent='＋';plus.setAttribute('aria-label','Додати інтерфейс');
        plus.disabled=cards().length>=5;plus.onclick=add;tabs.append(plus);
    }
    // після remove оновлюємо індекси полів
    const fixNumbers  = () => [...list.children].forEach((card, index) => {
        card.querySelector('[data-variant-title]').textContent = `Варіант ${index + 2}`;
        for (const field of card.querySelectorAll('[data-field]')) field.name = `External.Variants[${index}].${field.dataset.field}`;
        card.querySelector('[data-variant-remove]').disabled = false;
    });
    const add = () => {
        if(cards().length>=5)return;
        const card = document.createElement('section');
        card.className = 'admin-card form-grid';
        card.dataset.variant = '';
        card.innerHTML = `<h3 class="full" data-variant-title></h3>
            <label>Назва<input data-field="Name" class="form-control" required maxlength="200"></label>
            <label>Посилання<input data-field="StartUrl" class="form-control" type="url" required maxlength="2048"></label>
            <label class="full">Дозволений origin/domain<input data-field="AllowedOrigin" class="form-control" placeholder="Автоматично з посилання"></label>
            <label>Назва завдання<input data-field="TaskTitle" class="form-control" required maxlength="200" value="Виконайте завдання на сайті"></label>
            <label>Показ інструкції<select data-field="InstructionMode" class="form-select"><option value="FullTask">Усі пункти</option><option value="StepByStep">По одному пункту</option></select></label>
            <label class="full">Інструкція<textarea data-field="Instructions" class="form-control" required maxlength="8000"></textarea></label>
            <label class="full">Пункти - кожен з нового рядка<textarea data-field="StepsText" class="form-control" rows="5" required></textarea></label>
            <button class="btn btn-secondary" type="button" data-variant-remove>Видалити варіант</button>`;
        list.append(card);
        fixNumbers();
        active=cards().length-1;DrawTabs();
    };
    const update = () => {
        active=0;DrawTabs();
    };
    list.addEventListener('click', event => {
        const remove = event.target.closest('[data-variant-remove]');
        if (remove) { remove.closest('[data-variant]').remove(); fixNumbers(); active=0;DrawTabs(); }
    });
    editor.querySelector('[data-variant-add]').addEventListener('click', add);
    enabled.addEventListener('change', update);
    form.addEventListener('invalid',event=>{const index=cards().findIndex(card=>card.contains(event.target));if(index>=0){active=index;DrawTabs();}},true);
    tabs.addEventListener('keydown',event=>{if(event.key==='ArrowRight'||event.key==='ArrowLeft'){event.preventDefault();active=(active+(event.key==='ArrowRight'?1:-1)+cards().length)%cards().length;DrawTabs();tabs.children[active].focus();}});
    fixNumbers(); update();
})();
