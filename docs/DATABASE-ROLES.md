# Database roles

| Role | Used by | Rights | Login |
|---|---|---|---|
| `POSTGRES_USER` (bootstrap superuser) | administration, `pg_dumpall` | everything | no password; only from inside the database container |
| `expense_owner` | migrations (`.env.migrate`) | owns the tables, changes the schema | password |
| `expense_app` | the API (`.env`) | reads and changes rows; no DDL, no migration history, deletion receipts are append-only | password |
| `expense_backup` | `scripts/backup-db.sh`, release dumps | read only | no password; only from inside the database container |

`docker/postgres/roles.sql` defines the roles. It holds no passwords and can run again at any time.
The release script runs it after each migration, so new tables get the same limits.

## New installation, or a database that still runs as the superuser

```bash
scripts/setup-database-roles.py apply        # roles, new passwords, .env and .env.migrate
docker compose run --rm migrate              # new installation only
docker compose exec -T db sh -c 'psql -q -U "$POSTGRES_USER" -d "$POSTGRES_DB"' < docker/postgres/roles.sql
docker compose up -d --no-build db api
scripts/setup-database-roles.py close-admin  # refuses while anything else uses the network login
```

## Rotate the passwords

Run `apply`, recreate the API, then check `/health`. Until the API is recreated its open
connections keep working, but new ones fail, so do both steps together.

## Recovery

An administrator with Docker access always gets in without a password:
`docker compose exec db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'`.
If `.env` or `.env.migrate` is lost, run `apply` again. There is no password to restore.
