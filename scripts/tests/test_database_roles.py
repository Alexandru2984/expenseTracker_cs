import importlib.util
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('db_roles', ROOT / 'scripts/setup-database-roles.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class DatabaseRoleTests(unittest.TestCase):
    def test_replaces_only_the_credentials(self):
        for key in ('Username', 'User Id', 'UID'):
            result = module.with_credentials(f'Host=db;Port=5432;Database=x;{key}=old;Password="a;b";Pooling=true', 'expense_app', 'new')
            self.assertEqual(result, 'Host=db;Port=5432;Database=x;Pooling=true;Username=expense_app;Password=new')

    def test_rejects_a_connection_without_a_host(self):
        with self.assertRaises(ValueError):
            module.with_credentials('Database=x;Username=old;Password=old', 'expense_app', 'new')

    def test_changes_one_setting_and_refuses_duplicates(self):
        text = 'A=1\nPOSTGRES_PASSWORD=old\nB=2\n'
        self.assertEqual(module.replace_setting(text, 'POSTGRES_PASSWORD', r'n\1w'), 'A=1\nPOSTGRES_PASSWORD=n\\1w\nB=2\n')
        with self.assertRaises(ValueError):
            module.replace_setting(text + 'POSTGRES_PASSWORD=again\n', 'POSTGRES_PASSWORD', 'new')

    def test_roles_file_holds_no_password(self):
        sql = (ROOT / 'docker/postgres/roles.sql').read_text()
        self.assertEqual(sql.count('PASSWORD'), 1)
        self.assertIn('expense_backup NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD NULL', sql)


if __name__ == '__main__':
    unittest.main()
