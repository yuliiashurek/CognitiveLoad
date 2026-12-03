(() =>
{
	'use strict';
	const make = (tag, text = '', cls = '') =>
	{
		const e = document.createElement(tag);
		e.textContent = text;
		e.className = cls;
		return e;
	};
	window.accountRequest = async (path, body) =>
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
		const response = await fetch('/account-api/' + path, options);
		let data;
		try
		{
			data = await response.json();
		}
		catch
		{
			data = {};
		}
		if (!response.ok)
		{
			throw new Error(data.message || data.detail || 'Не вдалося виконати дію.');
		}
		return data;
	};
	if (document.body.classList.contains('participant-role-shell'))
	{
		const sidebar = document.getElementById('admin-sidebar'), toggle = document.getElementById('admin-menu-toggle'), scrim = document.getElementById(
			'admin-scrim');
		function open(value)
		{
			sidebar.classList.toggle('open', value);
			scrim.hidden = !value;
			toggle.setAttribute('aria-expanded', String(value));
		}
		toggle.onclick = () => open(!sidebar.classList.contains('open'));
		scrim.onclick = () => open(false);
		document.addEventListener('keydown', event =>
		{
			if (event.key === 'Escape')
			{
				open(false);
			}
		});
	}
	window.renderProfileActions = ({ api, content, message, setup }) =>
	{
		document.querySelector('.account-panel').classList.add('profile-page');
		if (setup)
		{
			return;
		}
		const toolbar = make('div', '', 'profile-actions');
		const logout = make('button', 'Вийти', 'secondary'), remove = make('button', 'Видалити акаунт', 'danger');
		logout.type = remove.type = 'button';
		toolbar.append(logout, remove);
		content.append(toolbar);
		logout.onclick = async () =>
		{
			logout.disabled = true;
			try
			{
				await api('account/logout', {});
				location.assign('/Account?screen=login');
			}
			catch (e)
			{
				message.textContent = e.message;
				logout.disabled = false;
			}
		};
		const security = make('section', '', 'profile-security'), form = make('form');
		form.autocomplete = 'off';
		security.append(make('h2', 'Зміна пароля'));
		let fields = [];
		for (const [id, title, autocomplete] of [['security-current', 'Поточний пароль', 'current-password'], ['security-new', 'Новий пароль', 'new-password'], ['security-confirm', 'Повторіть новий пароль', 'new-password']])
		{
			const label = make('label', title);
			label.htmlFor = id;
			const wrap = make('div', '', 'password-input'), input = make('input');
			input.id = id;
			input.name = id;
			input.type = 'password';
			input.autocomplete = autocomplete;
			input.required = true;
			if (autocomplete === 'new-password')
			{
				input.minLength = 10;
			}
			const eye = make('button', '', 'password-eye');
			eye.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/><path class="eye-slash" d="m3 3 18 18"/></svg>';
			eye.type = 'button';
			eye.setAttribute('aria-controls', id);
			eye.setAttribute('aria-label', 'Показати пароль');
			eye.setAttribute('aria-pressed', 'false');
			eye.onclick = () =>
			{
				const show = input.type === 'password';
				input.type = show ? 'text' : 'password';
				eye.setAttribute('aria-pressed', String(show));
				eye.setAttribute('aria-label', show ? 'Приховати пароль' : 'Показати пароль');
			};
			wrap.append(input, eye);
			form.append(label, wrap);
			fields.push(input);
		}
		form.append(make('p', 'Від 10 символів великі й малі літери, цифри та символ.', 'account-hint'));
		const save = make('button', 'Змінити пароль');
		save.type = 'submit';
		form.append(save);
		security.append(form);
		document.getElementById('account-form').after(security);
		form.onsubmit = async event =>
		{
			event.preventDefault();
			if (fields[1].value !== fields[2].value)
			{
				message.textContent = 'Паролі не збігаються.';
				return;
			}
			save.disabled = true;
			try
			{
				const result = await api('account/password', {
					currentPassword: fields[0].value,
					password: fields[1].value
				});
				message.textContent = result.message;
				form.reset();
			}
			catch (e)
			{
				message.textContent = e.message;
			}
			finally
			{
				save.disabled = false;
			}
		};
		remove.onclick = () =>
		{
			const dialog = make('dialog', '', 'account-delete-dialog'), deletion = make('form');
			deletion.append(make('h2', 'Видалити акаунт?'), make('p',
				'Доступ до акаунта та дані профілю буде видалено. Результати досліджень зберігаються без даних вашого профілю.'));
			const label = make('label', 'Поточний пароль'), input = make('input');
			input.type = 'password';
			input.autocomplete = 'current-password';
			input.required = true;
			label.append(input);
			const cancel = make('button', 'Скасувати', 'secondary'), confirm = make('button', 'Видалити акаунт',
				'danger');
			cancel.type = 'button';
			confirm.type = 'submit';
			cancel.onclick = () => dialog.close();
			const status = make('p');
			status.setAttribute('role', 'alert');
			deletion.append(label, status, cancel, confirm);
			dialog.append(deletion);
			document.body.append(dialog);
			dialog.onclose = () => dialog.remove();
			dialog.showModal();
			deletion.onsubmit = async event =>
			{
				event.preventDefault();
				confirm.disabled = true;
				try
				{
					await api('account/delete', { currentPassword: input.value });
					location.assign('/Account?screen=login');
				}
				catch (e)
				{
					status.textContent = e.message;
					confirm.disabled = false;
				}
			};
		};
	};
})();
