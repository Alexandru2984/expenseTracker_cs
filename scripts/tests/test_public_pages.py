import importlib.util
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('expense_deployment', ROOT / 'scripts/deploy-finance-integration.py')
deployment = importlib.util.module_from_spec(spec)
spec.loader.exec_module(deployment)

BEFORE = """server {
    # Static files
    location / {
        root /releases/old/public;
        index index.html;
        try_files $uri $uri/ /index.html;
        gzip on;
    }
    location /api/ {
        proxy_pass http://127.0.0.1:8098/api/;
        proxy_set_header CF-Connecting-IP "";
    }
}
"""


class PublicPageTests(unittest.TestCase):
    def location(self, config, name):
        return re.search(r'location ' + re.escape(name) + r' \{([^{}]*)\}', config)[1]

    def test_unknown_addresses_are_not_answered_with_the_public_page(self):
        config = deployment.with_public_pages(BEFORE, '/releases/new/public')
        static = self.location(config, '/')
        self.assertIn('try_files $uri $uri/index.html =404;', static)
        self.assertIn('error_page 404 /404.html;', static)
        self.assertNotIn('/index.html;\n        gzip', static.replace('$uri/index.html =404', ''))
        self.assertEqual(1, static.count('try_files'))
        self.assertIn('gzip on;', static)

    def test_private_calendar_address_is_not_logged_and_keeps_the_proxy_settings(self):
        calendar = self.location(deployment.with_public_pages(BEFORE, '/releases/new/public'), '= /api/calendar.ics')
        self.assertIn('access_log off;', calendar)
        self.assertIn('error_log /dev/null emerg;', calendar)
        self.assertIn('proxy_pass http://127.0.0.1:8098;', calendar)
        self.assertIn('proxy_set_header CF-Connecting-IP "";', calendar)

    def test_a_later_release_replaces_the_managed_block(self):
        first = deployment.with_public_pages(BEFORE, '/releases/one/public')
        self.assertEqual(first, deployment.with_public_pages(first, '/releases/one/public'))
        second = deployment.with_public_pages(first, '/releases/two/public')
        self.assertNotIn('/releases/one/', second)
        self.assertEqual(1, second.count('location = /manifest.webmanifest'))

    def test_the_reference_vhost_is_up_to_date(self):
        reference = (ROOT / 'ops/nginx-expenses.conf').read_text()
        public = re.search(r'root (\S+/public);', reference)[1]
        self.assertEqual(reference, deployment.with_public_pages(deployment.with_security_headers(reference), public))

    def test_an_unexpected_vhost_stops_the_deployment(self):
        for broken in (BEFORE.replace('location / {', 'location /app {'), BEFORE.replace('location /api/ {', 'location /v1/ {')):
            with self.assertRaises(RuntimeError): deployment.with_public_pages(broken, '/releases/new/public')


if __name__ == '__main__': unittest.main()
