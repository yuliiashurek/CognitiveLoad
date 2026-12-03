(() =>
{
	'use strict';
	const $ = id => document.getElementById(id), api = window.accountRequest;
	const make = (tag, text = '') =>
	{
		const e = document.createElement(tag);
		e.textContent = text;
		return e;
	};
	let items = [], tab = 'mine';
	function draw()
	{
		$('experiments-mine').setAttribute('aria-selected', String(tab === 'mine'));
		$('experiments-all').setAttribute('aria-selected', String(tab === 'all'));
		const body = $('participant-experiments');
		body.replaceChildren();
		const visible = items.filter(item => tab === 'mine' ? item.mine : item.isPublic && item.status === 2);
		if (!visible.length)
		{
			const row = make('tr'), cell = make('td',
				tab === 'mine' ? 'Ви ще не приєдналися до експериментів.' : 'Відкритих експериментів поки немає.');
			cell.colSpan = 4;
			row.append(cell);
			body.append(row);
		}
		for (const item of visible)
		{
			const row = make('tr');
			row.append(make('td', item.title), make('td', item.selfEnrolled ? 'Самостійна участь' : item.invitedBy || '-'), make('td', item.completed ? '✓ Так' : 'Ні'));
			const cell = make('td'), button = make('button',
				item.completed ? 'Пройти ще раз' : 'Перейти до експерименту');
			button.type = 'button';
			button.disabled = item.status !== 2 || item.completed && !item.allowRepeatParticipation;
			if (button.disabled)
			{
				button.title = item.status !== 2 ? 'Експеримент закрито' : 'Повторне проходження вимкнене';
			}
			button.onclick = async () =>
			{
				button.disabled = true;
				try
				{
					const grant = await api('account/experiments/' + item.id + '/enter', {});
					sessionStorage.removeItem('cognitive-load.session-credential');
					sessionStorage.removeItem('cognitive-load.bootstrap-token');
					location.assign('/join#access=' + encodeURIComponent(grant.accessToken));
				}
				catch (error)
				{
					$('participant-dashboard-message').textContent = error.message;
					button.disabled = false;
				}
			};
			cell.append(button);
			row.append(cell);
			body.append(row);
		}
	}
	async function load()
	{
		const me = await api('account/me');
		if (!me.profile || !me.lastName)
		{
			location.replace('/Account?screen=profile');
			return;
		}
		items = await api('account/experiments');
		draw();
		const recent = $('participant-recent-experiments');
		recent.replaceChildren();
		items.filter(x => x.mine).slice(0, 8).forEach(item =>
		{
			const a = make('a', item.title);
			a.href = '/';
			recent.append(a);
		});
		const invitations = await api('account/invitations'), section = $('participant-invitations');
		section.replaceChildren();
		if (invitations.length)
		{
			section.append(make('h2', 'Запрошення'));
		}
		for (const invitation of invitations)
		{
			const card = make('article');
			card.className = 'participant-invitation';
			card.append(make('p',
				invitation.invitedBy + ' запрошує ' + (invitation.experiment ? 'до експерименту «' + invitation.experiment + '».' : 'до свого списку учасників.')));
			for (const [label, action] of [['Прийняти', 'accept'], ['Відхилити', 'decline']])
			{
				const button = make('button', label);
				button.type = 'button';
				button.onclick = async () =>
				{
					button.disabled = true;
					try
					{
						const result = await api('account/invitations/' + invitation.id + '/' + action, {});
						$('participant-dashboard-message').textContent = result.message;
						await load();
					}
					catch (error)
					{
						$('participant-dashboard-message').textContent = error.message;
						button.disabled = false;
					}
				};
				card.append(button);
			}
			section.append(card);
		}
	}
	$('experiments-mine').onclick = () =>
	{
		tab = 'mine';
		draw();
	};
	$('experiments-all').onclick = () =>
	{
		tab = 'all';
		draw();
	};
	load().catch(error => $('participant-dashboard-message').textContent = error.message);
})();
