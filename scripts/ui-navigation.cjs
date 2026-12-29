'use strict';
// Steps shared by the browser suites. Each one uses the controls a person would use at that width.
const assert = require('node:assert/strict');
const wide = page => (page.viewportSize()?.width ?? 1280) >= 1024;
const bar = page => page.getByRole('navigation', { name: wide(page) ? 'Navigare principală' : 'Navigare mobilă', exact: true });
async function more(page) {
 await bar(page).getByRole('button', { name: 'Mai mult', exact: true }).click();
 return page.getByRole('dialog', { name: 'Mai mult', exact: true });
}
/** Opens a view from the menu and waits for its heading. */
async function open(page, name) {
 const link = { name, exact: true };
 if (wide(page) || ['Acasă', 'Cheltuieli', 'Abonamente'].includes(name)) await bar(page).getByRole('link', link).click();
 else { const sheet = await more(page); await sheet.getByRole('link', link).click(); await sheet.waitFor({ state: 'detached' }); }
 await page.getByRole('heading', { level: 1, name: name === 'Acasă' ? /^Bună, / : name, exact: true }).waitFor();
}
async function signOut(page) {
 const place = wide(page) ? bar(page) : await more(page);
 await place.getByRole('button', { name: 'Ieșire', exact: true }).click();
}
/** Unfolds the actions of a subscription in the list. */
async function details(page, name) {
 const button = page.getByRole('button', { name: `Detalii ${name}`, exact: true });
 await button.click(); assert.equal(await button.getAttribute('aria-expanded'), 'true');
}
/**
 * Waits until the settings have loaded again, for use before an audit. A control that becomes disabled in the middle
 * of one is read as enabled and measured with its faded colour; disabled controls have no contrast requirement.
 */
const settled = page => page.waitForFunction(() => ![...document.querySelectorAll('[role="dialog"] button:disabled')]
 .some(button => button.textContent.trim() === 'Reîncarcă preferințele'));
module.exports = { open, signOut, details, settled };
