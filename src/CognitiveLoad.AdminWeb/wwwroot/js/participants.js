(() =>
{
	'use strict';
	const make = (tag, text = '', cls = '') =>
	{
		const element = document.createElement(tag);
		element.textContent = text;
		element.className = cls;
		return element;
	};
	const icons = {
		mail: '<path d="M3 5h18v14H3z"/><path d="m3 5 9 7 9-7"/>',
		trash: '<path d="M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7M14 10v7"/>',
		add: '<path d="M12 5v14M5 12h14"/>'
	};
	function iconButton(type, label, action)
	{
		const button = make('button', '', 'participant-action' + (type === 'trash' ? ' danger' : ''));
		button.type = 'button';
		button.title = label;
		button.setAttribute('aria-label', label);
		button.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">' + icons[type] + '</svg>';
		button.onclick = event =>
		{
			event.stopPropagation();
			action(button);
		};
		return button;
	}
	window.renderParticipants = async ({ api, content, message }) =>
	{
		let tab = 'mine', rows = [], selected = null, loadVersion = 0, detailVersion = 0;
		const filters = ['', '', '', '', '', ''];
		const tabs = make('div', '', 'participants-tabs');
		tabs.setAttribute('role', 'tablist');
		const mine = make('button', 'Мої учасники'), all = make('button', 'Усі учасники'), groups = make('button', 'Групи');
		for (const [button, target] of [[mine, 'mine'], [all, 'all'], [groups, 'groups']])
		{
			button.type = 'button';
			button.setAttribute('role', 'tab');
			button.setAttribute('aria-controls', 'participants-grid');
			button.onclick = () =>
			{
				tab = target;
				if (target === 'groups')
				{
					++loadVersion;
					mine.setAttribute('aria-selected', 'false'); all.setAttribute('aria-selected', 'false');
					groups.setAttribute('aria-selected', 'true');
					addForm.hidden = scroll.hidden = detail.hidden = true;
					groupPanel.hidden = false;
					void renderGroups(api, groupPanel, message).catch(showError);
					return;
				}
				filters.fill('');
				filterInputs.forEach(input => input.value = '');
				selected = null;
				load().catch(showError);
			};
			tabs.append(button);
		}
		const addForm = make('form', '', 'participants-add');
		const email = make('input');
		email.type = 'email';
		email.required = true;
		email.maxLength = 256;
		email.placeholder = 'Введіть електронну пошту';
		email.setAttribute('aria-label', 'Пошта нового учасника');
		const add = make('button', '＋ Додати');
		add.type = 'submit';
		addForm.append(email, add);
		addForm.onsubmit = async event =>
		{
			event.preventDefault();
			add.disabled = true;
			try
			{
				const result = await api('admin/participants/add', { email: email.value.trim() });
				message.textContent = result.message;
				const addedEmail = email.value.trim();
				email.value = '';
				filters.fill('');
				filterInputs.forEach(input => input.value = '');
				tab = 'mine';
				await load(addedEmail);
			}
			catch (error)
			{
				showError(error);
			}
			finally
			{
				add.disabled = false;
			}
		};
		const scroll = make('div', '', 'participants-table-scroll'), table = make('table', '', 'participants-table');
		table.id = 'participants-grid';
		const head = make('thead'), filterRow = make('tr'), headerRow = make('tr');
		const labels = ['Пошта', 'Ім’я та прізвище', 'Прийнято', 'Лист надіслано', 'Надіслати лист', 'Прибрати з моїх'];
		const filterInputs = labels.map((label, index) =>
		{
			const cell = make('th'), input = make('input');
			input.type = 'search';
			input.placeholder = index < 2 ? 'Фільтр…' : 'Так / ні';
			input.setAttribute('aria-label', 'Фільтр ' + label);
			input.oninput = () =>
			{
				filters[index] = input.value.trim().toLocaleLowerCase('uk');
				draw();
			};
			cell.append(input);
			filterRow.append(cell);
			headerRow.append(make('th', label));
			return input;
		});
		head.append(filterRow, headerRow);
		const body = make('tbody');
		table.append(head, body);
		scroll.append(table);
		const detail = make('section', '', 'participant-detail');
		detail.setAttribute('aria-label', 'Інформація про учасника');
		detail.setAttribute('aria-live', 'polite');
		const groupPanel = make('section', '', 'participant-groups');
		groupPanel.hidden = true;
		content.replaceChildren(tabs, addForm, scroll, detail, groupPanel);
		const showError = error =>
		{
			message.textContent = error.message;
		};
		async function perform(button, action)
		{
			button.disabled = true;
			try
			{
				await action();
			}
			catch (error)
			{
				showError(error);
			}
			finally
			{
				button.disabled = false;
			}
		}
		function canSend(row)
		{
			return row.allow !== false && (!row.sentAt || Date.parse(row.sentAt) < Date.now() - 60000);
		}
		async function select(row, focus = false)
		{
			selected = row.key;
			const version = ++detailVersion;
			draw();
			detail.replaceChildren(make('h2', row.name || 'Інформація про учасника'), make('p', row.email));
			if (!row.id)
			{
				detail.append(make('p', 'Учасник ще не прийняв запрошення. Після прийняття тут з’явиться інформація профілю.',
						'account-hint'));
			}
			else
			{
				try
				{
					const data = await api('admin/participants/' + row.id + '/profile');
					if (version !== detailVersion)
					{
						return;
					}
					const p = data.profile, list = make('dl', '', 'participant-detail-grid');
					const activityOptions = document.getElementById('activity').options;
					const activity = Array.from(activityOptions).find(option => option.value === p.activity)?.text || p.activity;
					const translations = {
						female: 'Жіноча',
						male: 'Чоловіча',
						other: 'Інша',
						undisclosed: 'Не бажає вказувати',
						beginner: 'Початковий',
						intermediate: 'Середній',
						advanced: 'Високий',
						rarely: 'Рідко',
						weekly: 'Щотижня',
						daily: 'Щодня'
					};
					for (const [label, value] of [['Ім’я', data.firstName || data.name], ['Прізвище', data.lastName], ['Вік', p.age], ['Сфера діяльності', activity + (p.activityOther ? ' · ' + p.activityOther : '')], ['Стать', translations[p.gender]], ['Досвід роботи з комп’ютером', translations[p.computerExperience]], ['Використання вебзастосунків', translations[p.webFrequency]], ['Видимість', p.isPublic ? 'Публічний' : 'Приватний'], ...(p.isPublic ? [['Запрошення до експериментів', p.allowExperimentInvitations ? 'Так' : 'Ні']] : [])])
					{
						list.append(make('dt', label), make('dd', value ? String(value) : 'Не заповнено'));
					}
					detail.append(list);
				}
				catch (error)
				{
					if (version === detailVersion)
					{
						detail.append(make('p', error.message));
					}
				}
			}
			if (focus)
			{
				const rowElement = Array.from(body.children).find(element => element.dataset.key === row.key);
				rowElement?.focus();
				rowElement?.scrollIntoView({ block: 'nearest' });
			}
		}
		function draw()
		{
			body.replaceChildren();
			const visible = rows.filter(
				row => [row.email, row.name, row.accepted ? 'так' : 'ні', row.sent ? 'так' : 'ні', canSend(row) ? 'так' : 'ні', row.mine || row.invitationId ? 'так' : 'ні'].every(
					(value, index) => String(value || '').toLocaleLowerCase('uk').includes(filters[index])));
			if (!visible.length)
			{
				const cell = make('td',
					rows.length ? 'За цими фільтрами учасників не знайдено.' : tab === 'mine' ? 'Додайте пошту першого учасника.' : 'Публічних учасників поки немає.');
				cell.colSpan = 6;
				const tr = make('tr');
				tr.append(cell);
				body.append(tr);
			}
			for (const row of visible)
			{
				const tr = make('tr', '', selected === row.key ? 'selected' : '');
				tr.dataset.key = row.key;
				tr.tabIndex = 0;
				tr.setAttribute('aria-label', row.email);
				tr.onclick = () => select(row);
				tr.onkeydown = event =>
				{
					if (event.target !== tr)
					{
						return;
					}
					if (event.key === 'Enter' || event.key === ' ')
					{
						event.preventDefault();
						select(row);
					}
				};
				tr.append(make('td', row.email), make('td', row.name || '-'));
				for (const value of [row.accepted, row.sent])
				{
					const cell = make('td', value ? '✓' : '-', 'participant-check');
					cell.setAttribute('aria-label', value ? 'Так' : 'Ні');
					tr.append(cell);
				}
				const sendCell = make('td');
				const send = iconButton('mail', 'Надіслати запрошення на ' + row.email, button => perform(button, async () =>
				{
					if (!window.confirm('Надіслати запрошення на ' + row.email + '?'))
					{
						return;
					}
					const result = await api(
						row.invitationId ? 'admin/participants/' + row.invitationId + '/resend' : 'admin/participants/invite',
						row.invitationId ? {} : { email: row.email });
					message.textContent = result.deliveryStatus === 'Failed' ? 'Лист не вдалося надіслати. Спробуйте ще раз через хвилину.' : result.message;
					await load(row.email);
				}));
				send.disabled = !canSend(row);
				if (row.allow === false)
				{
					send.title = 'Учасник не погодився отримувати запрошення';
				}
				else if (!canSend(row))
				{
					send.title = 'Повторне надсилання доступне через хвилину';
				}
				sendCell.append(send);
				tr.append(sendCell);
				const removeCell = make('td');
				if (row.mine || row.invitationId)
				{
					removeCell.append(iconButton('trash', 'Прибрати ' + row.email + ' з моїх учасників', button => perform(button, async () =>
					{
						if (!window.confirm(
							'Прибрати ' + row.email + ' з вашого списку? Акаунт учасника буде збережено.'))
						{
							return;
						}
						const result = await api(
							'admin/participants/' + (row.mine ? row.id + '/remove' : row.invitationId + '/cancel'), {});
						message.textContent = result.message;
						selected = null;
						await load();
					})));
				}
				else
				{
					const addButton = iconButton('add', 'Додати ' + row.email + ' до моїх учасників',
						button => perform(button, async () =>
					{
						const result = await api('admin/participants/add', { email: row.email });
						message.textContent = result.message;
						tab = 'mine';
						await load(row.email);
					}));
					addButton.disabled = row.allow === false;
					removeCell.append(addButton);
				}
				tr.append(removeCell);
				body.append(tr);
			}
		}
		async function load(focusEmail)
		{
			const version = ++loadVersion;
			groupPanel.hidden = true;
			scroll.hidden = detail.hidden = false;
			groups.setAttribute('aria-selected', 'false');
			mine.setAttribute('aria-selected', String(tab === 'mine'));
			all.setAttribute('aria-selected', String(tab === 'all'));
			addForm.hidden = tab !== 'mine';
			const own = await api('admin/participants');
			let catalog = null;
			if (tab === 'all')
			{
				catalog = await api('admin/participants/all');
			}
			if (version !== loadVersion)
			{
				return;
			}
			const invited = new Map();
			for (const invitation of own.invitations)
				if (!invited.has(invitation.email.toLowerCase()))
				{
					invited.set(invitation.email.toLowerCase(), invitation);
				}
			const ownMap = new Map(own.participants.map(p => [p.email.toLowerCase(), p]));
			rows = (catalog ? catalog.participants : own.participants).map(p =>
			{
				const invitation = invited.get(p.email.toLowerCase()), ownParticipant = ownMap.get(
					p.email.toLowerCase());
				return {
					key: p.id,
					id: p.id,
					email: p.email,
					name: p.name,
					mine: !!ownParticipant,
					accepted: !!ownParticipant,
					sent: !!ownParticipant?.sent || invitation?.deliveryStatus === 'Sent',
					sentAt: invitation?.sentAt,
					invitationId: invitation?.id,
					allow: !catalog || !!ownParticipant || p.allowExperimentInvitations
				};
			});
			if (!catalog)
			{
				for (const invitation of invited.values())
					if (!ownMap.has(invitation.email.toLowerCase()))
					{
						rows.push({
							key: invitation.id,
							email: invitation.email,
							name: '',
							invitationId: invitation.id,
							accepted: false,
							sent: invitation.deliveryStatus === 'Sent',
							sentAt: invitation.sentAt
						});
					}
			}
			draw();
			const choice = focusEmail ? rows.find(row => row.email.toLowerCase() === focusEmail.toLowerCase()) : rows.find(
				row => row.key === selected);
			if (choice)
			{
				await select(choice, !!focusEmail);
			}
			else
			{
				++detailVersion;
				detail.replaceChildren(make('h2', 'Інформація про учасника'), make('p', 'Виберіть учасника у таблиці, щоб переглянути його профіль.', 'account-hint'));
			}
		}
		await load();
	};

	async function renderGroups(api, content, message)
	{
		const [groups, own] = await Promise.all([api('admin/participant-groups'), api('admin/participants')]);
		let current = null, selected = new Set(), sortKey = 'name', direction = 1;
		const header = make('div', '', 'groups-heading');
		header.append(make('h2', 'Групи учасників'));
		const create = make('button', '＋ Додати групу'); create.type = 'button'; header.append(create);
		const scroll = make('div', '', 'groups-table-scroll'), table = make('table', '', 'participants-table groups-table');
		const head = make('thead'), headerRow = make('tr'), body = make('tbody');
		const columns = [['name','Назва'],['description','Опис'],['count','Учасників']];
		for (const [key,title] of columns) {
			const th = make('th'), button = make('button', title + ' ↕'); button.type = 'button';
			button.onclick = () => { direction = sortKey === key ? -direction : 1; sortKey = key; drawTable(); };
			th.dataset.sortKey = key; th.append(button); headerRow.append(th);
		}
		headerRow.append(make('th','Дії')); head.append(headerRow); table.append(head,body); scroll.append(table);
		const dialog = make('dialog', '', 'participant-group-dialog');
		dialog.setAttribute('aria-label','Група учасників');
		const form = make('form', '', 'group-editor'), heading = make('h2', 'Нова група');
		const nameLabel = make('label', 'Назва групи'), name = make('input');
		name.required = true; name.maxLength = 120; nameLabel.append(name);
		const descriptionLabel = make('label', 'Опис'), description = make('textarea');
		description.maxLength = 1000; description.rows = 2; descriptionLabel.append(description);
		const searchLabel = make('label', 'Учасники групи'), search = make('input');
		search.type = 'search'; search.placeholder = 'Пошук за ім’ям або поштою'; searchLabel.append(search);
		const members = make('div', '', 'group-members'), count = make('p', '', 'account-hint'); count.setAttribute('aria-live', 'polite');
		const error = make('p', '', 'group-error'); error.setAttribute('role','alert');
		const actions = make('div', '', 'group-actions'), save = make('button', 'Зберегти групу'), remove = make('button', 'Видалити групу'), cancel = make('button','Скасувати');
		save.type = 'submit'; remove.type = cancel.type = 'button'; remove.className = 'danger'; cancel.className = 'secondary';
		cancel.onclick = () => dialog.close(); actions.append(remove,cancel,save);
		form.append(heading,nameLabel,descriptionLabel,searchLabel,count,members,
			make('p','Склад групи визначає доступ до призначених їй експериментів. Додати нових учасників можна у вкладці «Мої учасники».','account-hint'),error,actions);
		dialog.append(form); content.replaceChildren(header,scroll,dialog);
		function drawTable() {
			body.replaceChildren();
			for (const th of head.querySelectorAll('[data-sort-key]')) th.setAttribute('aria-sort',th.dataset.sortKey===sortKey?(direction===1?'ascending':'descending'):'none');
			const sorted = [...groups].sort((a,b) => direction * (sortKey==='count' ? a.participantIds.length-b.participantIds.length : String(a[sortKey]||'').localeCompare(String(b[sortKey]||''),'uk',{numeric:true})));
			for (const group of sorted) {
				const row = make('tr'); row.dataset.groupId = group.id;
				row.append(make('td',group.name),make('td',group.description||'-'),make('td',String(group.participantIds.length)));
				const actions = make('td'), editButton = make('button','Редагувати','group-edit-button'), deleteButton = make('button','Видалити','danger');
				editButton.type = deleteButton.type = 'button'; editButton.onclick = () => edit(group); deleteButton.onclick = () => deleteGroup(group,deleteButton);
				actions.append(editButton,deleteButton); row.append(actions); body.append(row);
			}
			if (!sorted.length) { const row = make('tr'), cell = make('td','Груп ще немає. Натисніть «Додати групу».'); cell.colSpan = 4; row.append(cell); body.append(row); }
		}
		function drawMembers() {
			members.replaceChildren(); const term = search.value.trim().toLocaleLowerCase('uk');
			for (const person of own.participants.filter(p => `${p.name} ${p.email}`.toLocaleLowerCase('uk').includes(term))) {
				const label = make('label','','group-member'), checkbox = make('input'); checkbox.type = 'checkbox'; checkbox.checked = selected.has(person.id);
				checkbox.onchange = () => { checkbox.checked ? selected.add(person.id) : selected.delete(person.id); count.textContent = `Вибрано учасників: ${selected.size}`; };
				label.append(checkbox,make('span',`${person.name||'Учасник'} · ${person.email}`)); members.append(label);
			}
			if (!members.children.length) members.append(make('p','Учасників не знайдено.'));
			count.textContent = `Вибрано учасників: ${selected.size}`;
		}
		function edit(group) {
			current = group; selected = new Set(group?.participantIds||[]); name.value = group?.name||''; description.value = group?.description||''; search.value = ''; error.textContent = '';
			heading.textContent = group?'Редагування групи':'Нова група'; remove.hidden = !group; drawMembers(); dialog.showModal(); name.focus();
		}
		async function deleteGroup(group,button) {
			if (!confirm(`Видалити групу «${group.name}»? Акаунти учасників і результати залишаться.`)) return;
			button.disabled = true;
			try { const result = await api('admin/participant-groups/'+group.id+'/remove',{}); message.textContent = result.message; dialog.close(); await renderGroups(api,content,message); }
			catch (e) { error.textContent = message.textContent = e.message; }
			finally { button.disabled = false; }
		}
		create.onclick = () => edit(null); search.oninput = drawMembers;
		form.onsubmit = async event => {
			event.preventDefault(); save.disabled = true;
			try { const result = await api('admin/participant-groups'+(current?'/'+current.id:''),{name:name.value.trim(),description:description.value.trim(),participantIds:[...selected]}); message.textContent = result.message; dialog.close(); await renderGroups(api,content,message); }
			catch (e) { error.textContent = e.message; }
			finally { save.disabled = false; }
		};
		remove.onclick = () => current && deleteGroup(current,remove);
		drawTable();
	}
})();