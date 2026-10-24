# Batalj Architecture

Batalj is a competition tracking app deployed on customers' own Raspberry Pi
devices. A central proxy — **[Lingonberry](https://github.com/hsjolin/lingonberry)**,
which lives in its own repository — hosts the public entry point
(`batalj.app`) and reaches the Raspberry Pi devices through per-customer
WireGuard VPNs.

This document covers the Batalj side: the app stack, the device agent and
the SD card setup. For the proxy internals (VPN provisioning, YARP
forwarding, arbiters, admin/device APIs), see the Lingonberry repository.

## Overview

```
                        Internet
                           │
                 ┌─────────▼──────────┐
                 │  Lingonberry proxy │  (separate repository)
                 │  TLS, YARP, VPNs   │
                 └────────┬──────────┘
                          │ one WireGuard VPN per customer
      Customer A ─────────┤─────────── Customer B
      RPi A1 ⇄ RPi A2     │            RPi B1
      (MongoDB replica    │
      set, via the hub)   └── agents self-register, report status,
                              receive commands (HTTP over the VPN)
```

| Component | Directory | Runs on |
|---|---|---|
| Batalj API + webapp | `backend-dotnet/`, `webapp/` | Raspberry Pi |
| RPi agent (WireGuard, MongoDB replica set, commands) | `rpi-agent/` | Raspberry Pi |
| Proxy | [Lingonberry](https://github.com/hsjolin/lingonberry) | Public server |
| SD card setup script | `scripts/setup-rpi.cs` | Your workstation |

## The proxy boundary (Lingonberry)

The agent and the setup script integrate with Lingonberry through its
documented HTTP API (Bearer app token):

| Lingonberry endpoint | Used by |
|---|---|
| `POST /api/devices/register` | Agent self-registration (returns VPN IP + WireGuard peer settings) |
| `GET /api/devices` | Agent replica set sync (device list, subnet, arbiter IP) |
| `POST /api/device-status` | Agent periodic presence reports |
| Admin API (create apps, manage devices, send commands) | You, via the admin UI/curl |

The proxy also probes each agent (`http://<vpnIp>:7710/status`) every
30 seconds and forwards public traffic to the devices' webapp on port 7701.

## rpi-agent (`rpi-agent/src/Batalj.RpiAgent`)

A .NET 10 background service + Kestrel API, run as root via systemd.

- **VpnSupervisor** – if `/etc/batalj/wg0.conf` is missing, the agent
  generates a WireGuard key pair, registers itself with the proxy
  (`POST /api/devices/register`) and renders its own `wg0.conf` from the
  response, then brings the interface up. Afterwards it just keeps the
  interface up (self-healing, 30 s interval).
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
| Add RPi | Agent self-registers on first boot | Idempotent: re-registering with the same WireGuard key keeps the device and its VPN IP |
| Replace RPi | `DELETE .../devices/{id}` (Lingonberry admin API) + boot the new one | Old peer is revoked immediately, VPN IP is freed and reused |
| Remove RPi | `DELETE .../devices/{deviceId}` | MongoDB member is dropped on the next sync |
| Decommission customer | `DELETE /apps/{id}` | Gateway, arbiter, WireGuard config and interface are all cleaned up |

## MongoDB replication

- Each RPi runs MongoDB with `--replSet batalj` (see
  `scripts/rpi-compose.yml`), reachable on its VPN IP.
- The backend connects with
  `mongodb://mongodb:27017/?replicaSet=batalj` — the driver discovers the
  full topology from any member, so the connection string never changes
  when devices are added or removed.
- One RPi: single-node replica set. Two RPis: P-S-A (primary, secondary,
  arbiter) with automatic failover.

## Raspberry Pi setup (`scripts/setup-rpi.cs`)

Interactive C# script run on your workstation as root. Downloads
Raspberry Pi OS Lite (arm64), prompts for the Lingonberry proxy URL + app
token, builds the agent for `linux-arm64`, and writes to the SD card:

- SSH + user account
- `/boot/batalj-config.json` (agent config: proxy URL + app token)
- `batalj-setup.sh` – first-boot installer (waits for DNS, retries on
  failure): Docker, WireGuard, the Batalj stack
  (`scripts/rpi-compose.yml` → `/etc/batalj/docker-compose.yml`, started
  non-fatally; retry later with the `pull_update` command), the agent
  binary and its systemd unit

The agent provisions everything else itself on first boot (WireGuard
keys, registration, replica set init).
