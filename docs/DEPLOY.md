# Deploying SmartERP live

This hosts the **whole functional app** — Angular SPA, YARP gateway, Identity + HR
services, SQL Server and RabbitMQ — on a single Docker host, using
[`docker-compose.prod.yml`](../docker-compose.prod.yml). Unlike
[`docker-compose.yml`](../docker-compose.yml) (which targets your laptop's SQL Server),
the prod file brings its **own** database, so there is no host setup.

Verified end to end locally: fresh SQL container → `db-init` creates `Erp` + the app
login → EF migrations → demo users seeded → login + `/api/users` + HR summary all return
real data.

---

## What you need

| | |
| --- | --- |
| A Docker host | **x86-64 (amd64)**, **~4 GB RAM** (SQL Server alone wants ~2 GB) |
| Open inbound ports | `80` (web) and `5000` (gateway) |
| Docker + Compose v2 | `curl -fsSL https://get.docker.com \| sh` on Ubuntu |

> **Architecture matters.** SQL Server has **no ARM64 Linux image**, so ARM hosts
> (Oracle Ampere Always-Free, AWS Graviton, Raspberry Pi) **cannot run this stack**.
> Use an amd64 VM.

---

## 1. Get the images

GitHub Actions publishes them to GHCR on every push to `main`
([`publish-images.yml`](../.github/workflows/publish-images.yml)):

```
ghcr.io/souvikparua/erp-software/{identity,hr,gateway,web}:latest
```

After the first workflow run, make each package **Public** once
(GitHub → your profile → Packages → package → Package settings → Change visibility),
so the server can pull without logging in.

## 2. Configure

On the server, grab the two files (or `git clone` the repo) and set the secrets:

```bash
cp .env.prod.example .env.prod
# edit .env.prod: strong SA/app/rabbit passwords, a 32+ byte JWT key, and the PUBLIC urls.
#   PUBLIC_WEB_ORIGIN=http://YOUR_SERVER_IP
#   PUBLIC_API_BASE_URL=http://YOUR_SERVER_IP:5000
```

Generate strong values:

```bash
openssl rand -base64 48   # JWT_SIGNING_KEY
openssl rand -base64 24   # each password (avoid ; and = — they break SQL conn strings)
```

## 3. Launch

```bash
docker compose -f docker-compose.prod.yml --env-file .env.prod pull
docker compose -f docker-compose.prod.yml --env-file .env.prod up -d
```

Open the firewall for `80` and `5000` (cloud security group **and** host `ufw`).

## 4. Verify

```bash
curl -s -X POST http://YOUR_SERVER_IP:5000/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"userNameOrEmail":"admin","password":"SmartERP@2026"}'
```

Then open `http://YOUR_SERVER_IP` and sign in.

**Demo accounts** (all share `SEED_DEMO_PASSWORD`): `admin`, `hr.manager`, `sales.exec`,
`inventory.officer`, `employee`. Sign in as `employee` to show the role split — the
sidebar drops Users & Roles and `/api/users` returns 403.

---

## Provider quick-starts

### Azure for Students (recommended — $100 credit, no card)

```bash
az login
az group create -n smarterp -l centralindia
az vm create -g smarterp -n smarterp-vm \
  --image Ubuntu2204 --size Standard_B2s \
  --admin-username azureuser --generate-ssh-keys
az vm open-port -g smarterp -n smarterp-vm --port 80  --priority 900
az vm open-port -g smarterp -n smarterp-vm --port 5000 --priority 901
# ssh in, install Docker, then steps 2–4 above.
```

`Standard_B2s` (2 vCPU / 4 GB) fits the stack and runs ~free on the student credit.

### Any other amd64 VM (DigitalOcean, Hetzner, AWS Lightsail, …)

A 4 GB droplet/instance with Docker. Same steps 2–4. Expect ~$20–40/mo (or free credits).

---

## Adding HTTPS + a domain (optional, recommended for a real demo)

Put a reverse proxy in front that terminates TLS and serves both web and gateway under
one domain. The simplest is **Caddy** (automatic Let's Encrypt):

```
app.example.com {
    handle /api/* { reverse_proxy gateway:8080 }
    handle        { reverse_proxy web:8080 }
}
```

Then set `PUBLIC_WEB_ORIGIN=https://app.example.com` and
`PUBLIC_API_BASE_URL=https://app.example.com`, and you no longer need to expose 5000.

---

## Hosting the frontend on Vercel instead (optional)

The web container already serves the SPA, so Vercel is not required. If you want the UI
on Vercel's CDN: point Vercel at `client/smarterp-web`, build with
`npm run build:prod`, output `dist/smarterp-web/browser`, add an SPA rewrite to
`/index.html`, and generate `assets/config.js` at build time with
`apiBaseUrl = <your gateway URL>`. The backend above still has to run somewhere.
