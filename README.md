# Batalj - The winner takes it all.

Competition tracking app. The app (webapp, API, MongoDB) runs on a
customer's Raspberry Pi; a central proxy server provides the public entry
point, per-customer WireGuard VPNs, load balancing and automatic updates.

## Repository layout

| Path | Description |
|---|---|
| `webapp/` | React 18 + Vite frontend (React Router loaders/actions) |
| `backend-dotnet/` | ASP.NET Core API (.NET 10) + MongoDB |
| `proxy-server/` | Proxy: admin API, YARP forwarding, WireGuard VPN provisioning, Caddy |
| `rpi-agent/` | Raspberry Pi agent: self-provisioning VPN, MongoDB replica set, commands |
| `scripts/setup-rpi.cs` | SD card setup script (flashes a provisioned Raspberry Pi) |
| `scripts/rpi-compose.yml` | The Batalj stack that runs on each Raspberry Pi |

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
