(() =>
{
	const root = document.querySelector('#experiment-audience');
	if (!root)
	{
		return;
	}
	const $ = id => document.getElementById(id), id = root.dataset.experimentId, base = 'admin/experiments/' + id;
	let confirmed = null;
	async function api(path, body)
	{
		const options = {
			credentials: 'same-origin',
			headers: {}
		};
		if (body)
		{
			const csrf = await fetch('/account-api/csrf').then(r => r.json());
			options.method = 'POST';
			options.headers = {
				'Content-Type': 'application/json',
				'X-CSRF-TOKEN': csrf.token
			};
			options.body = JSON.stringify(body);
		}
		const r = await fetch('/account-api/' + path, options), data = await r.json().catch(() => ({}));
		if (!r.ok)
		{
			throw Error(data.message || data.detail || 'Не вдалося виконати дію.');
		}
		return data;
	}
	function showError(e)
	{
		$('audience-message').textContent = e.message;
	}
	function visibility()
	{
		$('audience-filters').hidden = !document.querySelector('[name=visibility][value=public]').checked;
	}
	async function rows()
	{
		const data = await api(base + '/participants');
		$('audience-rows').replaceChildren();
		if (!data.length)
		{
			const row = $('audience-rows').insertRow(), cell = row.insertCell();
			cell.colSpan = 6;
			cell.textContent = 'Учасників ще не призначено. Запросіть їх до тестування.';
			return;
		}
		for (const item of data)
		{
			const row = $('audience-rows').insertRow();
			for (const value of [item.name || 'Профіль ще не заповнено', item.email.toLowerCase(), item.status, item.sentAt ? new Date(
				item.sentAt).toLocaleString('uk-UA') : '-', item.completedAt ? new Date(item.completedAt).toLocaleString(
					'uk-UA') : '-', item.delivery === 'Sent' ? 'Надіслано' : item.delivery === 'Failed' ? 'Не надіслано' : 'Очікує'])
				row.insertCell().textContent = value;
		}
	}
	async function init()
	{
		const [settings, activities, people] = await Promise.all(
			[api(base + '/audience'), api('account/activities'), api('admin/participants')]);
		$('audience-title').textContent = settings.title;
		document.querySelector('[name=visibility][value=' + (settings.isPublic ? 'public' : 'private') + ']').checked = true;
		for (const [key, label] of Object.entries(activities))
			$('Activity').append(new Option(label, key));
		for (const key of ['MinimumAge', 'MaximumAge', 'Gender', 'Activity', 'ComputerExperience', 'WebFrequency'])
			$(key).value = settings.filters?.[key[0].toLowerCase() + key.slice(1)] ?? '';
		visibility();
		for (const person of people.participants)
			$('invite-people').append(new Option((person.name ? person.name + ' · ' : '') + person.email.toLowerCase(), person.email));
		await rows();
	}
	async function loadGroups()
	{
		const [groups, assigned] = await Promise.all([api('admin/participant-groups'), api(base + '/groups')]);
		const options = $('experiment-group-options'); options.replaceChildren();
		for (const group of groups)
		{
			const label = document.createElement('label'), checkbox = document.createElement('input');
			checkbox.type = 'checkbox'; checkbox.value = group.id; checkbox.checked = assigned.groupIds.includes(group.id);
			label.style.cssText = 'display:flex;gap:9px;align-items:center;padding:8px 0';
			label.append(checkbox, document.createTextNode(`${group.name} · ${group.participantIds.length} учасників`));
			options.append(label);
		}
		if (!groups.length) options.textContent = 'Груп ще немає. Створіть їх у розділі «Учасники» → «Групи».';
	}
	$('experiment-groups-form').onsubmit = async event =>
	{
		event.preventDefault(); const button = event.submitter; button.disabled = true;
		try
		{
			const groupIds = [...$('experiment-group-options').querySelectorAll('input:checked')].map(x => x.value);
			const result = await api(base + '/groups', { groupIds }); $('audience-message').textContent = result.message;
			await rows();
		}
		catch (error) { showError(error); }
		finally { button.disabled = false; }
	};
	void loadGroups().catch(showError);
	document.querySelectorAll('[name=visibility]').forEach(e => e.onchange = visibility);
	$('audience-form').onsubmit = async e =>
	{
		e.preventDefault();
		const b = e.submitter;
		b.disabled = true;
		try
		{
			const filters = {};
			for (const key of ['MinimumAge', 'MaximumAge', 'Gender', 'Activity', 'ComputerExperience', 'WebFrequency'])
				filters[key] = $(key).value ? (key.endsWith('Age') ? Number($(key).value) : $(key).value) : null;
			const r = await api(base + '/audience', {
				isPublic: !$('audience-filters').hidden,
				filters
			});
			$('audience-message').textContent = r.message;
		}
		catch (e)
		{
			showError(e);
		}
		finally
		{
			b.disabled = false;
		}
	};
	$('refresh-participants').onclick = () => rows().catch(showError);
	const dialog = $('experiment-invite-dialog');
	$('invite-experiment').onclick = () =>
	{
		confirmed = null;
		$('send-experiment-invites').textContent = 'Перевірити адресатів';
		$('invite-errors').textContent = '';
		dialog.showModal();
	};
	for (const name of ['close-invite', 'cancel-invite'])
		$(name).onclick = () => dialog.close();
	$('experiment-invite-form').onsubmit = async e =>
	{
		e.preventDefault();
		const emails = [...new Set([...$('invite-people').selectedOptions].map(o => o.value.toLowerCase()).concat($('invite-emails').value.split(/[;,\s]+/).filter(Boolean).map(x => x.toLowerCase())))];
		if (!emails.length || emails.some(x => ! /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(x)))
		{
			$('invite-errors').textContent = 'Оберіть учасників або введіть коректні адреси.';
			return;
		}
		const signature = JSON.stringify(emails);
		if (confirmed !== signature)
		{
			confirmed = signature;
			$('invite-summary').textContent = 'Надіслати лист і призначити тестування ' + emails.length + ' адресатам ' + emails.join(
				', ') + '?';
			$('send-experiment-invites').textContent = 'Так, надіслати запрошення';
			return;
		}
		const button = e.submitter;
		button.disabled = true;
		const failed = [];
		let sent = 0;
		try
		{
			for (const email of emails)
			{
				try
				{
					const r = await api('admin/participants/invite', {
						email,
						experimentId: id
					});
					if (r.deliveryStatus !== 'Sent')
					{
						throw Error('Лист не надіслано');
					}
					sent++;
				}
				catch (error)
				{
					failed.push(email + ' ' + error.message);
				}
			}
			await rows();
			$('audience-message').textContent = 'Надіслано запрошень ' + sent + '.';
			if (failed.length)
			{
				$('invite-errors').textContent = failed.join(' · ');
				confirmed = null;
				button.textContent = 'Перевірити адресатів';
			}
			else
			{
				dialog.close();
			}
		}
		finally
		{
			button.disabled = false;
		}
	};
	init().catch(showError);
})();
