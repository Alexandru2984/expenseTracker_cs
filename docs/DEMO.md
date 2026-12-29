# The demo

`/demo` opens the application with a year of invented expenses, so people can try it before they register. It is a
separate page that search engines are asked not to index.

## How it works

`src/demo.js` mounts the same `WorkspaceView` as the real application and replaces the axios adapter before the first
request. The adapter answers from memory:

| File | Role |
| --- | --- |
| `src/demo/data.js` | One year of data that ends today. The same day always gives the same amounts. |
| `src/demo/server.js` | The routes and calculations of the API that the workspace uses. |
| `src/demo/adapter.js` | Connects the two to axios. |

- No request reaches `/api`, even when somebody is signed in to a real account in the same browser.
- Changes stay in memory and are gone after a reload. Only the theme and the last used currency are remembered.
- Account settings, sign-out, the private calendar link and the import and export of subscriptions are hidden,
  because they need an account. A list made in the public calculator is kept for the real account.

## Changing a calculation

The demo repeats the rules of `LedgerReport`, `SubscriptionInsights`, `SubscriptionSchedule`, `GoalProgress`,
`BudgetsController` and `SubscriptionsController`. Change both sides together and add the expected numbers to
`tests/demo.test.js`.

## Tests

`npm run test:unit` checks the calculations and the invented data on different days of the year. `npm run test:demo`
opens the built page in a browser and fails on any request to the API.
