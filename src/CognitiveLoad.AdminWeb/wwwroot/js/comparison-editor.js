(() => {
	'use strict';
	const form=document.querySelector('#definition-editor'); if(!form)return;
	form.noValidate=true;
	const fields=form.querySelector('[data-definition-fields]'), message=form.querySelector('[data-editor-message]'), save=form.querySelector('[data-save-definition]'), dialog=document.querySelector('#definition-confirmation');
	const id=form.dataset.experimentId||null;
	let active=0, pending=null, preview=null, loading=false;
	const blankTask=()=>({id:null,title:'',instructions:'',instructionMode:1,steps:[{id:null,instruction:'',isRequired:true}]});
	const blankInterface=()=>({id:null,name:'',deliveryMode:1,startUrl:'',hostedTemplateKey:null,tasks:[blankTask()]});
	let definition={title:'',description:'',gazeTrackingPolicy:2,requiresPostTaskAssessment:true,isPublic:false,allowRepeatParticipation:false,interfaces:[blankInterface()]};
	const make=(tag,text='',cls='')=>{const el=document.createElement(tag);el.textContent=text;el.className=cls;return el;};
	function field(text,owner,key,{type='text',required=false,maxLength=200,wide=false,options=null,numeric=true}={}) {
		const label=make('label',text,wide?'full':''), control=make(options?'select':type==='textarea'?'textarea':'input');
		control.className=options?'form-select':'form-control';control.dataset.field=key;
		if(options)for(const [value,title]of options){const option=make('option',title);option.value=value;control.append(option);}
		else if(type==='textarea')control.rows=3;else control.type=type;
		control.required=required;if(!options)control.maxLength=maxLength;control.value=owner[key]??'';
		control.oninput=()=>{owner[key]=options&&numeric?Number(control.value):control.value;};label.append(control);return label;
	}
	function check(text,key){const label=make('label','','checkbox-field'),box=make('input');box.type='checkbox';box.checked=definition[key];box.dataset.field=key;box.onchange=()=>definition[key]=box.checked;label.append(box,document.createTextNode(text));return label;}
	function stepsEditor(task){
		const section=make('fieldset','','task-steps-editor full'),rows=make('div');section.append(make('legend','Пункти завдання'),rows);
		function drawSteps(){rows.replaceChildren();task.steps.forEach((step,index)=>{
			const row=make('div','','task-step-row'),input=make('input','','form-control');input.required=true;input.maxLength=2000;input.value=step.instruction;input.setAttribute('aria-label',`Пункт ${index+1}`);input.oninput=()=>step.instruction=input.value;
			const up=make('button','↑','icon-button'),down=make('button','↓','icon-button'),remove=make('button','×','icon-button danger');
			for(const [button,title]of [[up,'Вище'],[down,'Нижче'],[remove,'Видалити пункт']]){button.type='button';button.title=title;button.setAttribute('aria-label',title);}
			up.disabled=index===0;down.disabled=index===task.steps.length-1;remove.disabled=task.steps.length===1;
			up.onclick=()=>{[task.steps[index-1],task.steps[index]]=[step,task.steps[index-1]];drawSteps();};
			down.onclick=()=>{[task.steps[index],task.steps[index+1]]=[task.steps[index+1],step];drawSteps();};
			remove.onclick=()=>{task.steps.splice(index,1);drawSteps();};row.append(make('span',String(index+1),'step-order'),input,up,down,remove);rows.append(row);
		});}
		const add=make('button','＋ Додати пункт','btn btn-secondary btn-compact');add.type='button';add.onclick=()=>{if(task.steps.length>=100)return;task.steps.push({id:null,instruction:'',isRequired:true});drawSteps();rows.lastElementChild.querySelector('input').focus();};
		section.append(add);drawSteps();return section;
	}
	function interfaceEditor(face,index){
		const card=make('section','','interface-settings definition-interface');card.id=`interface-settings-${index}`;card.setAttribute('role','tabpanel');card.setAttribute('aria-labelledby',`interface-tab-${index}`);card.hidden=index!==active;
		card.append(field('Назва інтерфейсу',face,'name',{required:true}));
		card.append(field('Посилання на сайт',face,'startUrl',{type:'url',required:true,maxLength:2048,wide:true}));
		face.tasks.forEach((task,taskIndex)=>{
			const body=make('div','','definition-task full');if(face.tasks.length>1)body.append(make('h3',`Завдання ${taskIndex+1}`));
			body.append(field('Показ інструкції',task,'instructionMode',{options:[[1,'Усі пункти одразу (рекомендовано)'],[2,'По одному пункту']]}),field('Коротка загальна інструкція',task,'instructions',{type:'textarea',maxLength:8000,wide:true}),stepsEditor(task));
			card.append(body);
		});return card;
	}
	function draw(){
		fields.replaceChildren();const common=make('div','','definition-common');
		common.append(make('h2',id?'Редагувати експеримент':'Дослідження на сторонньому сайті'));
		common.append(field('Назва експерименту',definition,'title',{required:true}),field('Опис',definition,'description',{type:'textarea',maxLength:4000,wide:true}),field('Відстеження погляду',definition,'gazeTrackingPolicy',{options:[[1,'Вимкнене'],[2,'Необов’язкове'],[3,'Обов’язкове']]}),check('Показувати у списку всіх експериментів','isPublic'),check('Дозволити повторне проходження','allowRepeatParticipation'),check('Збирати дані для дослідницького датасету','requiresPostTaskAssessment'),make('small','Показує Raw NASA-TLX після завдання.','field-help'));
		const tabs=make('div','','interface-tabs'),cards=make('div','','definition-cards');tabs.setAttribute('role','tablist');tabs.setAttribute('aria-label','Інтерфейси');
		definition.interfaces.forEach((face,index)=>{
			const item=make('div','','interface-tab-item'),tab=make('button',`Інтерфейс ${index+1}`);tab.id=`interface-tab-${index}`;tab.type='button';tab.setAttribute('role','tab');tab.setAttribute('aria-selected',String(index===active));tab.setAttribute('aria-controls',`interface-settings-${index}`);tab.onclick=()=>{active=index;draw();};item.append(tab);
			if(definition.interfaces.length>1){const close=make('button','×','interface-tab-close');close.type='button';close.setAttribute('aria-label',`Видалити інтерфейс ${index+1}`);close.title='Видалити інтерфейс';close.onclick=()=>{definition.interfaces.splice(index,1);active=Math.min(active,definition.interfaces.length-1);draw();};item.append(close);}
			tabs.append(item);cards.append(interfaceEditor(face,index));
		});
		const add=make('button','＋');add.type='button';add.disabled=definition.interfaces.length>=5;add.setAttribute('aria-label','Додати інтерфейс');add.onclick=()=>{const face=blankInterface();face.deliveryMode=definition.interfaces[active].deliveryMode;definition.interfaces.push(face);active=definition.interfaces.length-1;draw();};tabs.append(add);
		tabs.onkeydown=event=>{if(!['ArrowLeft','ArrowRight'].includes(event.key)||event.target.classList.contains('interface-tab-close'))return;event.preventDefault();active=(active+(event.key==='ArrowRight'?1:-1)+definition.interfaces.length)%definition.interfaces.length;draw();fields.querySelector(`#interface-tab-${active}`).focus();};
		fields.append(common,tabs,cards);
	}
	async function api(path,body){
		const response=await fetch(path,{method:body===undefined?'GET':'POST',credentials:'same-origin',cache:'no-store',headers:{'Content-Type':'application/json','X-CSRF-TOKEN':form.querySelector('[name=__RequestVerificationToken]').value},body:body===undefined?undefined:JSON.stringify(body)});
		const result=await response.json().catch(()=>({}));if(!response.ok)throw new Error(result.message||result.detail||Object.values(result.errors||{}).flat().join(' ')||`Не вдалося зберегти зміни (${response.status}).`);return result;
	}
	const payload=()=>structuredClone({...definition,interfaces:definition.interfaces.map(face=>({...face,deliveryMode:1,startUrl:face.startUrl.trim(),hostedTemplateKey:null,tasks:face.tasks.map(task=>({...task,title:''}))}))});
	async function apply(token=null){const result=await api(id?`/api/admin/experiments/${id}/definition`:'/api/admin/experiments/definition',{definition:pending,confirmationToken:token});window.location.assign(`/PilotSetup?experimentId=${result.id}`);}
	function error(e){message.textContent=e.message;message.className='notice error';}
	function updateApply(){for(const radio of dialog.querySelectorAll('[name=text-change-mode]'))radio.disabled=loading;dialog.querySelector('[data-apply-changes]').disabled=loading||!preview||preview.requiresTextDecision||(preview.destructive&&!dialog.querySelector('[data-destructive-accept] input').checked);}
	function summary(){const target=dialog.querySelector('[data-change-summary]');target.replaceChildren();for(const text of preview.warnings)target.append(make('p',text));if(preview.destructive)target.append(make('p',`Буде видалено проходжень інтерфейсів: ${preview.deletedInterfaceExecutions}; еталонів: ${preview.deletedReferences}.`,'notice error'));dialog.querySelector('[data-text-decision]').hidden=!preview.requiresTextDecision&&!preview.textDecisionShown;dialog.querySelector('[data-destructive-accept]').hidden=!preview.destructive;dialog.querySelector('[data-destructive-accept] input').checked=false;updateApply();}
	form.addEventListener('invalid',event=>{const card=event.target.closest('[role=tabpanel]');if(!card)return;active=[...fields.querySelectorAll('[role=tabpanel]')].indexOf(card);for(const [index,panel]of [...fields.querySelectorAll('[role=tabpanel]')].entries())panel.hidden=index!==active;for(const [index,tab]of [...fields.querySelectorAll('[role=tab]')].entries())tab.setAttribute('aria-selected',String(index===active));const details=event.target.closest('details');if(details)details.open=true;},true);
	form.onsubmit=async event=>{event.preventDefault();const invalid=[...form.elements].find(control=>control.willValidate&&!control.validity.valid);if(invalid){invalid.checkValidity();invalid.reportValidity();return;}save.disabled=true;message.textContent='';try{pending=payload();if(!id)await apply();else{for(const radio of dialog.querySelectorAll('[name=text-change-mode]'))radio.checked=false;preview=await api(`/api/admin/experiments/${id}/definition/preview`,pending);summary();dialog.showModal();}}catch(e){error(e);}finally{save.disabled=false;}};
	for(const radio of dialog.querySelectorAll('[name=text-change-mode]'))radio.onchange=async()=>{loading=true;updateApply();pending.textChangeMode=radio.value;try{preview=await api(`/api/admin/experiments/${id}/definition/preview`,pending);preview.textDecisionShown=true;summary();}catch(e){error(e);preview=null;}finally{loading=false;updateApply();}};
	dialog.querySelector('[data-destructive-accept] input').onchange=updateApply;dialog.querySelector('[data-cancel-changes]').onclick=()=>dialog.close();
	dialog.querySelector('[data-apply-changes]').onclick=async()=>{if(loading)return;loading=true;updateApply();try{await apply(preview.confirmationToken);}catch(e){dialog.close();error(e);}finally{loading=false;updateApply();}};
	(async()=>{save.disabled=true;try{if(id){const existing=await api(`/api/admin/experiments/${id}`);definition={title:existing.title,description:existing.description??'',gazeTrackingPolicy:existing.gazeTrackingPolicy,requiresPostTaskAssessment:existing.requiresPostTaskAssessment,isPublic:existing.isPublic,allowRepeatParticipation:existing.allowRepeatParticipation,interfaces:existing.interfaces.map(face=>({id:face.id,name:face.name,deliveryMode:face.deliveryMode,startUrl:face.startUrl??'',hostedTemplateKey:face.hostedTemplateKey,tasks:face.tasks.map(task=>({id:task.id,title:task.title,instructions:task.instructions,instructionMode:task.instructionMode,steps:task.steps.length?task.steps.map(step=>({id:step.id,instruction:step.instruction,isRequired:step.isRequired})):[{id:null,instruction:'',isRequired:true}]}))}))};}draw();save.disabled=false;}catch(e){error(e);}})();
})();
