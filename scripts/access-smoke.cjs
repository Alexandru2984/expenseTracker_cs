'use strict';
// Passkeys, the private calendar link and the public pages. The authenticator is the virtual one of Chromium,
// so the browser runs the real WebAuthn calls; the API is in memory.
const http=require('node:http'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const deps=path.resolve(__dirname,'../expense-tracker-ui'),root=path.join(deps,'dist');
const {chromium}=require(require.resolve('playwright',{paths:[deps]}));
const AxeBuilder=require(require.resolve('@axe-core/playwright',{paths:[deps]})).default;
const defaults=require('./notification-fixture.cjs');
const {open,signOut,settled}=require('./ui-navigation.cjs');
const username='ioana',proofWord='synthetic-private-password',accountContext='C'.repeat(64),key='k'.repeat(43);
const types={'.js':'application/javascript','.css':'text/css','.svg':'image/svg+xml','.woff2':'font/woff2'};
const challenge=n=>Buffer.from('challenge-'+n+'-'.repeat(20)).toString('base64url');
const clientData=credential=>JSON.parse(Buffer.from(credential.response.clientDataJSON,'base64url'));
const base64url=value=>assert.match(value,/^[\w-]+$/);
(async()=>{
 // The same rule as nginx: a file, the page of a directory, or the 404 page.
 const server=http.createServer((req,res)=>{
  const pathname=new URL(req.url,'http://localhost').pathname,file=path.resolve(root,'.'+pathname);
  const found=file.startsWith(root)&&[file,path.join(file,'index.html')].find(name=>fs.existsSync(name)&&fs.statSync(name).isFile());
  res.writeHead(found?200:404,{'Content-Type':types[path.extname(found||'')]??'text/html; charset=utf-8'}).end(fs.readFileSync(found||path.join(root,'404.html')));
 });
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
 // Passkeys need a host name; an IP address cannot own one.
 const origin='http://localhost:'+server.address().port,browser=await chromium.launch({headless:true});let checks=0;
 const equal=(actual,expected,message)=>{assert.deepEqual(actual,expected,message);checks++;};
 async function accessible(page,where,include){
  let builder=new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21aa']);if(include)builder=builder.include(include);
  await settled(page);const audit=await builder.analyze();equal(audit.violations.map(v=>({id:v.id,targets:v.nodes.map(n=>n.target)})),[],where);
  equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false,where+' overflows');
 }
 try{
  for(const width of (process.env.EXPENSE_UI_WIDTHS??'1440,390,320').split(',').map(Number))for(const theme of ['light','dark']){
   const where=width+'/'+theme,mfa=theme==='dark';
   const context=await browser.newContext({viewport:{width,height:950},serviceWorkers:'block',reducedMotion:'reduce',permissions:['clipboard-read','clipboard-write']});
   await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
   const page=await context.newPage(),errors=[];page.setDefaultTimeout(10000);page.on('pageerror',e=>errors.push(e.message));
   let authed=false,available=true,challenges=0,passkeys=[],feed={active:false,includeAmounts:false,createdAt:null,lastReadAt:null};const sent=[];
   const event=kind=>({id:kind,kind,occurredAt:'2026-12-29T10:00:00Z',device:'Chrome pe Linux'});
   await context.route('https://analytics.micutu.com/**',r=>r.abort());
   await context.route('**/api/**',async route=>{
    const req=route.request(),p=new URL(req.url()).pathname,method=req.method(),body=method==='POST'&&req.postData()?req.postDataJSON():null;let data={},status=200;
    const proven=()=>{if(body.currentPassword===proofWord&&(!mfa||body.code==='123456'))return true;status=400;data={title:'Parola curentă este incorectă.'};return false;};
    if(method!=='GET')sent.push(method+' '+p);
    if(p==='/api/auth/passkey/options')data={id:'sign-in',publicKey:{challenge:challenge(++challenges),timeout:60000,rpId:'localhost',allowCredentials:[],userVerification:'required'}};
    else if(p==='/api/auth/passkey'){
     const {credential}=body,answered=clientData(credential);assert.equal(body.id,'sign-in');assert.equal(answered.type,'webauthn.get');assert.equal(answered.challenge,challenge(challenges));
     for(const part of [credential.rawId,credential.response.authenticatorData,credential.response.signature,credential.response.userHandle])base64url(part);
     if(passkeys.some(k=>k.credential===credential.id)){authed=true;data={username,accountContext};}else{status=401;data={title:'Cheia de acces nu este valabilă.'};}
    }
    else if(p==='/api/auth/login'){authed=true;data={username,accountContext};}
    else if(p==='/api/auth/me'){if(authed)data={username,accountContext};else status=401;}
    else if(p==='/api/auth/refresh')status=401;
    else if(p==='/api/auth/logout'){authed=false;status=204;}
    else if(p==='/api/account/passkeys/options'){
     if(proven())data={id:'register',publicKey:{rp:{id:'localhost',name:'Expense Tracker'},user:{id:Buffer.from('synthetic-user').toString('base64url'),name:username,displayName:username},challenge:challenge(++challenges),pubKeyCredParams:[{type:'public-key',alg:-7}],timeout:60000,attestation:'none',
      authenticatorSelection:{residentKey:'required',requireResidentKey:true,userVerification:'required'},excludeCredentials:passkeys.map(k=>({type:'public-key',id:k.credential}))}};
    }
    else if(p==='/api/account/passkeys'&&method==='POST'){
     const {credential}=body,answered=clientData(credential);assert.equal(body.id,'register');assert.equal(answered.type,'webauthn.create');assert.equal(answered.challenge,challenge(challenges));assert.equal(answered.origin,origin);
     base64url(credential.response.attestationObject);assert.ok(Array.isArray(credential.response.transports));
     passkeys.push({id:'one',name:body.name||'Cheie de acces',createdAt:'2026-12-29T10:00:00Z',lastUsedAt:null,credential:credential.id});status=201;
    }
    else if(p==='/api/account/passkeys')data={available,items:passkeys.map(({credential,...shown})=>shown)};
    else if(p.startsWith('/api/account/passkeys/')){assert.equal(method,'DELETE');passkeys=passkeys.filter(k=>!p.endsWith('/'+k.id));status=204;}
    else if(p==='/api/account/calendar-feed'){
     if(method==='POST'){if(proven()){feed={active:true,includeAmounts:body.includeAmounts,createdAt:'2026-12-29T10:00:00Z',lastReadAt:null};data={path:'/api/calendar.ics?key='+key};}}
     else if(method==='DELETE'){feed={...feed,active:false};status=204;}else data=feed;
    }
    else if(p==='/api/account')data={username,email:'private@example.invalid',emailVerified:true,mfaEnabled:mfa};
    else if(p==='/api/account/mfa')data={enabled:mfa,available:true,recoveryCodesRemaining:mfa?10:0};
    else if(p==='/api/account/finance-tokens')data={available:true,tokens:[]};
    else if(p==='/api/account/sessions')data=[];
    else if(p==='/api/account/security-events')data=[...(passkeys.length?[event('PasskeyAdded')]:[]),...(feed.active?[event('CalendarLinkCreated')]:[])];
    else if(p.startsWith('/api/account/notifications'))data=defaults(p);
    else if(p==='/api/account/data')data={username,mfaEnabled:mfa,exportRetryAfterSeconds:0,subscriptions:0,budgets:0,goals:0,contributions:0,financeTokens:0};
    else if(p==='/api/subscriptions')data={items:[],total:0};
    else if(p==='/api/goals'||p==='/api/budgets')data=[];
    else if(p==='/api/transactions')data={items:[],total:0};
    else if(p==='/api/transactions/categories')data=[];
    else if(p==='/api/subscriptions/summary')data={byCurrency:[],totalSubscriptions:0,activeSubscriptions:0,dueThisWeek:0};
    else if(p==='/api/subscriptions/insights')data={forecast:[],upcoming:[],overdue:[],byCategory:[],savingsOpportunities:[]};
    else if(p==='/api/subscriptions/duplicates')data={checkedCount:0,groups:[]};
    else if(p==='/api/reports/calendar')data={month:new URL(req.url()).searchParams.get('month'),days:[]};
    await route.fulfill({status,contentType:'application/json',body:status===204?'':JSON.stringify(data)});
   });
   const button=(name,scope=page)=>scope.getByRole('button',{name,exact:true}),dialog=page.getByRole('dialog').last();
   const toast=text=>page.locator('.fixed[aria-live="polite"]').getByText(text,{exact:false}).first().waitFor();
   const quiet=()=>page.waitForFunction(()=>!document.querySelector('.fixed[aria-live="polite"]')?.textContent?.trim());

   // What search engines read about a public tool agrees with what people see.
   async function facts(name){
    equal(await page.locator('link[rel=canonical]').getAttribute('href'),'https://expenses.micutu.com/'+name);
    const graph=JSON.parse(await page.locator('script[type="application/ld+json"]').textContent())['@graph'];
    equal(graph.map(x=>x['@type']),['WebPage','BreadcrumbList','WebApplication','FAQPage']);equal(graph[0].url,'https://expenses.micutu.com/'+name);
    equal(await page.locator('#intrebari summary').allTextContents().then(all=>all.map(x=>x.replace(/\+\s*$/,'').trim())),graph.at(-1).mainEntity.map(q=>q.name));
   }
   // An address that does not exist, and the way back.
   equal((await page.goto(origin+'/nu/exista')).status(),404);equal(await page.locator('meta[name=robots]').getAttribute('content'),'noindex');
   await page.getByRole('heading',{level:1,name:'Pagina nu există',exact:true}).waitFor();equal(await page.evaluate(()=>document.documentElement.classList.contains('dark')),theme==='dark');
   await accessible(page,where+' 404');await page.getByRole('link',{name:'Calculator de abonamente',exact:true}).click();

   // The calculator has its own page. It works alone and carries the list to a new account.
   await page.getByRole('heading',{level:1,name:/^Calculator de abonamente/}).waitFor();
   await facts('calculator-abonamente');
   await accessible(page,where+' calculator');
   await page.getByLabel('Cost lunar în lei pentru Netflix').fill('100');await page.getByText('2.100,00',{exact:false}).first().waitFor();checks++;
   await button('Ține evidența lor').click();await page.getByRole('heading',{name:'Cont nou',exact:true}).waitFor();
   equal(new URL(page.url()).pathname+new URL(page.url()).hash,'/');equal(await page.evaluate(()=>JSON.parse(localStorage.calculator).length),3);

   // The 50/30/20 budget, on its own and next to a real month.
   await page.goto(origin+'/calculator-abonamente');await page.getByRole('link',{name:'Buget 50/30/20',exact:true}).click();await page.getByRole('heading',{level:1,name:'Buget 50/30/20: cum îți împarți salariul?',exact:true}).waitFor();await facts('buget-50-30-20');
   const saved=()=>page.locator('.mark').textContent();equal(await saved(),'1.000,00');await page.getByLabel('Venit net pe lună, în lei',{exact:true}).fill('6.200,50');equal(await saved(),'1.240,10');
   await button('60/30/10').click();equal([await saved(),await button('60/30/10').getAttribute('aria-pressed')],['620,05','true']);await accessible(page,where+' budget');
   await page.getByLabel('Nevoi acum',{exact:true}).fill('4000');equal(await page.getByText('lei mai mult decât câștigi',{exact:false}).count(),0);await page.getByLabel('Dorințe acum',{exact:true}).fill('2500');
   await page.getByText('Acum 4.000,00 lei, cu 279,70 lei peste plan.',{exact:true}).waitFor();await page.getByText('Cheltuiești cu 299,50 lei mai mult decât câștigi.',{exact:false}).waitFor();checks+=2;await accessible(page,where+' budget compared');
   await page.getByLabel('Venit net pe lună, în lei',{exact:true}).fill('abc');equal([await saved(),await page.getByText('Acum 4.000,00',{exact:false}).count()],['0,00',0]);

   // Every address of the sitemap is a page that names itself as the original.
   for(const [,address] of (await (await context.request.get(origin+'/sitemap.xml')).text()).matchAll(/<loc>([^<]+)<\/loc>/g)){const response=await context.request.get(origin+new URL(address).pathname);equal([response.status(),(await response.text()).includes('<link rel="canonical" href="'+address+'"')],[200,true],address);}

   // Without a device that holds a passkey the password works as before.
   await button('Prima dată? Creează un cont').isVisible().then(v=>equal(v,false));await page.goto(origin+'/');
   const cdp=await context.newCDPSession(page);await cdp.send('WebAuthn.enable');
   await cdp.send('WebAuthn.addVirtualAuthenticator',{options:{protocol:'ctap2',transport:'internal',hasResidentKey:true,hasUserVerification:true,isUserVerified:true,automaticPresenceSimulation:true}});
   await page.getByLabel('Username',{exact:true}).fill(username);await page.getByLabel('Parolă',{exact:true}).fill(proofWord);await button('Conectare').click();
   await page.getByRole('heading',{level:1,name:/^Bună, /}).waitFor();equal(sent.filter(x=>x.includes('passkey')),[]);

   // Adding one asks for the password again, and the code when two-step sign-in is on.
   const settings=async()=>{await button('Setări cont').click();return page.locator('section[aria-labelledby="passkeys-title"]');};
   let panel=await settings();await button('Adaugă o cheie de acces',panel).click();
   const prove=async(word,scope,label,code)=>{await scope.getByLabel(label,{exact:true}).fill(word);equal(await scope.getByLabel(code,{exact:true}).count(),mfa?1:0);if(mfa)await scope.getByLabel(code,{exact:true}).fill('123456');};
   await panel.getByLabel('Nume (opțional)',{exact:true}).fill('Telefon <img src=x onerror="window.__xss=1">');
   await prove('wrong',panel,'Parola pentru cheia de acces','Cod MFA pentru cheia de acces');await button('Continuă',panel).click();await panel.getByText('Parola curentă este incorectă.',{exact:true}).waitFor();
   if(mfa)equal(await panel.getByLabel('Cod MFA pentru cheia de acces',{exact:true}).inputValue(),'');equal(passkeys.length,0);
   await accessible(page,where+' passkey form','[role="dialog"]');
   await prove(proofWord,panel,'Parola pentru cheia de acces','Cod MFA pentru cheia de acces');await button('Continuă',panel).click();await toast('Cheie de acces adăugată');
   await panel.getByText('Telefon <img src=x',{exact:false}).first().waitFor();equal(await page.evaluate(()=>window.__xss),undefined);equal(passkeys.length,1);
   await dialog.getByText('Cheie de acces adăugată',{exact:true}).waitFor();checks++;
   await button('Adaugă o cheie de acces',panel).click();await prove(proofWord,panel,'Parola pentru cheia de acces','Cod MFA pentru cheia de acces');await button('Continuă',panel).click();
   await panel.getByText('Dispozitivul are deja o cheie de acces',{exact:false}).waitFor();equal(passkeys.length,1);
   await page.keyboard.press('Escape');await dialog.waitFor({state:'detached'});

   // It signs in without a user name, password or code.
   await signOut(page);await button('Intră cu o cheie de acces').click();await page.getByRole('heading',{level:1,name:/^Bună, /}).waitFor();checks++;

   // The calendar link: shown once, amounts only when asked for.
   await open(page,'Calendar');await button('Pune-l pe telefon').click();await button('Creează linkul',dialog).waitFor();
   equal(await dialog.getByRole('checkbox',{name:/Arată și sumele/}).isChecked(),false);await quiet();await accessible(page,where+' calendar form','[role="dialog"]');
   if(width===390)await dialog.getByRole('checkbox',{name:/Arată și sumele/}).check();
   await prove(proofWord,dialog,'Parola pentru calendar','Cod MFA pentru calendar');await button('Creează linkul',dialog).click();
   const address=origin+'/api/calendar.ics?key='+key;equal(await dialog.getByLabel('Linkul tău privat',{exact:true}).inputValue(),address);equal(feed.includeAmounts,width===390);
   equal(await dialog.getByRole('link',{name:'Deschide în calendar',exact:true}).getAttribute('href'),address.replace('http:','webcal:'));
   await button('Copiază linkul',dialog).click();await toast('Link copiat');equal(await page.evaluate(()=>navigator.clipboard.readText()),address);
   await quiet();await accessible(page,where+' calendar link','[role="dialog"]');
   await page.keyboard.press('Escape');await dialog.waitFor({state:'detached'});
   equal(await page.evaluate(key=>[localStorage,sessionStorage].some(s=>JSON.stringify(s).includes(key)),key),false);
   feed.lastReadAt='2026-12-29T11:00:00Z';await button('Pune-l pe telefon').click();await dialog.getByText('Ultima citire',{exact:false}).waitFor();equal(await dialog.getByLabel('Linkul tău privat',{exact:true}).count(),0);
   await button('Oprește linkul',dialog).click();await toast('Linkul nu mai funcționează');await button('Creează linkul',dialog).waitFor();equal(feed.active,false);await page.keyboard.press('Escape');await dialog.waitFor({state:'detached'});

   // A removed passkey stays on the device, but it no longer opens the account.
   panel=await settings();await button('Șterge cheia '+passkeys[0].name,panel).click();equal(passkeys.length,1);await button('Confirmă ștergerea',panel).click();await toast('Cheie de acces ștearsă');equal(passkeys.length,0);
   await page.keyboard.press('Escape');await dialog.waitFor({state:'detached'});await signOut(page);
   await button('Intră cu o cheie de acces').click();await page.getByText('Cheia de acces nu este valabilă.',{exact:true}).waitFor();equal(authed,false);

   // A server without the setting, and a browser without WebAuthn, leave everything else in place.
   available=false;await page.getByLabel('Username',{exact:true}).fill(username);await page.getByLabel('Parolă',{exact:true}).fill(proofWord);await button('Conectare').click();await page.getByRole('heading',{level:1,name:'Calendar',exact:true}).waitFor(); // Back where the person was.
   
   panel=await settings();await panel.getByText('Cheile de acces nu sunt disponibile momentan.',{exact:true}).waitFor();equal(await button('Adaugă o cheie de acces',panel).count(),0);
   authed=false;const old=await context.newPage();await old.addInitScript(()=>{delete window.PublicKeyCredential;});await old.goto(origin+'/');await old.getByRole('button',{name:'Conectare',exact:true}).waitFor();equal(await old.getByRole('button',{name:'Intră cu o cheie de acces',exact:true}).count(),0);
   equal(errors,[]);await context.close();
  }
  console.log('PASS: '+checks+' access assertions: optional passkeys, private calendar link, public tools, 404 page, mobile and WCAG');
 }finally{await browser.close();server.closeAllConnections();await new Promise(resolve=>server.close(resolve));}
})().catch(error=>{console.error(error);process.exitCode=1;});
