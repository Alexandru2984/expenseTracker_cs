#!/usr/bin/env python3
"""Create the least-privilege database roles and give the API and migrations new passwords.

    scripts/setup-database-roles.py apply        roles, grants and new passwords; writes .env and .env.migrate
    docker compose up -d --no-deps --no-build api
    scripts/setup-database-roles.py close-admin  removes the superuser password after the API uses its own role

Passwords go to PostgreSQL over standard input and to private files. They are never printed.
Running `apply` again rotates both passwords.
"""
import argparse
import os
from pathlib import Path
import re
import secrets
import shlex
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
CONNECTION = 'ConnectionStrings__DefaultConnection'
PASSWORDS = ('expense_app', 'expense_owner')


def with_credentials(connection, user, password):
    """Replace only the user and password; keep every other connection setting."""
    lexer = shlex.shlex(connection, posix=True)
    lexer.whitespace = ';'
    lexer.whitespace_split = True
    lexer.commenters = ''
    kept = [part for part in lexer if '=' in part and part.split('=', 1)[0].strip().lower()
            not in ('username', 'user name', 'user id', 'userid', 'user', 'uid', 'password', 'pwd')]
    if not any(part.split('=', 1)[0].strip().lower() == 'host' for part in kept):
        raise ValueError('The connection string has no host')
    return ';'.join(kept + ['Username=' + user, 'Password=' + password])


def read_setting(text, name):
    values = re.findall(r'^' + re.escape(name) + r'=(.*)$', text, flags=re.M)
    if len(values) != 1:
        raise ValueError('Expected exactly one ' + name)
    value = values[0].strip()
    return value[1:-1] if len(value) > 1 and value[0] == value[-1] and value[0] in '"\'' else value


def replace_setting(text, name, value):
    read_setting(text, name)
    return re.sub(r'^' + re.escape(name) + r'=.*$', lambda _: name + '=' + value, text, flags=re.M)


def write_private(path, text, like=None):
    with tempfile.NamedTemporaryFile(dir=path.parent, prefix='.env.new-', delete=False) as handle:
        temporary = Path(handle.name)
        try:
            handle.write(text.encode())
            handle.flush()
            os.fsync(handle.fileno())
            os.fchmod(handle.fileno(), 0o600)
            if like is not None and os.geteuid() == 0:
                os.fchown(handle.fileno(), like.stat().st_uid, like.stat().st_gid)
            os.replace(temporary, path)
        finally:
            temporary.unlink(missing_ok=True)


def psql(sql, *, user='"$POSTGRES_USER"', options='', password=None):
    """Run SQL inside the database container. Errors never echo the statement."""
    command = 'exec psql -X -q -At -v ON_ERROR_STOP=1 ' + options + ' -U ' + user + ' -d "$POSTGRES_DB"'
    if password is not None:
        # First input line is the password: it stays out of arguments and of the container environment.
        command = 'IFS= read -r PGPASSWORD; export PGPASSWORD; ' + command
        sql = password + '\n' + sql
    result = subprocess.run(['docker', 'compose', 'exec', '-T', 'db', 'sh', '-c', command],
                            cwd=ROOT, input=sql, text=True, capture_output=True)
    if result.returncode:
        raise RuntimeError('Database command failed: ' + result.stderr.strip().splitlines()[0][:200]
                           if result.stderr.strip() and password is None and 'PASSWORD' not in sql
                           else 'Database command failed')
    return result.stdout.strip()


def verify_login(user, password):
    """Log in over the network address, where a password is required."""
    if psql('SELECT current_user;', user=user, options='-h "$(hostname -i)"', password=password) != user:
        raise RuntimeError('Login check failed for ' + user)


def apply():
    env = ROOT / '.env'
    text = env.read_text()
    connection = read_setting(text, CONNECTION)
    new = {role: secrets.token_urlsafe(36) for role in PASSWORDS}
    psql((ROOT / 'docker/postgres/roles.sql').read_text())
    psql("SET log_statement = 'none'; SET log_min_error_statement = 'panic';\nBEGIN;\n"
         + ''.join("ALTER ROLE %s PASSWORD '%s';\n" % item for item in new.items()) + 'COMMIT;\n')
    for role, password in new.items():
        verify_login(role, password)
    write_private(ROOT / '.env.migrate',
                  CONNECTION + '=' + with_credentials(connection, 'expense_owner', new['expense_owner']) + '\n', like=env)
    text = replace_setting(text, CONNECTION, with_credentials(connection, 'expense_app', new['expense_app']))
    # Only an empty volume uses this value, and close-admin then removes that password too.
    text = replace_setting(text, 'POSTGRES_PASSWORD', secrets.token_urlsafe(36))
    write_private(env, text, like=env)
    print('Roles ready, both logins checked. Recreate the API, check it, then run close-admin.')


def close_admin():
    users = psql("SELECT DISTINCT usename FROM pg_stat_activity WHERE client_addr IS NOT NULL;").splitlines()
    if users != ['expense_app']:
        raise SystemExit('The API must be connected as expense_app, and nothing else over the network; found: '
                         + (', '.join(users) or 'no connection'))
    psql('ALTER ROLE CURRENT_USER PASSWORD NULL;')
    print('The superuser has no password: it is reachable only from inside the database container.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('action', choices=('apply', 'close-admin'))
    os.umask(0o077)
    {'apply': apply, 'close-admin': close_admin}[parser.parse_args().action]()
