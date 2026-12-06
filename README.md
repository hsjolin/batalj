# Batalj - The winner takes it all.

Competition tracking app. The app (webapp, API, MongoDB) runs on a
customer's Raspberry Pi; a central proxy server provides the public entry
point, per-customer WireGuard VPNs, load balancing and automatic updates.

## Repository layout

| Path | Description |
|---|---|
| `webapp/` | React 18 + Vite frontend (React Router loaders/actions) |
| `backend-dotnet/` | ASP.NET Core API (.NET 10) + MongoDB |
| `rpi-agent/` | Raspberry Pi agent: self-provisioning VPN, MongoDB replica set, commands |
| `scripts/setup-rpi.cs` | SD card setup script (flashes a provisioned Raspberry Pi) |
| `scripts/batalj-deployment.yml` | Deployment YAML to upload to the proxy for Batalj apps |

The proxy ([Lingonberry](https://github.com/hsjolin/lingonberry)) lives in
its own repository — Batalj devices connect to it with an app token, and
it forwards public traffic to the Raspberry Pis over per-customer
WireGuard VPNs.

## Documentation

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — how the system works
  (VPN model, proxy, agent, device lifecycle, MongoDB replication)
- [docs/TESTING.md](docs/TESTING.md) — step-by-step guide for running the
  proxy on your computer and testing with a real Raspberry Pi

## Quick start (development)

```bash
# MongoDB
docker compose -f docker-compose.dev.yml up -d

# Backend (http://localhost:3000)
dotnet run --project backend-dotnet/src/Batalj.Api

# Webapp (http://localhost:5173)
cd webapp && npm install && npm run dev
```

Local production build: `./deploy.sh prod build` (app on
http://localhost:7701).
