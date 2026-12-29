'use strict';
// The public demo: the real workspace over invented data. Any request to the API fails the suite.
const http = require('node:http'), fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const deps = path.resolve(__dirname, '../expense-tracker-ui'), root = path.join(deps, 'dist');
const { chromium } = require(require.resolve('playwright', { paths: [deps] }));
const AxeBuilder = require(require.resolve('@axe-core/playwright', { paths: [deps] })).default;
const { open, details } = require('./ui-navigation.cjs');
const types = { '.js': 'application/javascript', '.css': 'text/css', '.svg': 'image/svg+xml', '.woff2': 'font/woff2' };
const views = ['Acasă', 'Cheltuieli', 'Abonamente', 'Calendar', 'Planificare', 'Rapoarte'];
(async () => {
 const asked = [];
 const server = http.createServer((req, res) => {
  const pathname = new URL(req.url, 'http://localhost').pathname, file = path.resolve(root, '.' + pathname);
  if (pathname.startsWith('/api')) asked.push(`${req.method} ${pathname}`);
  const found = file.startsWith(root) && [file, path.join(file, 'index.html')].find(name => fs.existsSync(name) && fs.statSync(name).isFile());
  res.writeHead(found ? 200 : 404, { 'Content-Type': types[path.extname(found || '')] ?? 'text/html; charset=utf-8' }).end(fs.readFileSync(found || path.join(root, '404.html')));
 });
 await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
 const origin = `http://127.0.0.1:${server.address().port}`, browser = await chromium.launch({ headless: true }); let checks = 0;
 const equal = (actual, expected, message) => { assert.deepEqual(actual, expected, message); checks++; };
 try {
  for (const width of (process.env.EXPENSE_UI_WIDTHS ?? '1440,390,320').split(',').map(Number)) for (const theme of ['light', 'dark']) {
   const where = `${width}/${theme}`, context = await browser.newContext({ viewport: { width, height: 900 }, serviceWorkers: 'block', reducedMotion: 'reduce' });
   // Somebody who has a real account and a list from the calculator: the demo touches neither.
   await context.addInitScript(theme => { if (!localStorage.theme) { localStorage.setItem('theme', theme); localStorage.setItem('returning', '1'); localStorage.setItem('calculator', '[{"name":"Netflix","amount":40}]'); } }, theme);
   await context.route('https://analytics.micutu.com/**', route => route.abort());
   const page = await context.newPage(), errors = []; page.setDefaultTimeout(10_000); page.on('pageerror', e => errors.push(e.message));
   const button = (name, scope = page) => scope.getByRole('button', { name, exact: true }), dialog = page.getByRole('dialog').last();
   const toast = text => page.locator('.fixed[aria-live="polite"]').getByText(text, { exact: false }).first().waitFor();
   const heading = name => page.getByRole('heading', { level: 1, name, exact: typeof name === 'string' }).waitFor();
   const spent = () => page.locator('#month-title + p .mark').textContent();
   async function accessible(place) {
    const audit = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze();
    equal(audit.violations.map(v => ({ id: v.id, targets: v.nodes.map(n => n.target) })), [], `${where} ${place}`);
    equal(await page.evaluate(() => document.documentElement.scrollWidth > innerWidth), false, `${where} ${place} overflows`);
   }
   await page.goto(`${origin}/demo`); await heading(/^Bună, Ana/);
   equal(await page.locator('meta[name=robots]').getAttribute('content'), 'noindex,follow');
   for (const view of views) {
    await open(page, view); await page.getByText('Datele sunt inventate.', { exact: true }).waitFor();
    equal(await page.getByRole('alert').count(), 0, `${where} ${view}`);
    await page.waitForLoadState('networkidle'); await accessible(view);
   }
   // Nothing that needs an account is offered.
   for (const name of ['Setări cont', 'Ieșire']) equal(await button(name).count(), 0, name);
   await open(page, 'Calendar'); equal(await button('Pune-l pe telefon').count(), 0);
   await open(page, 'Abonamente'); equal(await button('Exportă CSV').count(), 0);

   // Everything else works: an expense, a payment, a new price, a budget.
   await open(page, 'Acasă'); equal(await page.getByText('în calculator', { exact: false }).count(), 0);
   const before = await spent();
   await page.getByLabel('Notează rapid').fill('taxi 1000 lei'); await page.keyboard.press('Enter'); await toast('Taxi: 1.000,00 RON');
   await page.waitForFunction(old => document.querySelector('#month-title + p .mark').textContent !== old, before); checks++;
   await button('Plătit Digi').click(); await button('Înregistrează plata', dialog).click(); await toast('Plata pentru Digi'); await dialog.waitFor({ state: 'detached' });
   await page.getByText('Scadență trecută', { exact: false }).waitFor({ state: 'detached' }); checks++;
   await open(page, 'Abonamente'); await details(page, 'Netflix'); await button('Editează Netflix').click();
   await dialog.getByLabel('Cost', { exact: true }).fill('70.5'); await button('Salvează modificările', dialog).click(); await toast('Abonament actualizat');
   await button('Istoric preț Netflix').click(); await dialog.getByText('2 modificări înregistrate', { exact: false }).waitFor(); checks++; await page.keyboard.press('Escape');
   await open(page, 'Planificare'); await page.getByLabel('Categorie', { exact: true }).first().fill('Mâncare'); await page.getByLabel('Limită pe lună', { exact: true }).fill('1000'); await button('Creează buget').click();
   await page.getByRole('heading', { name: 'Mâncare', exact: true }).waitFor(); checks++;
   await open(page, 'Cheltuieli'); const [file] = await Promise.all([page.waitForEvent('download'), button('Exportă').click()]);
   const csv = fs.readFileSync(await file.path(), 'utf8'); equal([csv.startsWith('\ufeffDate,Kind,Title'), /Expense,"Taxi",1000\.00,RON,"Transport"/.test(csv)], [true, true]);

   // A session that ends in another tab leaves the demo open, with its changes.
   await open(page, 'Acasă'); const now = await spent();
   await page.evaluate(() => window.dispatchEvent(new Event('auth:boundary'))); await heading(/^Bună, Ana/); await page.waitForFunction(value => document.querySelector('#month-title + p .mark').textContent === value, now); checks++;

   // A reload starts again, and nothing was written over what belongs to the real account.
   await page.reload(); await heading(/^Bună, Ana/); await page.waitForFunction(value => document.querySelector('#month-title + p .mark').textContent === value, before); checks++;
   equal(await page.evaluate(() => [localStorage.returning, localStorage.calculator, JSON.stringify(localStorage).includes('Taxi')]), ['1', '[{"name":"Netflix","amount":40}]', false]);
   equal(asked, [], 'The demo asked the API'); equal(errors, []);

   // The way in and the way out.
   await page.getByRole('link', { name: 'Creează cont gratuit', exact: true }).click(); await page.getByRole('heading', { name: 'Cont nou', exact: true }).waitFor(); checks++;
   await page.getByRole('link', { name: 'Încearcă demo-ul, fără cont', exact: true }).click(); await heading(/^Bună, Ana/); checks++;
   asked.length = 0; await context.close();
  }
  // Without JavaScript the page says what it needs.
  const context = await browser.newContext({ javaScriptEnabled: false }), page = await context.newPage(); await page.route('https://analytics.micutu.com/**', route => route.abort());
  await page.goto(`${origin}/demo`); await page.getByRole('heading', { level: 1, name: 'Se deschide demo-ul', exact: true }).waitFor(); equal(/are nevoie de JavaScript/.test(await page.locator('noscript p').innerText()), true); checks++; await context.close();
  console.log(`PASS: ${checks} demo assertions: invented data, no API requests, changes, mobile and WCAG`);
 } finally { await browser.close(); server.closeAllConnections(); await new Promise(resolve => server.close(resolve)); }
})().catch(error => { console.error(error); process.exitCode = 1; });
