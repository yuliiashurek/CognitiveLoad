(() => {
	for(const form of document.querySelectorAll('[data-delete-experiment]')) {
		let accepted=false;
		form.addEventListener('submit',event=>{
			if(accepted)return;event.preventDefault();
			const title=form.dataset.experimentTitle, id=form.dataset.experimentId;
			const dialog=document.createElement('dialog');dialog.className='admin-dialog definition-confirmation';
			const heading=document.createElement('h2');heading.textContent=`Видалити «${title}»?`;
			const explanation=document.createElement('p');explanation.textContent='Буде остаточно видалено експеримент, усі його еталони, проходження, вимірювання, результати, анкети та призначення. Акаунти учасників і групи залишаться. Цю дію неможливо скасувати.';
			const alternative=document.createElement('p');alternative.textContent='Щоб лише припинити нові проходження й залишити результати, закрийте збір даних замість видалення.';
			const label=document.createElement('label');label.textContent='Для підтвердження введіть назву експерименту';
			const input=document.createElement('input');input.className='form-control';input.autocomplete='off';label.append(input);
			const actions=document.createElement('div');actions.className='form-action';
			const cancel=document.createElement('button');cancel.type='button';cancel.className='btn btn-secondary';cancel.textContent='Скасувати';cancel.onclick=()=>dialog.close();
			const remove=document.createElement('button');remove.type='button';remove.className='btn btn-primary';remove.textContent='Видалити назавжди';remove.disabled=true;
			input.oninput=()=>remove.disabled=input.value.trim()!==title.trim();remove.onclick=()=>{accepted=true;dialog.close();form.requestSubmit();};
			if(form.dataset.experimentStatus==='2') {
				const close=document.createElement('button');close.type='button';close.className='btn btn-secondary';close.textContent='Закрити збір і зберегти дані';
				close.onclick=async()=>{close.disabled=true;try{const csrf=await fetch('/account-api/csrf').then(r=>r.json());const response=await fetch(`/api/admin/experiments/${id}/close`,{method:'POST',credentials:'same-origin',headers:{'X-CSRF-TOKEN':csrf.token}});if(!response.ok)throw new Error('Не вдалося закрити збір даних.');window.location.reload();}catch(error){explanation.textContent=error.message;close.disabled=false;}};actions.append(close);
			}
			const exportLink=document.createElement('a');exportLink.href=`/ExperimentDataset?handler=Export&experimentId=${id}&population=All`;exportLink.target='_blank';exportLink.rel='noopener';exportLink.textContent='Завантажити результати CSV перед видаленням';
			actions.append(cancel,remove);dialog.append(heading,explanation,alternative,exportLink,label,actions);dialog.addEventListener('close',()=>dialog.remove());document.body.append(dialog);dialog.showModal();input.focus();
		});
	}
})();
