import { spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { mkdtemp, readFile, readdir, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import assert from 'node:assert/strict';
import { WebSocket } from 'ws';
import { request as httpsRequest } from 'node:https';

const participant='https://localhost:7016',admin='https://localhost:7073';
const mailDirectory=process.env.ACCOUNT_MAIL_DIRECTORY;
if(!mailDirectory)throw new Error('Set ACCOUNT_MAIL_DIRECTORY to the local API pickup directory.');
async function main(){
    const profile=await mkdtemp(path.join(tmpdir(),'cognitive-accounts-e2e-'));
    const executable=['C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe','C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe'].find(existsSync);
    const chrome=spawn(executable,['--headless=new','--ignore-certificate-errors','--disable-gpu','--no-first-run','--remote-debugging-port=0',`--user-data-dir=${profile}`,'--window-size=1280,900','about:blank'],{stdio:'ignore',windowsHide:true});
    let cdp;
    try{
        let port;for(let i=0;i<200;i++){try{port=Number((await readFile(path.join(profile,'DevToolsActivePort'),'utf8')).split('\n')[0]);break;}catch{await delay(50);}}
        assert.ok(port);const target=await fetch(`http://127.0.0.1:${port}/json/new`,{method:'PUT'}).then(r=>r.json());cdp=new CdpClient(target.webSocketDebuggerUrl);await cdp.open();await cdp.send('Page.enable');await cdp.send('Runtime.enable');
        const email=`browser-${crypto.randomUUID()}@test.local`,password='Browser-password-123!';
        await navigate(cdp,admin+'/Account?screen=register');await waitFor(cdp,"document.querySelector('#account-form')?.hidden===false");
        assert.equal(await evaluate(cdp,"document.querySelector('#password-field').hidden"),true);assert.equal(await evaluate(cdp,"!!document.querySelector('#admin-sidebar,#admin-menu-toggle,.account-menu,.topbar-action')"),false);await screenshot(cdp,'registration');
        await evaluate(cdp,`document.querySelector('#email').value=${JSON.stringify(email)};document.querySelector('#firstName').value='Дослідник';document.querySelector('#lastName').value='Браузера';document.querySelector('#account-form').requestSubmit();`);
        await waitFor(cdp,"document.querySelector('#account-title').textContent==='Перевірте пошту'");
        let link;for(const file of await readdir(mailDirectory)){let text=await readFile(path.join(mailDirectory,file),'utf8');if(!text.includes(email))continue;
            let body=text.split(/\r?\n\r?\n/).slice(1).join('\n\n');if(/Content-Transfer-Encoding: base64/i.test(text))body=Buffer.from(body.replace(/\s/g,''),'base64').toString('utf8');else body=body.replace(/=\r?\n/g,'').replace(/=([0-9a-f]{2})/gi,(_,hex)=>String.fromCharCode(parseInt(hex,16)));
            link=body.match(/href="([^"]+)"/)?.[1]?.replace(/&amp;/g,'&');if(link)break;
        }assert.ok(link,'Registration email must contain a usable link');assert.equal(new URL(link).origin,admin);
        await cdp.send('Page.navigate',{url:link.replace(admin,participant)});await waitFor(cdp,`location.origin===${JSON.stringify(admin)} && location.search.includes('screen=complete') && document.querySelector('#account-form')?.hidden===false`);
        await evaluate(cdp,`document.querySelector('#password').value=${JSON.stringify(password)};document.querySelector('#confirm').value=${JSON.stringify(password)};document.querySelector('#account-form').requestSubmit();`);
        await waitFor(cdp,"document.querySelector('#account-message')?.textContent.includes('Реєстрацію завершено')");
        await navigate(cdp,admin+'/Account?screen=login');await waitFor(cdp,"document.querySelector('#account-form')?.hidden===false");assert.equal(await evaluate(cdp,"document.querySelector('#password-requirements').hidden"),true);assert.equal(await evaluate(cdp,"document.querySelectorAll('input[autocomplete=new-password]').length"),0);await evaluate(cdp,"document.querySelector('.password-eye[aria-controls=password]').click()");assert.equal(await evaluate(cdp,"document.querySelector('#password').type"),'text');assert.equal(await evaluate(cdp,"document.querySelector('#forgot-password').getAttribute('href')"),'/Account?screen=forgot');await screenshot(cdp,'login');
        await evaluate(cdp,`document.querySelector('#email').value=${JSON.stringify(email)};document.querySelector('#password').value=${JSON.stringify(password)};document.querySelector('#account-form').requestSubmit();`);
        await waitFor(cdp,`location.origin===${JSON.stringify(admin)} && location.pathname==='/'`);
        const experiment=await apiForBrowser(cdp,'admin/experiments',{title:'Browser audience and reference launch'});
        const experimentId=experiment.id;
        const definition=await apiForBrowser(cdp,'admin/experiments/'+experimentId+'/interfaces',{name:'External',startUrl:'https://example.test/',versionLabel:'v1',defaultPresentationOrder:1});
        await apiForBrowser(cdp,'admin/experiments/'+experimentId+'/interfaces/'+definition.interfaces[0].id+'/tasks',{title:'Task',instructions:'Complete task',completionMode:1,defaultPresentationOrder:1});
        await apiForBrowser(cdp,'admin/experiments/'+experimentId+'/publish',{});
        await navigate(cdp,admin+'/?experimentId='+experimentId+'&focus=true');
        await waitFor(cdp,"!!document.querySelector('[data-overview-tab=participants]')");
        const overviewUrl=await evaluate(cdp,'location.href');
        await evaluate(cdp,"document.querySelector('[data-overview-tab=participants]').click();document.querySelector('[data-expand-panel=overview]').click()");
        assert.equal(await evaluate(cdp,'location.href'),overviewUrl);
        assert.equal(await evaluate(cdp,"document.querySelector('[data-overview-panel=participants]').hidden"),false);
        assert.equal(await evaluate(cdp,"document.querySelector('[data-expandable-panel=overview]').classList.contains('is-expanded')"),true);
        assert.equal(await evaluate(cdp,"document.querySelectorAll('[data-overview-tab]').length"),2);

        await waitFor(cdp,"document.querySelector('#audience-title')?.textContent==='Browser audience and reference launch' && document.querySelector('#audience-rows')?.children.length>0");
        assert.ok(await evaluate(cdp,"document.querySelectorAll('.sidebar-experiments a').length>0"));
        await evaluate(cdp,"document.querySelector('[name=visibility][value=public]').click();document.querySelector('#MinimumAge').value='22';document.querySelector('#MaximumAge').value='55';document.querySelector('#audience-form').requestSubmit(document.querySelector('#audience-form button'))");
        await waitFor(cdp,"document.querySelector('#audience-message').textContent.includes('збережено')");
        await evaluate(cdp,"document.querySelector('#invite-experiment').click()");
        await evaluate(cdp,`document.querySelector('#invite-emails').value=${JSON.stringify('audience-'+crypto.randomUUID()+'@test.local')};document.querySelector('#experiment-invite-form').requestSubmit(document.querySelector('#send-experiment-invites'))`);
        await waitFor(cdp,"document.querySelector('#send-experiment-invites').textContent==='Так, надіслати запрошення'");
        await screenshot(cdp,'experiment-invite-confirmation');
        await evaluate(cdp,"document.querySelector('#experiment-invite-form').requestSubmit(document.querySelector('#send-experiment-invites'))");
        await waitFor(cdp,"!document.querySelector('#experiment-invite-dialog').open && document.querySelector('#audience-rows').textContent.includes('@test.local')");
        await screenshot(cdp,'experiment-participants');
        await navigate(cdp,admin+'/PilotSetup?experimentId='+experimentId);
        await waitFor(cdp,"document.querySelector('.reference-card form button')");
        assert.equal(await evaluate(cdp,"document.querySelector('.reference-card form').target"),'_blank');
        await evaluate(cdp,"document.querySelector('.reference-card form button').click()");
        let referenceTarget;for(let i=0;i<200;i++){referenceTarget=(await fetch('http://127.0.0.1:'+port+'/json/list').then(r=>r.json())).find(t=>t.url.includes('/join?mode=reference'));if(referenceTarget)break;await delay(50);}
        assert.ok(referenceTarget,'Reference must open directly in a neighboring tab');
        const referenceClient=new CdpClient(referenceTarget.webSocketDebuggerUrl);await referenceClient.open();
        await waitFor(referenceClient,"document.querySelector('#access-section')?.hidden===false");
        assert.equal(await evaluate(referenceClient,"document.body.classList.contains('reference-mode')"),true);
        await evaluate(referenceClient,"document.querySelector('#start-session').click()");
        await waitFor(referenceClient,"document.querySelector('#session-section')?.hidden===false");
        assert.equal(await evaluate(referenceClient,"document.querySelector('#external-gaze-offer').hidden"),true);
        await screenshot(referenceClient,'reference-admin-mode');referenceClient.close();
        await apiForBrowser(cdp,'admin/experiments/'+experimentId,undefined,'DELETE');
        await cdp.send('Page.navigate',{url:admin+'/Account?screen=add'});await waitFor(cdp,`location.origin===${JSON.stringify(participant)} && location.search.includes('setup=participant') && document.querySelector('#account-form')?.hidden===false`);
        assert.equal(await evaluate(cdp,"document.body.classList.contains('participant-role-shell')"),true);
        assert.equal(await evaluate(cdp,"document.querySelector('#participant-fields').hidden"),false);
        await screenshot(cdp,'participant-setup');
        await evaluate(cdp,"document.querySelector('#age').value='31';document.querySelector('#activity').value='it';document.querySelector('#activity').dispatchEvent(new Event('change'));document.querySelector('#account-form').requestSubmit();");
        await waitFor(cdp,"location.search==='?screen=profile' && document.querySelector('.profile-security') && document.querySelector('#account-form')?.hidden===false");
        assert.equal(await evaluate(cdp,"document.querySelector('#account-navigation').hidden"),true);
        assert.equal(await evaluate(cdp,"!!document.querySelector('.sidebar-profile-link') && !document.querySelector('.account-menu')"),true);
        await screenshot(cdp,'participant-profile');
        await navigate(cdp,participant+'/');await waitFor(cdp,"document.querySelector('#participant-experiments')?.children.length>0");await screenshot(cdp,'participant-experiments');
        await navigate(cdp,participant+'/Account?screen=profile');await waitFor(cdp,"document.querySelector('#account-form')?.hidden===false");assert.equal(await evaluate(cdp,"document.querySelector('#age').value"),'31');assert.equal(await evaluate(cdp,"document.querySelector('#email').readOnly"),true);
        assert.equal(await evaluate(cdp,"document.querySelector('#visibility').value"),'private');assert.equal(await evaluate(cdp,"document.querySelector('#invitation-consent-field').hidden"),true);
        await evaluate(cdp,"document.querySelector('#visibility').value='public';document.querySelector('#visibility').dispatchEvent(new Event('change'));document.querySelector('#allowExperimentInvitations').checked=true;document.querySelector('#account-form').requestSubmit()");await waitFor(cdp,"document.querySelector('#account-message').textContent.includes('Профіль збережено')");
        await navigate(cdp,admin+'/Account?screen=participants');await waitFor(cdp,"document.querySelector('.participants-tabs button')");
        assert.equal(await evaluate(cdp,"!!document.querySelector('.admin-topbar a[href*=create]')"),false);
        assert.equal(await evaluate(cdp,"!!document.querySelector('.sidebar-note .sidebar-profile-link')"),true);
        const invitedEmail=`invited-${crypto.randomUUID()}@test.local`;
        await evaluate(cdp,`document.querySelector('.participants-add input').value=${JSON.stringify(invitedEmail)};document.querySelector('.participants-add').requestSubmit()`);
        await waitFor(cdp,`document.querySelector('.participants-table tbody tr.selected')?.textContent.includes(${JSON.stringify(invitedEmail.toUpperCase())})`);
        assert.equal(await evaluate(cdp,"document.querySelector('.participants-table tbody tr.selected .participant-check:nth-of-type(4)').textContent"),'—');
        await screenshot(cdp,'participants-mine');await evaluate(cdp,`window.accountRequest('admin/participants/invite',{email:${JSON.stringify(invitedEmail)}})`);
        await evaluate(cdp,"document.querySelectorAll('.participants-tabs button')[1].click()");await waitFor(cdp,`document.querySelector('.participants-table tbody')?.textContent.includes(${JSON.stringify(email)})`);
        await evaluate(cdp,`[...document.querySelectorAll('.participants-table tbody tr')].find(row=>row.textContent.includes(${JSON.stringify(email)})).click()`);
        await waitFor(cdp,"document.querySelector('.participant-detail-grid')");await screenshot(cdp,'participants-all');
        await navigate(cdp,participant+'/Account?screen=profile');await waitFor(cdp,"document.querySelector('#account-form')?.hidden===false");
        await cdp.send('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});assert.ok(await evaluate(cdp,'document.documentElement.scrollWidth <= window.innerWidth'),'Mobile form should fit viewport');
        await evaluate(cdp,"document.querySelector('#visibility').value='private';document.querySelector('#visibility').dispatchEvent(new Event('change'));document.querySelector('#account-form').requestSubmit()");await waitFor(cdp,"document.querySelector('#account-message').textContent.includes('Профіль збережено')");
        const invitationLink=await mailLink(invitedEmail);
        await navigate(cdp,invitationLink);await waitFor(cdp,"document.querySelector('#account-form')?.hidden===false");
        assert.equal(await evaluate(cdp,"document.querySelector('#name-field').hidden && document.querySelector('#participant-fields').hidden && document.querySelector('#email-field').hidden"),true);
        assert.ok(await evaluate(cdp,"document.querySelector('#account-context').textContent.includes('Дослідник')"));await screenshot(cdp,'invitation-password');
        await evaluate(cdp,`document.querySelector('#password').value=${JSON.stringify(password)};document.querySelector('#confirm').value=${JSON.stringify(password)};document.querySelector('#account-form').requestSubmit()`);
        await waitFor(cdp,"document.querySelector('#account-message').textContent.includes('Запрошення прийнято')");
        await evaluate(cdp,"[...document.querySelectorAll('#account-content a')].find(a=>a.textContent==='Увійти').click()");await waitFor(cdp,"location.search.includes('screen=login') && document.querySelector('#account-form')?.hidden===false");
        await evaluate(cdp,`document.querySelector('#email').value=${JSON.stringify(invitedEmail)};document.querySelector('#password').value=${JSON.stringify(password)};document.querySelector('#account-form').requestSubmit()`);
        await waitFor(cdp,"location.search.includes('screen=profile') && document.querySelector('#account-form')?.hidden===false");
        assert.equal(await evaluate(cdp,"document.querySelector('#firstName').value"),'');
        assert.equal(await evaluate(cdp,"document.querySelectorAll('.participant-navigation a,.role-switch').length"),0);
        await cdp.send('Page.navigate',{url:participant+'/join'});await waitFor(cdp,"location.search==='?screen=profile' && document.querySelector('#account-form')?.hidden===false");
        await cdp.send('Page.navigate',{url:participant+'/Account?screen=mode&role=Administrator'});await waitFor(cdp,"location.search==='?screen=profile' && document.querySelector('#account-form')?.hidden===false");
        assert.equal(await evaluate(cdp,"fetch('/account-api/account/experiments').then(r=>r.status)"),403);
        await screenshot(cdp,'required-profile');
        await evaluate(cdp,"document.querySelector('#firstName').value='Запрошений';document.querySelector('#lastName').value='Учасник';document.querySelector('#age').value='28';document.querySelector('#activity').value='it';document.querySelector('#account-form').requestSubmit()");await waitFor(cdp,"location.pathname==='/' && document.querySelector('#participant-experiments')?.children.length>0");
        await navigate(cdp,participant+'/Account?screen=profile');await waitFor(cdp,"document.querySelector('.profile-actions .danger') && document.querySelector('#account-form')?.hidden===false");
        await evaluate(cdp,"document.querySelector('.profile-actions .danger').click()");await waitFor(cdp,"document.querySelector('.account-delete-dialog')?.open");await screenshot(cdp,'delete-confirmation');
        await evaluate(cdp,`document.querySelector('.account-delete-dialog input').value=${JSON.stringify(password)};document.querySelector('.account-delete-dialog form').requestSubmit()`);await waitFor(cdp,"location.search.includes('screen=login') && document.querySelector('#account-form')?.hidden===false");
        console.log('Browser accounts E2E passed: login password hints, role-specific sidebars, participant role setup, profile/security, experiments tabs, privacy, participant lists, invitation password-first onboarding, required profile, account deletion and logout.');
    }finally{cdp?.close();chrome.kill();}
}
async function evaluate(client,expression){const result=await client.send('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true,userGesture:true});if(result.exceptionDetails)throw new Error(result.exceptionDetails.exception?.description||result.exceptionDetails.text);return result.result.value;}
async function apiForBrowser(cdp,path,body,method='POST'){
 const cookies=await cdp.send('Network.getCookies',{urls:['https://localhost:7234']});let cookie=cookies.cookies.map(c=>c.name+'='+c.value).join('; ');
 const request=(url,method,headers,body)=>new Promise((resolve,reject)=>{
   const r=httpsRequest(url,{method,rejectUnauthorized:false,headers},response=>{
     let text='';response.on('data',x=>text+=x);
     response.on('end',()=>{if(response.statusCode>=400){reject(Error('Test setup failed: '+response.statusCode+' '+text));return;}resolve({body:JSON.parse(text||'{}'),headers:response.headers});});
   });
   r.on('error',reject);if(body)r.write(JSON.stringify(body));r.end();
 });
 const csrf=await request('https://localhost:7234/api/account/csrf','GET',{Cookie:cookie});cookie+='; '+(csrf.headers['set-cookie']||[]).map(c=>c.split(';')[0]).join('; ');
 return (await request('https://localhost:7234/api/'+path,method,{Cookie:cookie,'Content-Type':'application/json','X-CSRF-TOKEN':csrf.body.token},body)).body;
}
async function waitFor(client,expression){for(let i=0;i<300;i++){if(await evaluate(client,expression).catch(()=>false))return;await delay(50);}throw new Error('Timed out: '+expression+'; status: '+await evaluate(client,"document.querySelector('#account-message')?.textContent"));}
async function navigate(client,url){await client.send('Page.navigate',{url});await waitFor(client,`location.href===${JSON.stringify(url)} && document.readyState==='complete'`);}
async function mailLink(email){for(const file of await readdir(mailDirectory)){const text=await readFile(path.join(mailDirectory,file),'utf8');if(!text.includes(email.toUpperCase())&&!text.includes(email))continue;let body=text.split(/\r?\n\r?\n/).slice(1).join('\n\n');if(/Content-Transfer-Encoding: base64/i.test(text))body=Buffer.from(body.replace(/\s/g,''),'base64').toString('utf8');else body=body.replace(/=\r?\n/g,'').replace(/=([0-9a-f]{2})/gi,(_,hex)=>String.fromCharCode(parseInt(hex,16)));const url=body.match(/href="([^"]+)"/)?.[1]?.replace(/&amp;/g,'&');if(url)return url;}throw new Error('Invitation mail missing');}
async function screenshot(client,name){if(!process.env.ACCOUNT_SCREENSHOT_DIRECTORY)return;const result=await client.send('Page.captureScreenshot',{format:'png'});await writeFile(path.join(process.env.ACCOUNT_SCREENSHOT_DIRECTORY,name+'.png'),Buffer.from(result.data,'base64'));}
function delay(ms){return new Promise(resolve=>setTimeout(resolve,ms));}
class CdpClient {
    constructor(url){this.socket=new WebSocket(url);this.id=0;this.pending=new Map();this.socket.on('message',data=>{const message=JSON.parse(data.toString()),pending=this.pending.get(message.id);if(!pending)return;this.pending.delete(message.id);message.error?pending.reject(new Error(message.error.message)):pending.resolve(message.result);});}
    open(){return new Promise((resolve,reject)=>{this.socket.once('open',resolve);this.socket.once('error',reject);});}
    send(method,params={}){const id=++this.id;return new Promise((resolve,reject)=>{this.pending.set(id,{resolve,reject});this.socket.send(JSON.stringify({id,method,params}));});}
    close(){this.socket.close();}
}
await main();
