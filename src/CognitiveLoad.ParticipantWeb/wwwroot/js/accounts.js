(() =>
{
	'use strict';
	const $ = id => document.getElementById(id);
	const params = new URLSearchParams(location.search);
	let screen = params.get('screen') || 'login', me = null, invitation = null, destinations, mandatoryProfile = false, leaveCurrentAccount = false;
	const appMode = document.querySelector('.account-panel').dataset.appMode;
	const setupParticipant = params.get('setup') === 'participant';
	const form = $('account-form'), message = $('account-message'), content = $('account-content');
	const titles = {
		login: 'Вхід',
		register: 'Реєстрація',
		complete: 'Підтвердження пошти та встановлення пароля',
		forgot: 'Відновлення пароля',
		reset: 'Новий пароль',
		profile: 'Мій профіль',
		password: 'Безпека',
		add: 'Додати профіль',
		mode: 'Вибір режиму',
		logout: 'Вихід',
		participants: 'Мої учасники',
		invite: 'Запросити учасника',
		invitation: 'Прийняття запрошення'
	};
	async function api(path, body)
	{
		const options = {
			credentials: 'same-origin',
			headers: {}
		};
		if (body)
		{
			const csrf = await fetch('/account-api/csrf', { credentials: 'same-origin' }).then(r => r.json());
			options.method = 'POST';
			options.headers = {
				'Content-Type': 'application/json',
				'X-CSRF-TOKEN': csrf.token
			};
			options.body = JSON.stringify(body);
		}
		const r = await fetch('/account-api/' + path, options);
		let data;
		try
		{
			data = await r.json();
		}
		catch
		{
			data = {};
		}
		if (!r.ok)
		{
			throw new Error(
				data.message || data.detail || (r.status === 401 ? 'Увійдіть, щоб продовжити.' : r.status === 429 ? 'Забагато запитів. Зачекайте хвилину.' : 'Не вдалося виконати дію. Спробуйте ще раз.'));
		}
		return data;
	}
	function field(id, visible)
	{
		if (!$(id))
		{
			return;
		}
		$(id).hidden = !visible;
		$(id).querySelectorAll('input,select').forEach(e => e.disabled = !visible);
	}
	function node(tag, text)
	{
		const e = document.createElement(tag);
		e.textContent = text;
		return e;
	}
	function link(text, url)
	{
		const e = node('a', text);
		e.href = url;
		content.append(e, document.createElement('br'));
	}
	function button(text, action)
	{
		const e = node('button', text);
		e.type = 'button';
		e.onclick = async () =>
		{
			e.disabled = true;
			try
			{
				await action();
			}
			catch (err)
			{
				message.textContent = err.message;
			}
			finally
			{
				e.disabled = false;
			}
		};
		content.append(e);
		return e;
	}
	function characteristics()
	{
		const show = ((screen === 'register' || screen === 'add') && $('role').value === 'Participant') || (screen === 'profile' && appMode === 'Participant');
		field('participant-fields', show);
		field('invitation-consent-field', show && $('visibility').value === 'public');
		if ($('visibility').value !== 'public')
		{
			$('allowExperimentInvitations').checked = false;
		}
		field('other-field', show && $('activity').value === 'other');
		$('activityOther').required = show && $('activity').value === 'other';
	}
	function fillProfile(profile)
	{
		if (!profile)
		{
			return;
		}
		for (const key of ['age', 'activity', 'activityOther', 'gender', 'computerExperience', 'webFrequency'])
			$(key).value = profile[key] ?? '';
		$('visibility').value = profile.isPublic ? 'public' : 'private';
		$('allowExperimentInvitations').checked = !!profile.allowExperimentInvitations;
	}
	function payload()
	{
		return {
			email: $('email').value,
			firstName: $('firstName').value,
			lastName: $('lastName').value,
			role: setupParticipant ? 'Participant' : $('role').value,
			password: $('password').value,
			currentPassword: $('currentPassword')?.value,
			id: params.get('id') || '00000000-0000-0000-0000-000000000000',
			token: params.get('token'),
			experimentId: $('experiment').value || null,
			profile: {
				age: Number($('age').value),
				activity: $('activity').value,
				activityOther: $('activityOther').value || null,
				gender: $('gender').value || null,
				computerExperience: $('computerExperience').value || null,
				webFrequency: $('webFrequency').value || null,
				isPublic: $('visibility').value === 'public',
				allowExperimentInvitations: $('visibility').value === 'public' && $('allowExperimentInvitations').checked
			}
		};
	}
	function returnTarget()
	{
		const value = params.get('ReturnUrl');
		return value && value.startsWith('/') && !value.startsWith('//') && !value.includes('\\') ? value : null;
	}
	async function goMode(role, profile = false)
	{
		await api('account/mode', { role });
		location.assign(
			(role === 'Administrator' ? destinations.administrator : destinations.participant) + (profile ? '/Account?screen=profile' : ''));
	}
	async function init()
	{
		message.textContent = 'Завантаження…';
		destinations = await api('account/destinations');
		try
		{
			me = await api('account/me');
		}
		catch
		{
		}
		mandatoryProfile = !!me?.requiresProfileCompletion;
		if (me)
		{
			$('account-navigation').replaceChildren();
			$('account-navigation').hidden = true;
		}
		const options = await api('account/activities');
		$('activity').append(new Option('Оберіть сферу', ''));
		Object.entries(options).forEach(([code, label]) => $('activity').append(new Option(label, code)));
		if (['profile', 'password', 'add', 'mode', 'participants', 'invite', 'logout'].includes(screen) && !me)
		{
			location.replace('/Account?screen=login&ReturnUrl=' + encodeURIComponent(location.pathname + location.search));
			return;
		}
		if (mandatoryProfile && (appMode !== 'Participant' || !['profile', 'logout', 'login'].includes(screen)))
		{
			location.replace(destinations.participant + '/Account?screen=profile');
			return;
		}
		$('account-title').textContent = titles[screen] || 'Акаунт';
		document.title = $('account-title').textContent + ' · CognitiveLoad';
		if (screen === 'complete' || screen === 'reset')
		{
			const context = await api('account/link?screen=' + screen + '&id=' + encodeURIComponent(params.get('id') || '') + '&token=' + encodeURIComponent(params.get('token') || ''));
			if (new URL(context.destination).origin !== location.origin)
			{
				location.replace(context.destination + '/Account' + location.search);
				return;
			}
			$('account-context').textContent = context.role === 'Administrator' ? 'Профіль адміністратора' : 'Профіль учасника';
		}
		if (screen === 'add' && (!params.get('role') || params.get('role') === 'Participant') && me.roles.includes(
			'Administrator') && !me.roles.includes('Participant'))
		{
			location.replace(destinations.participant + '/Account?screen=profile&setup=participant');
			return;
		}
		if (screen === 'mode' && params.get('role') && me.roles.includes(params.get('role')))
		{
			await goMode(params.get('role'));
			return;
		}
		if (screen === 'mode')
		{
			$('account-context').textContent = 'Поточний режим ' + (me.lastMode === 'Administrator' ? 'Адміністратор' : me.lastMode === 'Participant' ? 'Учасник' : 'ще не вибрано');
			me.roles.forEach(role => button(role === 'Administrator' ? 'Адміністратор' : 'Учасник', () => goMode(role)));
			if (me.roles.length < 2)
			{
				link('Додати другий профіль', '/Account?screen=add');
			}
			message.textContent = '';
			return;
		}
		if (screen === 'participants')
		{
			if (!me.roles.includes('Administrator'))
			{
				throw new Error('Потрібен профіль адміністратора.');
			}
			document.querySelector('.account-panel').classList.add('participants-page');
			$('account-title').textContent = 'Учасники';
			$('account-navigation').hidden = true;
			await window.renderParticipants({
				api,
				content,
				message
			});
			message.textContent = '';
			return;
		}
		if (screen === 'logout')
		{
			button('Вийти з акаунта', async () =>
			{
				await api('account/logout', {});
				location.assign('/Account?screen=login');
			});
			message.textContent = '';
			return;
		}
		if (screen === 'invitation')
		{
			invitation = await api('invitations/' + params.get('id') + '?token=' + encodeURIComponent(params.get('token') || ''));
			document.querySelector('.account-panel').classList.add('invitation-page');
			$('account-title').textContent = 'Створіть свій пароль';
			$('account-context').textContent = invitation.invitedBy + ' запрошує вас' + (invitation.experiment ? ' до експерименту «' + invitation.experiment + '».' : ' приєднатися до досліджень у CognitiveLoad.');
			if (invitation.status === 'Accepted')
			{
				message.textContent = 'Запрошення вже прийняте. Увійдіть із поштою ' + invitation.email + '.';
				link('Перейти до входу', '/Account?screen=login&email=' + encodeURIComponent(invitation.email));
				return;
			}
			if (invitation.accountExists && (!me || me.email.toUpperCase() !== invitation.email.toUpperCase()))
			{
				message.textContent = 'Увійдіть із поштою ' + invitation.email + '.';
				link('Увійти потрібним акаунтом', '/Account?screen=login&email=' + encodeURIComponent(invitation.email.toLowerCase()) + '&ReturnUrl=' + encodeURIComponent(
						location.pathname + location.search));
				if (me)
				{
					link('Вийти', '/Account?screen=logout');
				}
				return;
			}
			if (!invitation.accountExists && me)
			{
				leaveCurrentAccount = true;
				me = null;
			}
		}
		form.hidden = false;
		field('role-field', ['register', 'add'].includes(screen));
		field('email-field', ['register', 'login', 'forgot', 'profile', 'invite'].includes(screen));
		field('name-field', ['register', 'profile'].includes(screen));
		field('current-field', screen === 'password');
		field('password-field',
			['login', 'complete', 'reset', 'password'].includes(screen) || (screen === 'invitation' && !me));
		field('confirm-field', ['complete', 'reset', 'password'].includes(screen) || (screen === 'invitation' && !me));
		field('experiment-field', screen === 'invite');
		if (me)
		{
			$('email').value = me.email;
			$('firstName').value = me.firstName || (mandatoryProfile ? '' : me.name);
			$('lastName').value = me.lastName || '';
			fillProfile(me.profile);
		}
		$('email').readOnly = ['profile', 'invitation'].includes(screen);
		if (invitation)
		{
			$('email').value = invitation.email;
			const badge = node('div', invitation.email.toLowerCase());
			badge.className = 'invitation-email';
			content.append(badge);
			const hint = node('p',
				'Ця пошта вже прив’язана до запрошення. Придумайте пароль - змінювати адресу не потрібно.');
			hint.className = 'account-hint';
			content.append(hint);
		}
		if (screen === 'add')
		{
			$('role').value = me.roles.includes('Administrator') ? 'Participant' : 'Administrator';
			$('role').querySelectorAll('option').forEach(o => o.disabled = me.roles.includes(o.value));
		}
		if (screen === 'profile')
		{
			const required = setupParticipant || mandatoryProfile;
			document.querySelector('.account-panel').classList.toggle('onboarding-profile', required);
			$('account-title').textContent = required ? 'Знайомімося ближче' : 'Мій профіль';
			$('account-context').textContent = required ? 'Заповніть основні дані - після цього відкриється ваш кабінет і запрошені експерименти.' : 'Особисті дані, приватність та безпека вашого акаунта';
			window.renderProfileActions({
				api,
				content,
				message,
				me,
				setup: required
			});
			if (required)
			{
				const steps = node('div', '01  Доступ до акаунта  →  02  Ваш профіль');
				steps.className = 'onboarding-steps';
				content.append(steps);
				const exit = node('a', 'Вийти з акаунта');
				exit.href = '/Account?screen=logout';
				exit.className = 'onboarding-exit';
				content.append(exit);
			}
		}
		if (screen === 'invite')
		{
			const experiments = await api('admin/experiments');
			experiments.filter(e => e.status === 2 || e.status === 'Published').forEach(e => $('experiment').append(new Option(e.title, e.id)));
		}
		$('password').autocomplete = screen === 'login' ? 'current-password' : 'new-password';
		if (screen === 'login')
		{
			if (params.get('email'))
			{
				$('email').value = params.get('email');
			}
			$('password').removeAttribute('minlength');
			$('password-requirements').hidden = true;
			$('account-title').textContent = document.querySelector('.account-panel').dataset.appMode === 'Administrator' ? 'Вхід адміністратора' : 'Вхід учасника';
		}
		if (screen === 'register')
		{
			$('role').value = document.querySelector('.account-panel').dataset.appMode;
		}
		characteristics();
		message.textContent = '';
		$('submit-account').textContent = {
			register: 'Надіслати посилання для реєстрації',
			invitation: 'Створити пароль',
			profile: 'Зберегти профіль',
			invite: 'Надіслати запрошення',
			login: 'Увійти'
		}[screen] || 'Продовжити';
		if (screen === 'profile' && (setupParticipant || mandatoryProfile))
		{
			$('submit-account').textContent = 'Зберегти й відкрити кабінет';
		}
	}
	$('role').addEventListener('change', characteristics);
	$('activity').addEventListener('change', characteristics);
	$('visibility').addEventListener('change', characteristics);
	document.querySelectorAll('.password-eye').forEach(button => button.addEventListener('click', () =>
	{
		const input = $(button.getAttribute('aria-controls')), show = input.type === 'password';
		input.type = show ? 'text' : 'password';
		button.setAttribute('aria-pressed', String(show));
		button.setAttribute('aria-label', show ? 'Приховати пароль' : 'Показати пароль');
	}));
	form.onsubmit = async e =>
	{
		e.preventDefault();
		if ($('confirm') && !$('confirm').disabled && $('password').value !== $('confirm').value)
		{
			message.textContent = 'Паролі не збігаються.';
			return;
		}
		const b = $('submit-account');
		b.disabled = true;
		message.textContent = 'Виконуємо…';
		try
		{
			const route = screen === 'profile' && setupParticipant && !me.roles.includes('Participant') ? 'account/role' : screen === 'add' ? 'account/role' : screen === 'invite' ? 'admin/participants/invite' : screen === 'invitation' ? 'invitations/' + params.get(
				'id') + '/accept' : 'account/' + screen;
			if (screen === 'invitation' && leaveCurrentAccount)
			{
				await api('account/logout', {});
				leaveCurrentAccount = false;
			}
			const input = payload();
			if (screen === 'invitation')
			{
				delete input.profile;
				delete input.firstName;
				delete input.lastName;
			}
			const result = await api(route, input);
			if (screen === 'profile' && setupParticipant)
			{
				await api('account/profile', input);
				await goMode('Participant', true);
				return;
			}
			message.textContent = result.message;
			if (screen === 'profile' && mandatoryProfile)
			{
				await goMode('Participant');
				return;
			}
			if (screen === 'login')
			{
				me = await api('account/me');
				if (me.requiresProfileCompletion)
				{
					location.assign(destinations.participant + '/Account?screen=profile');
					return;
				}
				const target = returnTarget();
				if (target)
				{
					location.assign(target);
					return;
				}
				me = await api('account/me');
				if (me.lastMode && me.roles.includes(me.lastMode))
				{
					await goMode(me.lastMode);
				}
				else if (me.roles.length === 1)
				{
					await goMode(me.roles[0]);
				}
				else
				{
					location.assign('/Account?screen=mode');
				}
			}
			else if (screen === 'add')
			{
				location.assign('/Account?screen=mode');
			}
			else if (screen === 'invitation')
			{
				form.hidden = true;
				content.replaceChildren();
				$('account-title').textContent = 'Пароль створено';
				$('account-context').textContent = 'Ваш акаунт готовий. Увійдіть із поштою ' + invitation.email.toLowerCase() + ' і заповніть профіль.';
				link('Увійти', '/Account?screen=login&email=' + encodeURIComponent(invitation.email));
				content.querySelector('a').className = 'account-primary-link';
				$('account-navigation').hidden = true;
			}
			else if (['register', 'forgot', 'complete', 'reset', 'invite'].includes(screen))
			{
				form.hidden = true;
				link(screen === 'register' ? 'Надіслати лист повторно' : 'Увійти',
					screen === 'register' ? '/Account?screen=register' : '/Account?screen=login');
				if (screen === 'register')
				{
					$('account-title').textContent = 'Перевірте пошту';
				}
			}
		}
		catch (error)
		{
			message.textContent = error.message;
		}
		finally
		{
			b.disabled = false;
		}
	};
	init().catch(error =>
	{
		message.textContent = error.message;
		form.hidden = true;
		if (screen === 'invitation' || screen === 'complete' || screen === 'reset')
		{
			link('Запросити нове посилання', '/Account?screen=' + (screen === 'reset' ? 'forgot' : 'register'));
		}
	});
})();
