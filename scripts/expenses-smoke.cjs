'use strict';
// Expenses, payments, import, calendar, reports and the public calculator against a small in-memory API.
const http = require('node:http'), fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const notificationFixture = require('./notification-fixture.cjs');
const { open, signOut } = require('./ui-navigation.cjs');
const deps = path.resolve(__dirname, '../expense-tracker-ui'), root = path.join(deps, 'dist');
const { chromium } = require(require.resolve('playwright', { paths: [deps] }));
const AxeBuilder = require(require.resolve('@axe-core/playwright', { paths: [deps] })).default;
const screenshots = path.resolve(__dirname, '../.artifacts/screenshots');
fs.mkdirSync(screenshots, { recursive: true });
const day = (offset = 0) => { const value = new Date(); value.setUTCDate(value.getUTCDate() + offset); return value.toISOString().slice(0, 10); };
const literal = '<img src=x onerror="window.__entryXss=true">', context64 = 'A'.repeat(64);
const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;
const types = { '.js': 'application/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.woff2': 'font/woff2', '.html': 'text/html; charset=utf-8', '.webmanifest': 'application/manifest+json' };

function api(state) {
 const version = () => `11111111-1111-1111-1111-${String(++state.revision).padStart(12, '0')}`;
 const totals = list => [...new Set(list.map(e => e.currency + e.kind))].map(key => { const same = list.filter(e => e.currency + e.kind === key); return { currency: same[0].currency, kind: same[0].kind, amount: same.reduce((s, e) => s + e.amount, 0), count: same.length }; });
 return async route => {
  const request = route.request(), url = new URL(request.url()), p = url.pathname, method = request.method();
  const body = ['POST', 'PUT'].includes(method) && request.postData() ? request.postDataJSON() : null;
  let data = {}, status = 200;
  // Exchange rates are the same for everybody; everything else belongs to one account.
  if (!p.startsWith('/api/auth') && !p.startsWith('/api/subscriptions/rates')) assert.equal(request.headers()['x-account-context'], context64, `${method} ${p} is bound to the account`);
  if (p === '/api/auth/me') { if (state.signedIn) data = { username: 'ana', accountContext: context64 }; else status = 401; }
  else if (p === '/api/auth/refresh') status = 401;
  else if (p === '/api/auth/logout') { state.signedIn = false; status = 204; }
  else if (p === '/api/transactions' && method === 'GET') {
   const q = Object.fromEntries(url.searchParams); state.queries.push(q);
   const found = state.entries.filter(e => (!q.month || e.occurredOn.startsWith(q.month)) && (!q.kind || e.kind === q.kind) && (!q.category || e.category === q.category) && (!q.search || e.title.toLowerCase().includes(q.search.toLowerCase())))
    .sort((a, b) => b.occurredOn.localeCompare(a.occurredOn));
   const skip = Number(q.skip ?? 0); data = { items: found.slice(skip, skip + Number(q.take ?? 50)), total: found.length, totals: totals(found) };
  } else if (p === '/api/transactions' && method === 'POST') {
   assert.match(body.id, uuid); state.keys.push(body.id);
   const saved = state.entries.find(e => e.id === body.id);
   if (saved) data = saved;
   else { data = { ...body, subscriptionId: null, version: version(), createdAt: new Date().toISOString() }; state.entries.push(data); status = 201; }
   if (state.loseAnswer) { state.loseAnswer = false; status = 503; data = { title: 'Răspuns pierdut.' }; }
  } else if (p === '/api/transactions/categories') data = [...new Map(state.entries.map(e => [e.category + e.kind, { category: e.category, kind: e.kind, count: 1 }])).values()];
  else if (p === '/api/transactions/import') {
   const known = new Set(state.entries.map(e => [e.occurredOn, e.title, e.amount, e.kind].join('|')));
   const fresh = body.items.filter(e => !known.has([e.occurredOn, e.title, e.amount, e.kind].join('|')));
   fresh.forEach((e, i) => state.entries.push({ note: '', ...e, id: `00000000-0000-0000-0000-${String(state.entries.length + i).padStart(12, '0')}`, subscriptionId: null, version: version() }));
   data = { imported: fresh.length, skipped: body.items.length - fresh.length };
  } else if (p === '/api/transactions/export') { await route.fulfill({ status: 200, contentType: 'text/csv', body: 'Data,Descriere\n' }); return; }
  else if (/^\/api\/transactions\/[^/]+$/.test(p)) {
   const entry = state.entries.find(e => e.id === p.split('/').at(-1));
   const sent = method === 'DELETE' ? url.searchParams.get('version') : body.version;
   if (!entry) status = 404;
   else if (sent !== entry.version) { status = 409; data = { title: 'Tranzacția s-a schimbat între timp.' }; }
   else if (method === 'DELETE') { state.entries = state.entries.filter(e => e !== entry); status = 204; }
   else { Object.assign(entry, body, { version: version() }); data = entry; }
  } else if (p === '/api/subscriptions' && method === 'POST') { state.subscriptions.push(body); data = { ...body, id: `sub-${state.subscriptions.length}` }; status = 201; }
  else if (p === '/api/subscriptions') data = { items: [], total: 0 };
  else if (/\/payments$/.test(p)) { state.payments.push(body); data = { transaction: {}, nextBillingDate: day(30) }; }
  else if (/\/skip$/.test(p)) { state.skips.push(body); data = { nextBillingDate: day(30) }; }
  else if (p === '/api/subscriptions/summary') data = { byCurrency: [{ currency: 'RON', activeCount: 1, monthlyTotal: 55.99, yearlyTotal: 671.88 }], totalSubscriptions: 1, activeSubscriptions: 1, dueThisWeek: 1 };
  else if (p === '/api/subscriptions/insights') data = { forecast: [], byCategory: [], savingsOpportunities: [], overdueCount: 1, overdue: [{ id: 'sub-old', name: 'iCloud', cost: 2.99, currency: 'EUR', date: day(-2) }], upcoming: [{ id: 'sub-netflix', name: 'Netflix', cost: 55.99, currency: 'RON', category: 'Streaming', date: day(1) }] };
  else if (p === '/api/subscriptions/duplicates') data = { checkedCount: 0, groups: [] };
  else if (p === '/api/subscriptions/rates/status') data = { rates: { RON: 1, EUR: .2 }, source: 'fallback' };
  else if (p === '/api/budgets') data = [{ id: 'budget', currency: 'RON', category: '', monthlyLimit: 5000, spentThisMonth: 1000, dueThisMonth: 55.99, version: version() }];
  else if (p === '/api/goals') data = [];
  else if (p === '/api/reports/month') {
   const month = url.searchParams.get('month'); state.reports.push(month);
   const one = (currency, expense) => ({ currency, expense, income: 6000, expenseCount: 3, previousExpense: 800, previousIncome: 6000,
    byCategory: [{ category: 'Mâncare', amount: expense * .75, previousAmount: 500, count: 2 }, { category: literal, amount: expense * .25, previousAmount: 0, count: 1 }],
    byDay: [{ date: `${month}-01`, expense, income: 0 }], top: [{ title: literal, amount: expense, count: 1 }],
    trend: Array.from({ length: 12 }, (_, i) => ({ month: `2026-${String(i + 1).padStart(2, '0')}`, expense: 100 * i, income: 200 })) });
   data = { month, asOfDate: day(), isPartial: month === day().slice(0, 7), currencies: [one('RON', 1000), one('EUR', 120)] };
  } else if (p === '/api/reports/calendar') {
   const month = url.searchParams.get('month');
   data = { month, asOfDate: day(), truncated: false, events: month === day().slice(0, 7) ? [{ date: day(), type: 'due', title: literal, amount: 55.99, currency: 'RON', id: 'a' }, { date: day(), type: 'expense', title: 'Piață', amount: 20, currency: 'RON', id: 'b' }] : [] };
  } else if (p === '/api/account') data = { username: 'ana', email: 'ana@example.invalid', emailVerified: true, createdAt: new Date().toISOString() };
  else if (p === '/api/account/mfa') data = { enabled: false, available: true, recoveryCodesRemaining: 0, pendingSetupId: null };
  else if (p.startsWith('/api/account/notifications')) data = notificationFixture(p);
  else if (p === '/api/account/finance-tokens') data = { available: true, tokens: state.passwordChanged ? [] : [{ id: 't', createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 864e5).toISOString() }] };
  else if (p === '/api/account/change-password') { assert.deepEqual(body, { currentPassword: 'parola-veche-1', newPassword: 'parola-noua-22' }); state.passwordChanged = true; }
  else if (p === '/api/account/sessions') data = [{ id: 's', isCurrent: true, device: 'Firefox · Linux', startedAt: new Date().toISOString(), createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 864e5).toISOString() }, ...(state.passwordChanged ? [] : [{ id: 'other', isCurrent: false, device: 'Chrome · Windows', startedAt: new Date().toISOString(), createdAt: new Date().toISOString(), expiresAt: new Date(Date.now() + 864e5).toISOString() }])];
  else if (p === '/api/account/security-events') data = [...(state.passwordChanged ? [{ id: 'e0', kind: 'PasswordChanged', device: '', occurredAt: new Date().toISOString() }] : []), { id: 'e1', kind: 'NewBrowserSignIn', device: 'Firefox · Linux', occurredAt: new Date().toISOString() }, { id: 'e2', kind: 'SomethingAddedLater', device: '', occurredAt: new Date().toISOString() }];
  await route.fulfill({ status, contentType: 'application/json', body: status === 204 ? '' : JSON.stringify(data) });
 };
}

(async () => {
 const server = http.createServer((request, response) => {
  const pathname = new URL(request.url, 'http://localhost').pathname, file = path.resolve(root, '.' + (pathname === '/' ? '/index.html' : pathname));
  if (!file.startsWith(root + path.sep)) { response.writeHead(404).end(); return; }
  fs.readFile(file, (error, data) => { if (error) { response.writeHead(404).end(); return; } response.setHeader('Content-Type', types[path.extname(file)] ?? 'application/octet-stream'); response.end(data); });
 });
 await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
 const browser = await chromium.launch({ headless: true }); let checks = 0;
 const same = (actual, expected, message) => { assert.deepEqual(actual, expected, message); checks++; };
 try {
  // Without JavaScript: the text, the questions and every file the page refers to.
  const base = `http://127.0.0.1:${server.address().port}`, plain = await browser.newContext({ javaScriptEnabled: false }), reader = await plain.newPage();
  await reader.route('https://analytics.micutu.com/**', route => route.abort());
  await reader.goto(base);
  await reader.getByRole('heading', { level: 1, name: /^Afli unde/ }).waitFor();
  await reader.getByRole('heading', { name: 'Cât te costă abonamentele într-un an?' }).waitFor();
  const facts = JSON.parse(await reader.locator('script[type="application/ld+json"]').textContent())['@graph'];
  const faq = facts.find(item => item['@type'] === 'FAQPage').mainEntity.map(q => q.name);
  same(await reader.locator('#intrebari summary').evaluateAll(list => list.map(e => e.firstChild.textContent)), faq);
  const manifest = JSON.parse(fs.readFileSync(path.join(root, 'manifest.webmanifest'), 'utf8'));
  const linked = await reader.locator('head link[href^="/"], head script[src^="/"], meta[property="og:image"]').evaluateAll(list => list.map(e => new URL(e.href || e.src || e.content).pathname));
  for (const file of [...linked, ...manifest.icons.map(icon => icon.src), '/robots.txt', '/sitemap.xml']) assert.ok(fs.statSync(path.join(root, file)).size > 0, file);
  checks++; await plain.close();

  // Offline: the page opens from the cache, says what is wrong and never stores anything from the API.
  const travelling = await browser.newContext(), traveller = await travelling.newPage(), online = { signedIn: true, revision: 0, entries: [], keys: [], queries: [], reports: [], subscriptions: [], payments: [], skips: [] };
  await travelling.route('https://analytics.micutu.com/**', route => route.abort()); await travelling.route('**/api/**', api(online));
  await traveller.goto(base); await traveller.getByRole('heading', { name: 'Bună, ana.', exact: true }).waitFor();
  // Not serviceWorker.ready: it waits forever when the worker could not be loaded, and evaluate has no time limit.
  await traveller.waitForFunction(() => navigator.serviceWorker.getRegistration().then(found => found?.active?.state === 'activated'));
  await traveller.reload(); await traveller.getByRole('heading', { name: 'Bună, ana.', exact: true }).waitFor(); await traveller.waitForLoadState('networkidle');
  await travelling.unroute('**/api/**'); await travelling.route('**/api/**', route => route.abort('internetdisconnected')); await travelling.setOffline(true); await traveller.reload();
  await traveller.getByRole('heading', { name: 'Nu ne putem conecta', exact: true }).waitFor(); checks++;
  const stored = await traveller.evaluate(async () => (await Promise.all((await caches.keys()).map(async key => (await (await caches.open(key)).keys()).map(r => new URL(r.url).pathname)))).flat());
  assert.ok(stored.includes('/') && stored.every(name => name === '/' || name.startsWith('/assets/')), stored.join()); checks++;
  await travelling.unroute('**/api/**'); await travelling.route('**/api/**', api(online)); await travelling.setOffline(false);
  await traveller.getByRole('heading', { name: 'Bună, ana.', exact: true }).waitFor(); checks++;
  await travelling.close();

  const widths = (process.env.EXPENSE_UI_WIDTHS ?? '1440,390,320').split(',').map(Number), themes = (process.env.EXPENSE_UI_THEMES ?? 'light,dark').split(',');
  for (const width of widths) for (const theme of themes) {
   const origin = `http://127.0.0.1:${server.address().port}`, where = `${width}/${theme}`;
   const context = await browser.newContext({ viewport: { width, height: 900 }, serviceWorkers: 'block', reducedMotion: 'reduce' });
   await context.addInitScript(value => localStorage.setItem('theme', value), theme);
   const state = { signedIn: false, revision: 0, entries: [], keys: [], queries: [], reports: [], subscriptions: [], payments: [], skips: [], loseAnswer: false };
   await context.route('https://analytics.micutu.com/**', route => route.abort());
   await context.route('**/api/**', api(state));
   const page = await context.newPage(), errors = []; page.on('pageerror', e => errors.push(e.message)); page.setDefaultTimeout(15000);
   const dialog = page.getByRole('dialog'), toastText = text => page.locator('.fixed[aria-live="polite"]').getByText(text, { exact: true });
   const inspect = async name => {
    await page.waitForLoadState('networkidle');
    same(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false, `${name} overflows at ${where}`);
    const audit = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze();
    same(audit.violations.map(v => ({ id: v.id, nodes: v.nodes.map(n => [n.target, n.failureSummary]) })), [], `${name} axe at ${where}`);
    await page.screenshot({ path: path.join(screenshots, `${name}-${width}-${theme}.png`), fullPage: true });
   };

   // Public page: the calculator works before signing in and hands its list over to registration.
   await page.goto(origin);
   const calculator = page.locator('#calculator');
   await calculator.getByText('1.380,00', { exact: true }).waitFor();
   await calculator.getByLabel('Cost lunar în lei pentru Netflix', { exact: true }).fill('55,99');
   await calculator.getByText('1.571,88', { exact: true }).waitFor(); checks++;
   await calculator.getByRole('button', { name: 'Scoate Digi', exact: true }).click();
   await calculator.getByRole('button', { name: 'Disney+', exact: true }).click();
   await calculator.getByLabel('Cost lunar în lei pentru Disney+', { exact: true }).fill('29.99'); checks++;
   await inspect('landing');
   await calculator.getByRole('button', { name: 'Ține evidența lor', exact: true }).click();
   await page.getByRole('heading', { name: 'Cont nou', exact: true }).waitFor();
   same(await page.evaluate(() => document.activeElement?.id), 'login-username');
   state.signedIn = true; await page.reload();
   await page.getByRole('heading', { name: 'Ai ales 3 abonamente în calculator', exact: true }).waitFor();
   await page.getByRole('button', { name: 'Adaugă-le în cont', exact: true }).click();
   await page.getByRole('heading', { level: 1, name: 'Abonamente', exact: true }).waitFor();
   same(state.subscriptions.map(s => [s.name, s.cost, s.currency]), [['Netflix', 55.99, 'RON'], ['Spotify', 30, 'RON'], ['Disney+', 29.99, 'RON']]);
   same(await page.evaluate(() => localStorage.getItem('calculator')), null);

   // One line of text becomes an expense. A lost answer is retried with the same key.
   await open(page, 'Acasă');
   const quick = page.getByLabel('Notează rapid', { exact: true });
   await quick.fill('cafea 12,50 ieri');
   await page.locator('#quick-add-preview').getByText('12,50 RON', { exact: true }).waitFor(); checks++;
   state.loseAnswer = true; await quick.press('Enter');
   await page.getByText('Răspuns pierdut.', { exact: true }).waitFor();
   same(await quick.inputValue(), 'cafea 12,50 ieri');
   await quick.press('Enter'); await toastText('Cafea: 12,50 RON.').waitFor();
   same([state.keys.length, new Set(state.keys).size, state.entries.length], [2, 1, 1]);
   same([state.entries[0].amount, state.entries[0].occurredOn, state.entries[0].category, state.entries[0].kind], [12.5, day(-1), 'Restaurante', 'Expense']);
   await page.getByRole('button', { name: 'Anulează', exact: true }).click();
   await toastText('Am șters „Cafea”.').waitFor(); same(state.entries.length, 0);

   // A payment records the billing date that was on screen, so it cannot be applied twice.
   await page.getByRole('button', { name: 'Plătit Netflix', exact: true }).click();
   await dialog.getByLabel('Sumă plătită (RON)', { exact: true }).fill('60,00');
   await dialog.getByRole('button', { name: 'Înregistrează plata', exact: true }).click(); await dialog.waitFor({ state: 'detached' });
   same({ ...state.payments[0], id: uuid.test(state.payments[0].id) }, { id: true, expectedNextBillingDate: day(1), paidOn: day(), amount: 60 });
   await page.getByRole('button', { name: 'Plătit iCloud', exact: true }).click();
   await dialog.getByRole('button', { name: 'Sari peste', exact: true }).click(); await dialog.waitFor({ state: 'detached' });
   same(state.skips, [{ expectedNextBillingDate: day(-2) }]);

   // The form: keyboard shortcut, validation, conflict, deletion that can be taken back.
   await open(page, 'Cheltuieli');
   await page.keyboard.press('n'); await dialog.waitFor();
   same(await page.evaluate(() => document.activeElement?.closest('label')?.firstChild.textContent), 'Sumă');
   await dialog.getByLabel('Sumă', { exact: true }).fill('0'); await dialog.getByLabel('Descriere', { exact: true }).fill(literal);
   await dialog.getByRole('button', { name: 'Adaugă', exact: true }).click();
   await dialog.getByRole('alert').waitFor(); same(state.entries.length, 0);
   await dialog.getByLabel('Sumă', { exact: true }).fill('1.234,50');
   await dialog.getByRole('button', { name: 'Transport', exact: true }).click();
   await dialog.getByRole('button', { name: 'Adaugă', exact: true }).click(); await dialog.waitFor({ state: 'detached' });
   same([state.entries[0].amount, state.entries[0].category], [1234.5, 'Transport']);
   const row = page.getByRole('button', { name: literal, exact: false });
   await row.waitFor(); same(await page.evaluate(() => window.__entryXss), undefined);
   await row.click(); state.entries[0].version = 'changed-elsewhere';
   await dialog.getByLabel('Sumă', { exact: true }).fill('99'); await dialog.getByRole('button', { name: 'Salvează', exact: true }).click();
   await dialog.getByText('Tranzacția s-a schimbat între timp.', { exact: true }).waitFor();
   same([await dialog.getByLabel('Sumă', { exact: true }).inputValue(), state.entries[0].amount], ['99', 1234.5]);
   await page.keyboard.press('Escape'); await dialog.waitFor({ state: 'detached' });
   await page.reload(); await row.click(); await dialog.getByRole('button', { name: 'Șterge', exact: true }).click(); await dialog.waitFor({ state: 'detached' });
   await page.getByRole('button', { name: 'Anulează ștergerea', exact: true }).click();
   await row.waitFor(); same([state.entries.length, state.entries[0].amount], [1, 1234.5]);

   // A Romanian bank statement in Windows-1250; the second import adds nothing.
   const statement = Buffer.from('Data tranzactiei;Detalii;Suma\r\n01.11.2026;Pia\xfe\xe3 central\xe3;-45,20\r\n02.11.2026;Salariu;5.400,00\r\n03.11.2026;f\xe3r\xe3 sum\xe3;\r\n', 'latin1');
   for (const expected of ['2 tranzacții adăugate.', '0 tranzacții adăugate.']) {
    await page.getByRole('button', { name: 'Importă', exact: true }).click();
    await dialog.locator('input[type=file]').setInputFiles({ name: 'extras.csv', mimeType: 'text/csv', buffer: statement });
    await dialog.getByText('Piață centrală', { exact: false }).waitFor();
    await dialog.getByText('1 rând nu poate fi citit', { exact: true }).waitFor();
    await dialog.getByRole('button', { name: 'Importă 2 tranzacții', exact: true }).click();
    await dialog.getByText(expected, { exact: true }).waitFor(); checks++;
    await page.keyboard.press('Escape'); await dialog.waitFor({ state: 'detached' });
   }
   same(state.entries.filter(e => e.occurredOn.startsWith('2026-11')).map(e => [e.kind, e.title, e.amount, e.occurredOn]), [['Expense', 'Piață centrală', 45.2, '2026-11-01'], ['Income', 'Salariu', 5400, '2026-11-02']]);
   await page.getByLabel('Arată toate lunile', { exact: true }).check();
   await page.getByRole('button', { name: 'Venituri', exact: true }).click();
   await page.getByRole('button', { name: /^Salariu/ }).waitFor(); await row.waitFor({ state: 'detached' });
   same([state.queries.at(-1).kind, state.queries.at(-1).month], ['Income', undefined]);
   const exported = page.waitForEvent('download'); await page.getByRole('button', { name: 'Exportă', exact: true }).click();
   same((await exported).suggestedFilename(), 'tranzactii_toate.csv');
   await page.getByRole('button', { name: 'Toate', exact: true }).click(); await row.waitFor();
   await inspect('expenses');

   // Calendar: today is selected, the arrows move by day, other months load on demand.
   await open(page, 'Calendar');
   const today = page.locator(`[data-day="${day()}"]`); await page.getByText('De plătit', { exact: true }).waitFor();
   same([await today.getAttribute('aria-pressed'), await today.getAttribute('aria-current')], ['true', 'date']);
   const neighbour = day(1).startsWith(day().slice(0, 7)) ? ['ArrowRight', day(1)] : ['ArrowLeft', day(-1)];
   await today.focus(); await page.keyboard.press(neighbour[0]);
   same(await page.evaluate(() => document.activeElement?.dataset.day), neighbour[1]);
   await page.getByText('Nimic în ziua aceasta.', { exact: true }).waitFor(); await today.click();
   await inspect('calendar');

   // Reports: the figures are available as text, and the previous month is requested by its own key.
   await open(page, 'Rapoarte');
   await page.getByText('1.000,00', { exact: true }).waitFor();
   await page.getByRole('button', { name: 'EUR', exact: true }).click(); await page.getByText('120,00', { exact: true }).waitFor(); checks++;
   await page.getByText('Vezi cifrele în tabel', { exact: true }).last().click();
   same(await page.locator('table').last().getByRole('row').count(), 13);
   await inspect('reports');
   const before = state.reports.length; await page.getByRole('button', { name: 'Luna anterioară', exact: true }).click();
   await page.waitForFunction(() => document.querySelector('main')?.textContent.includes('Luna aceasta'));
   assert.ok(state.reports.length > before && state.reports.at(-1) < day().slice(0, 7)); checks++;
   same(await page.evaluate(() => window.__entryXss), undefined);

   // Command palette and home.
   await page.keyboard.press('Control+k'); await dialog.waitFor();
   await page.keyboard.type('acasa'); await page.keyboard.press('Enter');
   await page.getByRole('heading', { level: 1, name: 'Bună, ana.', exact: true }).waitFor(); checks++;
   await page.waitForFunction(() => !document.querySelector('.fixed[aria-live="polite"]')?.textContent?.trim());
   await inspect('home');

   // Security activity: known events are named, later ones do not break the list.
   await page.getByRole('button', { name: 'Setări cont', exact: true }).click();
   await dialog.getByText('Conectare dintr-un browser nou', { exact: true }).waitFor();
   await dialog.getByText('Eveniment de securitate', { exact: true }).waitFor();
   await dialog.getByText('Firefox · Linux (acesta)', { exact: true }).waitFor(); checks += 3;
   // A new password revokes the other devices and the Finance tokens, and the open dialog shows it.
   const finance = dialog.getByRole('list', { name: 'Tokenuri Finance active' }), other = dialog.getByText('Chrome · Windows', { exact: true });
   await finance.waitFor(); await other.waitFor();
   await dialog.getByLabel('Parola curentă pentru schimbarea parolei').fill('parola-veche-1'); await dialog.getByLabel('Parola nouă', { exact: true }).fill('parola-noua-22');
   await dialog.getByRole('button', { name: 'Schimbă parola', exact: true }).click();
   await dialog.getByText('Parolă schimbată', { exact: true }).waitFor(); await other.waitFor({ state: 'detached' }); await finance.waitFor({ state: 'detached' }); checks++;
   await page.keyboard.press('Escape'); await dialog.waitFor({ state: 'detached' });

   await signOut(page); await page.getByRole('button', { name: 'Conectare', exact: true }).waitFor();
   same(await page.getByText('Salariu', { exact: true }).count(), 0);
   same(await page.evaluate(text => JSON.stringify(localStorage).includes(text), 'Salariu'), false);
   same(errors, []);
   await context.close();
  }
  console.log(`PASS: ${checks} expense assertions at ${widths.join('/')} px in ${themes.join('/')}: calculator, quick entry, retries, conflicts, undo, bank import, payments, calendar, reports, security activity and WCAG`);
 } finally { await browser.close(); server.closeAllConnections(); await new Promise(resolve => server.close(resolve)); }
})().catch(error => { console.error(error); process.exitCode = 1; });
