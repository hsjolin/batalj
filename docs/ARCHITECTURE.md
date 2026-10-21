# Batalj Architecture

Batalj is a competition tracking app deployed on customers' own Raspberry Pi
devices. A central **proxy server** hosts the public entry point
(`batalj.app`), while the app itself (webapp, API, MongoDB) runs on the
customer's Raspberry Pi(s) in their home network. The proxy reaches the
Raspberry Pi devices through a **per-customer WireGuard VPN**.

## Overview

```
                        Internet
                           │
                 ┌─────────▼──────────┐
                 │   Proxy server     │  (docker compose)
                 │  caddy (TLS)       │
                 │  proxy-app (.NET)  │
                 │   ├─ YARP          │──┐
                 │   └─ provisioning   │  │ one VPN gateway container
                 └────────────────────┘  │ per customer (WireGuard)
                                          │
      Customer A ──────── VPN A ──────────┤────── VPN B ──── Customer B
      RPi A1 ⇄ RPi A2 (MongoDB            │
      replica set, routed via hub)        └── RPi B1
```

| Component | Directory | Runs on |
|---|---|---|
| Proxy server (admin API, YARP, VPN provisioning) | `proxy-server/` | Public server |
| VPN gateway image (one container per customer) | `proxy-server/vpn-gateway/` | Proxy host |
| Batalj API + webapp | `backend-dotnet/`, `webapp/` | Raspberry Pi |
| RPi agent (WireGuard, MongoDB replica set, commands) | `rpi-agent/` | Raspberry Pi |
| SD card setup script | `scripts/setup-rpi.cs` | Your workstation |

## Networking model

- Every customer ("app") gets its own WireGuard network: a dedicated
  subnet (`10.<n>.<m>.0/24`), a UDP port (51821+) and a server key pair.
- The proxy runs one **gateway container per customer** with
  `network_mode: host`. It creates the WireGuard interface `wg-<appId>` in
  the host network namespace from a config file that
  `VpnProvisioningService` renders from the database.
- Customer isolation is enforced by iptables rules in each gateway:
  forwarding inside the customer's own VPN is allowed; traffic between
  different Batalj VPNs is dropped.
- RPi-to-RPi traffic (MongoDB replication) is routed through the hub
  gateway; no direct peer connections are required.
- The proxy talks to devices with plain HTTP over the VPN:
  - webapp: `http://<vpnIp>:7701` (forwarded by YARP)
  - agent: `http://<vpnIp>:7710` (status, commands)

## Proxy server (`proxy-server/src/Batalj.Proxy.Server`)

### Admin API (`/admin/api`, `X-Admin-Key` header)

| Endpoint | Description |
|---|---|
| `POST /apps` | Create app + provision VPN (keys, subnet, gateway container) |
| `GET /apps` | List apps |
| `DELETE /apps/{id}` | Decommission app (gateway, arbiter, config, DB row) |
| `GET /apps/{id}/devices` | Devices with VPN IP and connected status |
| `POST /apps/{id}/devices` | Register device (admin key **or** app Bearer token) |
| `DELETE /apps/{id}/devices/{deviceId}` | Revoke device (removes WireGuard peer, frees IP) |
| `POST /apps/{id}/devices/{deviceId}/command` | Send command to one device via VPN |
| `POST /apps/{id}/command` | Broadcast command to all devices |

### Device API (Bearer app token)

| Endpoint | Description |
|---|---|
| `POST /api/devices/register` | Agent self-registration; returns VPN IP + client config |
| `GET /api/devices` | App's devices, subnet, gateway IP, arbiter IP |
| `POST /api/device-status` | Periodic agent presence report |

### Public forwarding (YARP)

`VpnProxyConfigProvider` builds the YARP configuration from the database:
one cluster per app whose destinations are the app's devices
(`http://<vpnIp>:7701`), round-robin load balancing and an active health
check against `/api/v1/health`. One route per app matches on the app's
domain. The configuration is reloaded whenever apps or devices change.

### MongoDB arbiter

A customer running exactly two RPis would have no majority (and thus no
failover) if one device dies. When the second device registers, the proxy
starts a per-customer **arbiter container** (`mongod --replSet batalj`,
no data) in the host network namespace, bound to the app's gateway VPN
IP. Since each app has its own gateway IP, port 27017 never collides
between customers. The arbiter is removed when the device count drops
below two or the app is decommissioned.

## rpi-agent (`rpi-agent/src/Batalj.RpiAgent`)

A .NET 10 background service + Kestrel API, run as root via systemd.

- **VpnSupervisor** – if `/etc/batalj/wg0.conf` is missing, the agent
  generates a WireGuard key pair, registers itself with the proxy
  (`POST /api/devices/register`) and renders its own `wg0.conf` from the
  response (VPN IP, proxy endpoint, allowed IPs, keepalive), then brings
  the interface up. Afterwards it just keeps the interface up
  (self-healing, 30 s interval).
- **Agent API** (`http://0.0.0.0:7710`, requires `X-App-Token`):
  - `GET /status` – hostname, version, container status
  - `POST /command` – `pull_update` (docker compose pull + up),
    `restart`, `status`
- **StatusReporter** – posts hostname, WireGuard public key and version
  to the proxy every 5 minutes.
- **MongoSyncService** – converges the MongoDB replica set toward the
  device list from `GET /api/devices` (60 s interval, via `mongosh`
  inside the local `batalj-mongodb` container):
  - initiates the set with itself if uninitialized — but only when it has
    the lowest VPN IP in the app (prevents two competing sets),
  - adds other devices as they appear,
  - adds the proxy-hosted arbiter when the app has two devices (Mongo 7
    requires an explicit `setDefaultRWConcern` first; non-primary nodes
    fail their reconfig attempts silently, which is expected).

## Device lifecycle

| Operation | How | Notes |
|---|---|---|
| Add RPi | Agent self-registers on first boot | Idempotent: re-registering with the same WireGuard key keeps the device and its VPN IP (re-run of setup, restored SD card) |
| Replace RPi | `DELETE .../devices/{id}` + boot the new one | Old peer is revoked immediately, VPN IP is freed and reused |
| Remove RPi | `DELETE .../devices/{id}` | Same as above; MongoDB member is dropped on the next sync |
| Decommission customer | `DELETE /apps/{id}` | Gateway container, arbiter container, WireGuard config and interface are all cleaned up |

All WireGuard gateway configuration is always re-rendered from the
database, so the gateway is a pure function of the current app + devices.

## MongoDB replication

- Each RPi runs MongoDB with `--replSet batalj` (see
  `scripts/rpi-compose.yml`), reachable on its VPN IP.
- The backend connects with
  `mongodb://mongodb:27017/?replicaSet=batalj` — the driver discovers the
  full topology from any member, so the connection string never changes
  when devices are added or removed.
- One RPi: single-node replica set. Two RPis: P-S-A (primary, secondary,
  arbiter) with automatic failover. Replacing a device changes its VPN IP;
  the replica set self-heals on the next sync cycle.

## Raspberry Pi setup (`scripts/setup-rpi.cs`)

Interactive C# script run on your workstation as root. Downloads
Raspberry Pi OS Lite (arm64), prompts for proxy URL + app token, builds
the agent for `linux-arm64`, and writes to the SD card:

- SSH + user account
- `/boot/batalj-config.json` (agent config: proxy URL + app token)
- `batalj-setup.sh` – first-boot installer: Docker, WireGuard, the Batalj
  stack (`scripts/rpi-compose.yml` → `/etc/batalj/docker-compose.yml`,
  started non-fatally; retry later with the `pull_update` command), the
  agent binary and its systemd unit

The agent provisions everything else itself on first boot (WireGuard
keys, registration, replica set init).

## Configuration reference (proxy)

| Environment variable | Default | Description |
|---|---|---|
| `DATABASE_PATH` | `proxy.db` | SQLite database path |
| `ADMIN_KEY` | *(unset = open, dev only)* | Admin API key |
| `DOCKER_SOCKET` | `/var/run/docker.sock` | Docker API socket |
| `Vpn__ConfigDir` | `/data/wireguard` | Gateway configs, as seen by proxy-app |
| `Vpn__HostConfigDir` | `/data/wireguard` | Same directory as seen by the Docker daemon (**must be absolute**) |
| `Vpn__GatewayImage` | `batalj-vpn-gateway:latest` | Gateway image (built by `docker compose --profile build build`) |
| `Vpn__ArbiterImage` | `mongo:7` | Arbiter image |
| `Vpn__PublicEndpointHost` | `vpn.batalj.app` | Public host/IP that RPis use as WireGuard endpoint |
| `Vpn__ListenPortBase` | `51820` | First app's UDP port (each app gets base + n) |
| `Vpn__DeviceAppPort` | `7701` | Webapp port on each RPi |
| `Vpn__AgentPort` | `7710` | Agent API port on each RPi |

## Security notes

- The proxy needs access to the Docker socket — whoever holds `ADMIN_KEY`
  effectively controls the host.
- WireGuard server private keys are stored in the proxy's SQLite
  database. Gateway config files are written with `0600`.
- The agent API is guarded by the app token, but the port should still be
  firewalled to the VPN on the RPi (the agent listens on all interfaces).
- The proxy's port 8080 is published so agents can reach the device API;
  restrict it to VPN subnets in production.
