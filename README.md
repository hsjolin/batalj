# Batalj - The winner takes it all.

Competition tracking app. The app (webapp, API, MongoDB) runs on a
customer's Raspberry Pi; a central proxy server provides the public entry
point, per-customer WireGuard VPNs, load balancing and automatic updates.

## Repository layout

| Path | Description |
|---|---|
| `webapp/` | React 18 + Vite frontend (React Router loaders/actions) |
| `backend-dotnet/` | ASP.NET Core API (.NET 10) + MongoDB |

The proxy ([Lingonberry](https://github.com/hsjolin/lingonberry)) lives in
its own repository, together with the RPi agent, the SD card setup script
and the testing/simulation docs — Batalj devices connect to it with an
app token, and it forwards public traffic to the Raspberry Pis over
per-customer WireGuard VPNs.

## Quick start (development)

```bash
# MongoDB
docker compose -f docker-compose.dev.yml up -d

# Backend (http://localhost:3000)
dotnet run --project backend-dotnet/src/Batalj.Api

# Webapp (http://localhost:5173)
cd webapp && npm install && npm run dev
```
