# Expenses and payments

One table, `Ledger`, holds expenses and income. A subscription payment is an ordinary expense that also remembers the
subscription, so every total comes from the same rows. Amounts in different currencies are never added together.

## Rules

- An account may keep 20,000 entries. Amounts go up to 1,000,000 with two decimals; dates may not be in the future.
- The browser creates the entry id. Sending the same entry again after a lost answer returns the saved one instead of
  adding a second. The same id with other data gets `409`.
- `PUT` and `DELETE` need the version that was read. An outdated one gets `409` and changes nothing.
- Deleting a subscription keeps the expenses recorded for it.

## Paying a subscription

`POST /api/subscriptions/{id}/payments` takes `{ id, expectedNextBillingDate, paidOn, amount }`. The expense and the new
due date are saved in one transaction. If the due date has already moved, the answer is `409`, so a payment cannot be
applied to the next period by accident. `POST /api/subscriptions/{id}/skip` moves the date without an expense.

With `autoRecord` on, a worker does this every 15 minutes for due subscriptions, at most 24 periods at once. The entry
id is derived from the subscription and the due date, which keeps a repeated run from recording it twice. Turning it on
requires a due date of today or later, because an older one would invent payments. Nothing is ever paid at the provider.

## Bank statements

The browser reads the file (CSV up to 5 MB and 10,000 rows, UTF-8 or Windows-1250), suggests the columns and shows what
will be saved. Only confirmed rows are sent, in groups that fit the request limit. The server compares date, text,
amount, kind and currency with the saved entries and skips what is already there. An interrupted import can be repeated.

`GET /api/transactions/export` returns the filtered list as CSV. It answers `413` instead of a shortened file above
5 MB. Cells that a spreadsheet would run as a formula are escaped.

## Reports

`GET /api/reports/month?month=YYYY-MM` returns one section per currency: totals, categories, days, largest titles and
the last twelve months. For the current month the previous one is cut at the same day, and `isPartial` says so.
`GET /api/reports/calendar` combines due and overdue payments, trials, goals and entries; `truncated` marks a month with
more events than it returns.

Budgets use the same data: what was spent this month plus what active subscriptions still have due in it.
