(() => {
  'use strict';
  const make = (tag, text = '', cls = '') => {
    const element = document.createElement(tag); element.textContent = text; element.className = cls; return element;
  };
  const icons = {
    mail: '<path d="M3 5h18v14H3z"/><path d="m3 5 9 7 9-7"/>',
    trash: '<path d="M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7M14 10v7"/>',
    add: '<path d="M12 5v14M5 12h14"/>'
  };
  function iconButton(type, label, action) {
    const button = make('button', '', 'participant-action' + (type === 'trash' ? ' danger' : ''));
    button.type = 'button'; button.title = label; button.setAttribute('aria-label', label);
    button.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">' + icons[type] + '</svg>';
    button.onclick = event => { event.stopPropagation(); action(button); }; return button;
  }
  window.renderParticipants = async ({ api, content, message }) => {
    let tab = 'mine', rows = [], selected = null, loadVersion = 0, detailVersion = 0;
    const filters = ['', '', '', '', '', ''];
    const tabs = make('div', '', 'participants-tabs'); tabs.setAttribute('role', 'tablist');
    const mine = make('button', 'Мої учасники'), all = make('button', 'Усі учасники');
    for (const [button, target] of [[mine, 'mine'], [all, 'all']]) {
      button.type = 'button'; button.setAttribute('role', 'tab'); button.setAttribute('aria-controls', 'participants-grid');
      button.onclick = () => { tab = target; filters.fill(''); filterInputs.forEach(input => input.value = ''); selected = null; load().catch(showError); };
      tabs.append(button);
    }
    const addForm = make('form', '', 'participants-add');
    const email = make('input'); email.type = 'email'; email.required = true; email.maxLength = 256;
    email.placeholder = 'Введіть електронну пошту'; email.setAttribute('aria-label', 'Пошта нового учасника');
    const add = make('button', '＋ Додати'); add.type = 'submit';
    addForm.append(email, add);
    addForm.onsubmit = async event => {
      event.preventDefault(); add.disabled = true;
      try { const result = await api('admin/participants/add', { email: email.value.trim() }); message.textContent = result.message; const addedEmail = email.value.trim(); email.value = ''; filters.fill(''); filterInputs.forEach(input => input.value = ''); tab = 'mine'; await load(addedEmail); }
      catch (error) { showError(error); } finally { add.disabled = false; }
    };
    const scroll = make('div', '', 'participants-table-scroll'), table = make('table', '', 'participants-table'); table.id = 'participants-grid';
    const head = make('thead'), filterRow = make('tr'), headerRow = make('tr');
    const labels = ['Пошта', 'Ім’я та прізвище', 'Прийнято', 'Лист надіслано', 'Надіслати лист', 'Прибрати з моїх'];
    const filterInputs = labels.map((label, index) => {
      const cell = make('th'), input = make('input'); input.type = 'search'; input.placeholder = index < 2 ? 'Фільтр…' : 'Так / ні';
      input.setAttribute('aria-label', 'Фільтр: ' + label);
      input.oninput = () => { filters[index] = input.value.trim().toLocaleLowerCase('uk'); draw(); };
      cell.append(input); filterRow.append(cell); headerRow.append(make('th', label)); return input;
    });
    head.append(filterRow, headerRow); const body = make('tbody'); table.append(head, body); scroll.append(table);
    const detail = make('section', '', 'participant-detail'); detail.setAttribute('aria-label', 'Інформація про учасника'); detail.setAttribute('aria-live', 'polite');
    content.replaceChildren(tabs, addForm, scroll, detail);
    const showError = error => { message.textContent = error.message; };
    async function perform(button, action) { button.disabled = true; try { await action(); } catch (error) { showError(error); } finally { button.disabled = false; } }
    function canSend(row) { return row.allow !== false && (!row.sentAt || Date.parse(row.sentAt) < Date.now() - 60000); }
    async function select(row, focus = false) {
      selected = row.key; const version = ++detailVersion; draw();
      detail.replaceChildren(make('h2', row.name || 'Інформація про учасника'), make('p', row.email));
      if (!row.id) { detail.append(make('p', 'Учасник ще не прийняв запрошення. Після прийняття тут з’явиться інформація профілю.', 'account-hint')); }
      else {
        try {
          const data = await api('admin/participants/' + row.id + '/profile'); if (version !== detailVersion) return;
          const p = data.profile, list = make('dl', '', 'participant-detail-grid');
          const activityOptions = document.getElementById('activity').options;
          const activity = Array.from(activityOptions).find(option => option.value === p.activity)?.text || p.activity;
          const translations = { female: 'Жіноча', male: 'Чоловіча', other: 'Інша', undisclosed: 'Не бажає вказувати', beginner: 'Початковий', intermediate: 'Середній', advanced: 'Високий', rarely: 'Рідко', weekly: 'Щотижня', daily: 'Щодня' };
          for (const [label, value] of [['Ім’я', data.firstName || data.name], ['Прізвище', data.lastName], ['Вік', p.age], ['Сфера діяльності', activity + (p.activityOther ? ' · ' + p.activityOther : '')], ['Стать', translations[p.gender]], ['Досвід роботи з комп’ютером', translations[p.computerExperience]], ['Використання вебзастосунків', translations[p.webFrequency]], ['Видимість', p.isPublic ? 'Публічний' : 'Приватний'], ...(p.isPublic ? [['Запрошення до експериментів', p.allowExperimentInvitations ? 'Так' : 'Ні']] : [])]) {
            list.append(make('dt', label), make('dd', value ? String(value) : 'Не заповнено'));
          }
          detail.append(list);
        } catch (error) { if (version === detailVersion) detail.append(make('p', error.message)); }
      }
      if (focus) { const rowElement = Array.from(body.children).find(element => element.dataset.key === row.key); rowElement?.focus(); rowElement?.scrollIntoView({ block: 'nearest' }); }
    }
    function draw() {
      body.replaceChildren();
      const visible = rows.filter(row => [row.email, row.name, row.accepted ? 'так' : 'ні', row.sent ? 'так' : 'ні', canSend(row) ? 'так' : 'ні', row.mine || row.invitationId ? 'так' : 'ні'].every((value, index) => String(value || '').toLocaleLowerCase('uk').includes(filters[index])));
      if (!visible.length) { const cell = make('td', rows.length ? 'За цими фільтрами учасників не знайдено.' : tab === 'mine' ? 'Додайте пошту першого учасника.' : 'Публічних учасників поки немає.'); cell.colSpan = 6; const tr = make('tr'); tr.append(cell); body.append(tr); }
      for (const row of visible) {
        const tr = make('tr', '', selected === row.key ? 'selected' : ''); tr.dataset.key = row.key; tr.tabIndex = 0; tr.setAttribute('aria-label', row.email);
        tr.onclick = () => select(row); tr.onkeydown = event => { if (event.target !== tr) return; if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); select(row); } };
        tr.append(make('td', row.email), make('td', row.name || '—'));
        for (const value of [row.accepted, row.sent]) { const cell = make('td', value ? '✓' : '—', 'participant-check'); cell.setAttribute('aria-label', value ? 'Так' : 'Ні'); tr.append(cell); }
        const sendCell = make('td');
        const send = iconButton('mail', 'Надіслати запрошення на ' + row.email, button => perform(button, async () => {
          if (!window.confirm('Надіслати запрошення на ' + row.email + '?')) return;
          const result = await api(row.invitationId ? 'admin/participants/' + row.invitationId + '/resend' : 'admin/participants/invite', row.invitationId ? {} : { email: row.email });
          message.textContent = result.deliveryStatus === 'Failed' ? 'Лист не вдалося надіслати. Спробуйте ще раз через хвилину.' : result.message;
          await load(row.email);
        }));
        send.disabled = !canSend(row); if (row.allow === false) send.title = 'Учасник не погодився отримувати запрошення'; else if (!canSend(row)) send.title = 'Повторне надсилання доступне через хвилину';
        sendCell.append(send); tr.append(sendCell);
        const removeCell = make('td');
        if (row.mine || row.invitationId) removeCell.append(iconButton('trash', 'Прибрати ' + row.email + ' з моїх учасників', button => perform(button, async () => {
          if (!window.confirm('Прибрати ' + row.email + ' з вашого списку? Акаунт учасника буде збережено.')) return;
          const result = await api('admin/participants/' + (row.mine ? row.id + '/remove' : row.invitationId + '/cancel'), {}); message.textContent = result.message; selected = null; await load();
        })));
        else { const addButton = iconButton('add', 'Додати ' + row.email + ' до моїх учасників', button => perform(button, async () => { const result = await api('admin/participants/add', { email: row.email }); message.textContent = result.message; tab = 'mine'; await load(row.email); })); addButton.disabled = row.allow === false; removeCell.append(addButton); }
        tr.append(removeCell); body.append(tr);
      }
    }
    async function load(focusEmail) {
      const version = ++loadVersion;
      mine.setAttribute('aria-selected', String(tab === 'mine')); all.setAttribute('aria-selected', String(tab === 'all')); addForm.hidden = tab !== 'mine';
      const own = await api('admin/participants'); let catalog = null; if (tab === 'all') catalog = await api('admin/participants/all'); if (version !== loadVersion) return;
      const invited = new Map(); for (const invitation of own.invitations) if (!invited.has(invitation.email.toLowerCase())) invited.set(invitation.email.toLowerCase(), invitation);
      const ownMap = new Map(own.participants.map(p => [p.email.toLowerCase(), p]));
      rows = (catalog ? catalog.participants : own.participants).map(p => {
        const invitation = invited.get(p.email.toLowerCase()), ownParticipant = ownMap.get(p.email.toLowerCase());
        return { key: p.id, id: p.id, email: p.email, name: p.name, mine: !!ownParticipant, accepted: !!ownParticipant, sent: !!ownParticipant?.sent || invitation?.deliveryStatus === 'Sent', sentAt: invitation?.sentAt, invitationId: invitation?.id, allow: !catalog || !!ownParticipant || p.allowExperimentInvitations };
      });
      if (!catalog) for (const invitation of invited.values()) if (!ownMap.has(invitation.email.toLowerCase())) rows.push({ key: invitation.id, email: invitation.email, name: '', invitationId: invitation.id, accepted: false, sent: invitation.deliveryStatus === 'Sent', sentAt: invitation.sentAt });
      draw(); const choice = focusEmail ? rows.find(row => row.email.toLowerCase() === focusEmail.toLowerCase()) : rows.find(row => row.key === selected);
      if (choice) await select(choice, !!focusEmail); else { ++detailVersion; detail.replaceChildren(make('h2', 'Інформація про учасника'), make('p', 'Виберіть учасника у таблиці, щоб переглянути його профіль.', 'account-hint')); }
    }
    await load();
  };
})();
