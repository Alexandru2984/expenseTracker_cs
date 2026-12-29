# Deploy Guide — Expense Tracker

## Fluxul verificat pentru acest VPS

După commitul etapei verificate, construiește ambele artefacte din același HEAD:

```bash
EXPENSE_REVISION=$(git rev-parse HEAD)
docker build --build-arg VCS_REF="$EXPENSE_REVISION" \
  -t "expensetracker_cs-api:release-$EXPENSE_REVISION" ./ExpenseTracker.Api
npm --prefix expense-tracker-ui ci --ignore-scripts
npm --prefix expense-tracker-ui run build
sudo python3 scripts/deploy-finance-integration.py \
  --image "expensetracker_cs-api:release-$EXPENSE_REVISION"
```

Scriptul refuză surse necomise sau artefacte cu alt commit, verifică backupul prin
restaurare izolată și lansează numai API/UI, fără migrație ori restart PostgreSQL.
Politicile din `ops/security-headers-*.conf` sunt copiate în vhostul aplicației;
snippet-urile shared ale altor site-uri rămân neschimbate. Include verificarea
health, export anonim, headere și robots/sitemap, cu rollback la eșec.

Pentru o etapă care include migrații revizuite, adaugă explicit `--migrate` la
comanda scriptului. Fără acest flag, o migrație în așteptare oprește lansarea.
Scriptul restaurează mai întâi backupul fără rețea publică, aplică bundle-ul de
două ori pentru a verifica idempotenta și verifică citirea schemei cu imaginile
API veche și nouă. Abia apoi aplică migrarea forward pe baza activă, înainte de
schimbarea API-ului. PostgreSQL nu se repornește. Istoricul din DB trebuie să fie
un prefix al migrațiilor din commit; downgrade-ul automat este refuzat.
Un lock privat permite o singură lansare a aplicației la un moment dat. Bundle-ul
rulează cu filesystem read-only și extrage fișierele necesare într-un tmpfs privat.

La succes, scriptul scrie atomic `docker-compose.override.yml` cu ID-ul imuabil al
imaginii API. Fișierul este gestionat de deployment și exclus din Git; un
`docker compose up` obișnuit folosește astfel aceeași imagine. Pin-ul nu intră în
`.env`, pentru a nu modifica configurația containerului PostgreSQL. Un override
personal sau un symlink este refuzat înainte de modificarea producției; scriptul
nu îl suprascrie. Starea anterioară este păstrată în backup și restaurată la eșec.
Comenzile cu `-f` explicit pot ocoli încărcarea implicită; pentru producție se
folosește fluxul verificat, fără rebuild direct peste tagul implicit.

Imediat înainte de migrare/activare se verifică din nou containerele, istoricul
migrațiilor, configurația și sursa. O schimbare concurentă oprește lansarea, pentru
a reface backupul din noua stare. Verificările locale ale pin-ului sunt:
`python3 -m unittest discover -s scripts/tests -v`.

Rollbackul aplicației păstrează coloanele aditive; nu rulează Down și nu
restaurează automat date peste modificările utilizatorilor. Folosește acest flux
doar pentru migrații compatibile cu versiunea veche, după revizuirea DDL-ului.

SDK-ul acestui proiect este .NET 10. Pe hostul actual există separat la
`/home/micu/.local/share/finance-dotnet/dotnet`; executabilul implicit al hostului
este încă .NET 8 pentru alte aplicații. Build-ul Docker folosește propriul SDK 10.

Secțiunile următoare descriu și instalarea generică Docker Compose.

Ghid pentru deployment pe un VPS Linux cu Docker și Nginx (host).

## Cerințe preliminare

- VPS Linux cu Docker Engine ≥ 24 și Docker Compose CLI (plugin `compose`)
- Un domeniu cu DNS-ul `A` setat pe IP-ul VPS-ului (ex: `expenses.micutu.com`)
- Nginx instalat pe sistemul gazdă (host)
- Porturile 80 și 443 deschise în firewall-ul host-ului

---

## 1. Pregătire server

```bash
# Instalează Docker (Ubuntu/Debian)
curl -fsSL https://get.docker.com | sh
sudo usermod -aG docker $USER

# Instalează Nginx (Ubuntu/Debian)
sudo apt update && sudo apt install nginx certbot python3-certbot-nginx -y
```

---

## 2. Clonează repo-ul

```bash
git clone https://github.com/Alexandru2984/expenseTracker_cs.git
cd expenseTracker_cs
```

---

## 3. Configurează variabilele de mediu

```bash
cp .env.example .env
nano .env
```

Completează toate valorile din `.env`:

| Variabilă | Descriere |
|---|---|
| `ConnectionStrings__DefaultConnection` | String de conexiune PostgreSQL (host=db) |
| `Jwt__Secret` | Cheie secretă JWT (min 32 caractere, `openssl rand -hex 32`) |
| `Cors__AllowedOrigins` | Lasă gol (frontend e same-origin prin Nginx) |
| `AllowedHosts` | Domeniul real și `localhost`, separate prin `;` (ex. `expenses.micutu.com;localhost`) |
| `Passkeys__Origin` | Opțional: adresa publică exactă (ex. `https://expenses.micutu.com`). Fără ea, cheile de acces sunt oprite |
| `Auth__AllowRegistration` | `true` cât îți creezi conturile, apoi `false` |
| `Smtp__Host` / `Smtp__Port` / `Smtp__User` / `Smtp__Password` / `Smtp__From` | SMTP mailcow pentru emailuri de verificare/reset |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `POSTGRES_DB` / `POSTGRES_USER` / `POSTGRES_PASSWORD` | Credențiale PostgreSQL |

> Lista completă și comentată este în `.env.example`.

### Email (mailcow)

Creează mailbox-ul expeditor via API-ul mailcow, apoi pune credențialele în `.env`:

```bash
MAILCOW_HOST=https://mail.micutu.com MAILCOW_API_KEY=xxxxxxxx \
  ./scripts/provision-mailbox.sh noreply micutu.com 'ParolaPuternica!'
```

---

## 4. Pornire containere

### 4.1 Prima rulare — migrații baza de date

Creează rolurile bazei de date și rulează migrația EF Core (vezi `docs/DATABASE-ROLES.md`):

```bash
docker compose up -d --wait db
scripts/setup-database-roles.py apply
docker compose run --rm migrate
```

### 4.2 Construire UI și pornire servicii

```bash
docker compose up -d ui-builder  # Construiește activele statice în ./frontend_dist
docker compose up -d
```

---

## 5. Configurează Nginx (Host)

Creează o configurație în `/etc/nginx/sites-available/expenses.micutu.com`:

```nginx
# ── Cloudflare real client IP ────────────────────────────────────────────────
# Restore the visitor IP from CF-Connecting-IP so logs + rate limiting are
# correct. Keep this list updated from https://www.cloudflare.com/ips/
# (or include /etc/nginx/cloudflare-ips.conf). IMPORTANT: also firewall the
# origin so it ONLY accepts traffic from Cloudflare — otherwise CF-Connecting-IP
# can be spoofed by hitting the origin directly.
set_real_ip_from 173.245.48.0/20;
set_real_ip_from 103.21.244.0/22;
# … (restul intervalelor Cloudflare)
real_ip_header CF-Connecting-IP;

server {
    listen 80;
    server_name expenses.micutu.com;

    # Note: the API port is 8098 in docker-compose (was 8080). Match yours.
    set $api http://127.0.0.1:8098;

    # Security headers for the static SPA (the API sets its own).
    add_header X-Frame-Options "DENY" always;
    add_header X-Content-Type-Options "nosniff" always;
    add_header Referrer-Policy "no-referrer" always;
    add_header Strict-Transport-Security "max-age=31536000; includeSubDomains" always;

    # Frontend statice
    location / {
        root /calea/catre/expenseTracker_cs/frontend_dist;
        index index.html;
        try_files $uri $uri/index.html =404;
        error_page 404 /404.html;
    }

    # Adresa calendarului privat conține cheia: nu trebuie să ajungă în loguri.
    location = /api/calendar.ics {
        access_log off;
        error_log /dev/null emerg;
        proxy_pass $api;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header CF-Connecting-IP "";
    }

    # API Proxy
    location /api/ {
        proxy_pass $api/api/;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header CF-Connecting-IP "";
    }

    # Health check
    location /health {
        proxy_pass $api/health;
    }
}
```

> CSP-ul SPA-ului este emis exclusiv prin headere HTTP în Nginx, cu nonce per
> răspuns pentru compatibilitatea cu scripturile injectate de Cloudflare. Aplică
> politicile distincte din `ops/security-headers-spa.conf` și
> `ops/security-headers-api.conf` prin fluxul verificat de la începutul ghidului.
> Nu adăuga o politică meta sau unsafe-inline în script-src.

Activează site-ul și instalează SSL:

```bash
sudo ln -s /etc/nginx/sites-available/expenses.micutu.com /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d expenses.micutu.com
```

---

## 6. Update aplicație

```bash
git pull
docker compose build
docker compose run --rm migrate   # dacă există migrații noi
docker compose up -d ui-builder
docker compose up -d api
```

---

## 7. Logs

```bash
docker compose logs -f api     # Log-uri API (Serilog)
docker compose logs -f db      # Log-uri PostgreSQL
sudo tail -f /var/log/nginx/access.log # Log-uri Nginx host
```
