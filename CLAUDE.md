# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Batalj is a competition tracking app ("The winner takes it all"). It uses a .NET 10 backend API, a React/Vite frontend, and MongoDB. The app runs on customers' Raspberry Pi devices; the public proxy ([Lingonberry](https://github.com/hsjolin/lingonberry), WireGuard VPNs + YARP) lives in its own repository. This repo contains the webapp, backend, the Raspberry Pi agent (`rpi-agent/`) and the SD card setup script (`scripts/setup-rpi.cs`).

## Development Commands

### Start MongoDB (required for local dev)
```bash
docker compose -f docker-compose.dev.yml up -d
```

### Run backend locally
```bash
cd backend-dotnet
dotnet run --project src/Batalj.Api
# Runs on http://localhost:3000
```

### Run frontend locally
```bash
cd webapp
npm install
npm run dev
# Runs on http://localhost:5173
```

### Lint frontend
```bash
cd webapp
npm run lint
```

### Production build (local test)
```bash
./deploy.sh prod build
# App available at http://localhost:7701
```

### Deploy to remote server
```bash
./deploy-remote.sh <server-ip> deploy
```

## Architecture

### Backend (`backend-dotnet/src/Batalj.Api/`)
ASP.NET Core Web API on .NET 10, targeting `net10.0`.

- **Auth**: Cookie-based via `CookieAuthMiddleware`. The `x-auth-token` cookie contains a group ID — groups are the auth unit (not individual users). The middleware resolves the group and stores it in `HttpContext.Items`.
- **Services**: `GroupService`, `ContactService`, `CompetitionService`, `ActivityService`, `ScoreService`, `StatisticsService`, `EmailService` (MailKit), `MongoDbService`, `CacheService`
- **CacheService**: In-memory read-through cache (singleton + hosted service), 5-minute TTL by default, invalidated by key prefix. Cache keys are defined in `Services/CacheKeys.cs`.
- **WebSockets**: Clients connect at `ws://<host>/<groupSlug>`. `WebSocketConnectionManager` tracks connections per group and broadcasts update messages when data changes. Frontend auto-reconnects.
- **Config**: `MONGODB_URI`, `PORT`, `BASE_URL`, `SMTP_*` env vars take precedence over `appsettings.json`. Use `appsettings.local.json` (not checked in) for local overrides.
- **CORS**: In `DEBUG` mode all origins are allowed; in production only `https://batalj.app`.

### Frontend (`webapp/src/`)
React 18 with React Router v6 (loaders/actions pattern), built with Vite.

- **Routing**: Defined in `main.jsx`. Routes use `loader` for data fetching and `action` for mutations — no separate state management library.
- **API layer**: `src/api/` — one file per domain (auth, groups, contacts, competitions, activities, scores). All exported from `src/api/index.js`. Base URL is `http://localhost:3000` in dev and relative `/api/v1` in production.
- **WebSocket client**: `src/websocket.js` — connects per group slug, broadcasts invalidation messages. On message receipt, posts `INVALIDATE_API_CACHE` to the service worker.
- **Offline support**: `src/offline.js` with a service worker for caching API responses.

### Domain Model
Groups → contain Contacts and Competitions. Competitions → contain Activities. Scores link Contacts to Activities.

### Ports
| Service | Dev | Production |
|---------|-----|------------|
| Backend | 3000 | 7700 (internal) |
| Frontend | 5173 | 7701 (exposed) |
| MongoDB | 27017 | 27017 (internal) |
