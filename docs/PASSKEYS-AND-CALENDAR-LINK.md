# Passkeys and the calendar link

Both are optional. An account without them works exactly as before, and the password always stays valid.

## Passkeys

A passkey signs in with the fingerprint, face or PIN of a device. The server asks for user verification every time, so
a passkey is already two factors and the TOTP code is not requested.

| Request | Purpose |
|---|---|
| `GET /api/account/passkeys` | `{ available, items }`; names and dates only |
| `POST /api/account/passkeys/options` | Starts a registration. Needs the password, and a code when MFA is on |
| `POST /api/account/passkeys` | Finishes it: `{ id, name, credential }` |
| `DELETE /api/account/passkeys/{id}` | Removes one |
| `POST /api/auth/passkey/options` | Starts a sign-in. The answer is the same for everybody and names no account |
| `POST /api/auth/passkey` | Finishes it: `{ id, credential }` |

- `Passkeys__Origin` turns the feature on. It is the exact public address, `https://` without a path. A value that
  cannot work stops the start of the API. Passkeys belong to the host name; after a change people use their password.
- A challenge is stored in the database, lasts five minutes and is accepted once.
- The signature counter is checked: an answer that goes backwards is refused as a possible copy.
- An account may have ten passkeys. Adding and removing one appears in the security activity; adding one also sends an
  alert by email.
- A password reset by email removes all passkeys, because it is the way back into an account somebody else has entered.
  A normal password change keeps them.

## Calendar link

`GET /api/calendar.ics?key=...` gives upcoming payments, the end of trials and goal deadlines to any calendar
application that can subscribe to an address. It covers 12 months and at most 2,000 events.

- Whoever has the link can read the calendar, so creating one needs the password, and a code when MFA is on.
- Amounts are left out unless the person asks for them.
- The key has 256 random bits. Only its SHA-256 hash is stored, so the link is shown once. A new link replaces the old one.
- The key is in the query string and must not reach the logs: the API logs paths only, and Nginx has a separate location
  for this address without access and error logs.
- A wrong, replaced or stopped key gets `404`. Requests are limited per address.
- A password reset by email stops the link. The date of the last read is shown in the application.

Calendar applications decide how often they read the address; for Google Calendar it can take several hours.

## Data

The migration `AddPasskeysAndCalendarFeeds` only adds the tables `Passkeys`, `PasskeyChallenges` and `CalendarFeeds`.
The previous release ignores them, so it can be started again without a database change. The account archive lists the
passkeys and the state of the link without credentials or keys, and deleting the account deletes both.
