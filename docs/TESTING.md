# Testing Guide

How to test the full Batalj setup by running the **proxy on your own
computer** and connecting a **real Raspberry Pi** over the LAN.

```
[Your computer]                    [Raspberry Pi]
 proxy-app (dotnet or compose)     batalj-agent  ── WireGuard ──┐
 admin API, YARP                    batalj stack  ◄─── HTTP ─────┘
 lingon-vpn-gateway containers      (mongo, backend, webapp)
```

## Prerequisites

Two checkouts side by side (the proxy lives in its own repository):

```bash
git clone https://github.com/hsjolin/batalj
git clone https://github.com/hsjolin/lingonberry
```

On your computer (Linux):

- Docker (your user in the `docker` group)
- .NET 10 SDK
- `wireguard-tools` installed (`wg --version` must work) if you run the
  proxy with `dotnet run`. Not needed with the docker compose option.

On the Raspberry Pi:

- Raspberry Pi OS Lite (64-bit), SSH enabled
- On the same LAN as your computer for this test

Find your computer's LAN IP and use it throughout:

```bash
hostname -I    # pick the LAN address, e.g. 192.168.1.50
# fallback if hostname -I is unavailable:
ip route get 1.1.1.1 | awk '{print $7; exit}'
```

## Part 1 — Run the proxy on your computer

### 1. Build the VPN gateway image (required once)

```bash
cd ../lingonberry
docker compose --profile build build
```

### 2. Start the proxy

**Option A — dotnet run** (recommended while developing):

```bash
cd ../lingonberry
mkdir -p ~/lingonberry-test/wireguard

export DATABASE_PATH=~/lingonberry-test/proxy.db
export ASPNETCORE_URLS=http://0.0.0.0:8080
export ADMIN_KEY=dev-admin-key
export Vpn__PublicEndpointHost=192.168.1.50        # your LAN IP
export Vpn__ConfigDir=$HOME/lingonberry-test/wireguard
export Vpn__HostConfigDir=$HOME/lingonberry-test/wireguard

# --no-launch-profile is important: launchSettings.json would otherwise
# override ASPNETCORE_URLS and put the server on port 5249.
dotnet run --no-launch-profile --project src/Lingonberry
```

In a second terminal, confirm the proxy is up before continuing:

```bash
curl -s -w "\nHTTP %{http_code}\n" \
  -H "X-Admin-Key: dev-admin-key" http://localhost:8080/admin/api/apps
# expect: [] and HTTP 200
```

**Option B — docker compose** (production-like):

```bash
cd ../lingonberry
cp .env.example .env
```

Edit `.env`: set `PUBLIC_ENDPOINT_HOST` to your LAN IP, choose an
**absolute** `HOST_DATA_DIR` (e.g. `/home/henrik/lingonberry-data`) and
set `ADMIN_KEY`. Then:

```bash
docker compose up -d proxy-app
```

### 3. Create a customer app

```bash
curl -s -X POST http://localhost:8080/admin/api/apps \
  -H "X-Admin-Key: dev-admin-key" \
  -H "Content-Type: application/json" \
  -d '{"name":"Test","domain":"test.batalj.app"}'
```

Note the response: `token`, `wgSubnet` (e.g. `10.0.1.0/24`),
`wgListenPort` (e.g. `51821`).

A gateway container should now be running:

```bash
docker ps --filter name=lingon-vpn
ip link show wg-<first-8-chars-of-app-id>   # WireGuard interface is up
```

### 4. Open the firewall

The Pi must reach your computer on the app's UDP port:

```bash
sudo ufw allow 51821/udp       # each app uses base+n, the first app is 51821
# or with firewalld:
sudo firewall-cmd --add-port=51821/udp
```

## Part 2 — Prepare the Raspberry Pi

### Option A — manual setup (quick, good for testing)

On the Pi:

```bash
sudo apt-get update
sudo apt-get install -y wireguard-tools
curl -fsSL https://get.docker.com | sudo sh
```

On your computer, build the agent for the Pi and copy it over
(from the **batalj** repo):

```bash
cd ../batalj
dotnet publish rpi-agent/src/Batalj.RpiAgent -c Release
scp rpi-agent/src/Batalj.RpiAgent/bin/Release/net10.0/linux-arm64/publish/Batalj.RpiAgent \
    pi@raspberrypi:/tmp/batalj-agent
```

On the Pi, install config + binary:

```bash
sudo mkdir -p /etc/batalj
sudo tee /etc/batalj/config.json >/dev/null <<'EOF'
{
  "proxy": {
    "url": "http://192.168.1.50:8080",
    "token": "PASTE-APP-TOKEN-HERE"
  }
}
EOF
sudo chmod 600 /etc/batalj/config.json
sudo cp /tmp/batalj-agent /usr/local/bin/batalj-agent
sudo chmod +x /usr/local/bin/batalj-agent
```

Run it in the foreground (to see the logs) or install the systemd unit
(also copy `rpi-agent/batalj-agent.service` from the repo):

```bash
sudo /usr/local/bin/batalj-agent /etc/batalj/config.json
# or, with batalj-agent.service copied to the Pi:
sudo cp batalj-agent.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now batalj-agent
journalctl -u batalj-agent -f
```

Expected log lines on first boot:

```
No WireGuard config found, self-registering with proxy
Registered as 10.0.1.2, WireGuard config written
```

Verify on the Pi:

```bash
sudo wg show wg0            # endpoint + handshake
ip -4 addr show wg0         # 10.0.1.2
ping -c 3 10.0.1.1          # the gateway on the proxy host
```

### Option B — full setup (burn an SD card)

```bash
cd scripts
sudo dotnet run setup-rpi.cs
```

The script prompts for the proxy URL (`http://192.168.1.50:8080` for a
LAN test) and the app token, flashes Raspberry Pi OS with everything
preinstalled (Docker, WireGuard, MongoDB, agent) and boots straight
into a provisioned device.

## Part 3 — Upload the deployment to the proxy

The SD card setup installs only the base platform: Docker, WireGuard,
MongoDB (with `--replSet batalj`) and the agent. **Apps are deployed over
the VPN**: the proxy holds a compose YAML per app and the agents fetch
and apply it once connected.

After creating the app (Part 1), upload the Batalj deployment:

```bash
curl -s -X PUT \
  http://localhost:8080/admin/api/apps/<APP-ID>/deployment \
  -H "X-Admin-Key: dev-admin-key" \
  --data-binary @scripts/batalj-deployment.yml
# expect: {"hash":"..."}
```

`scripts/batalj-deployment.yml` pulls the backend and webapp images from
GHCR and connects them to the base MongoDB. Nothing to do on the Pi —
when the agent connects (Part 2), it fetches this deployment within a
minute and runs `docker compose up -d` itself.

If Docker is missing on the Pi (`docker: command not found`):

```bash
uname -m                          # must be aarch64 (64-bit OS)
curl -fsSL https://get.docker.com | sudo sh
sudo docker --version
```

With Option B (burned SD card), Docker is installed by the first-boot
service and may simply not be finished yet — check
`systemctl status batalj-setup.service` and `/var/log/batalj-setup.log`.
Run `docker` with `sudo`, or add your user to the docker group
(`sudo usermod -aG docker $USER`, log out/in afterwards).

## Part 4 — Verify the connection

On your computer:

```bash
# Device shows up as connected (probe interval is 30 s)
curl -s -H "X-Admin-Key: dev-admin-key" \
  http://localhost:8080/admin/api/apps/<APP-ID>/devices
# expect: [{"id":"...","hostname":"raspberrypi","vpnIp":"10.0.1.2","connected":true,...}]

# YARP forwards to the Pi's webapp
curl -s -H "Host: test.batalj.app" http://localhost:8080/
# (or add "192.168.1.50 test.batalj.app" to /etc/hosts and browse
#  http://test.batalj.app:8080)

# Send a command over the VPN to the agent
curl -s -X POST \
  http://localhost:8080/admin/api/apps/<APP-ID>/devices/<DEVICE-ID>/command \
  -H "X-Admin-Key: dev-admin-key" \
  -H "Content-Type: application/json" \
  -d '{"command":"status"}'
```

## Part 5 — Two RPis (replication and failover)

Repeat Part 2 (Option A) on a second Pi with the **same app token**.
The agent registers it as `10.0.1.3` and the proxy automatically starts
an arbiter container (`lingon-arb-*`) on the proxy host.

On either Pi, check the replica set (the stack must run with
`--replSet`, i.e. the MongoDB installed by the setup in Part 2):

```bash
sudo docker exec batalj-mongodb mongosh --quiet --eval \
  'rs.status().members.map(m => m.name + " = " + m.stateStr).join("\n")'
# expect:
# 10.0.1.2:27017 = PRIMARY
# 10.0.1.3:27017 = SECONDARY
# 10.0.1.1:27017 = ARBITER
```

Failover test:

```bash
# Stop the stack on the primary Pi
sudo docker compose -f /etc/batalj/docker-compose.yml stop
# ... after ~10 s the other Pi is elected PRIMARY (arbiter provides the majority)
sudo docker compose -f /etc/batalj/docker-compose.yml start
# ... it rejoins as SECONDARY
```

## Troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| `curl` returns no output at all | Nothing is listening on the port. If you used `dotnet run`, add `--no-launch-profile` — otherwise `launchSettings.json` overrides `ASPNETCORE_URLS` and the server ends up on port 5249. Always use `curl -w "%{http_code}"` to see what actually happened |
| `wg` not found in proxy log when creating an app | Running via `dotnet run` without `wireguard-tools` installed, or `PATH` issue. Install it, or use the compose option (the image includes it) |
| Gateway container missing | Build it: `docker compose --profile build build` (from the lingonberry checkout) |
| No WireGuard handshake (`sudo wg show wg0` on the Pi) | UDP port blocked by the firewall, or `Vpn__PublicEndpointHost` is not reachable from the Pi (use the LAN IP, not `localhost`) |
| Handshake OK but `connected: false` | The agent is not listening on port 7710 — check `journalctl -u batalj-agent` on the Pi (must run as root) |
| Registration returns 401 | Wrong app token in `/etc/batalj/config.json` |
| YARP returns 502/503 | The webapp is not running on the Pi (port 7701), or its health endpoint fails |
| App containers never appear on the Pi | GHCR images are private by default — make them public (package settings on GitHub), or check the agent log (`journalctl -u batalj-agent`); the deployment is applied automatically |
| `docker: command not found` on the Pi | The Part 2 install step was skipped or (Option B) the first-boot installer hasn't finished — see Part 3. Note that a 64-bit OS is required: `uname -m` must show `aarch64` |
| Option B: `batalj-setup.service` failed with `Could not resolve host` | DNS was not up yet when the first-boot installer ran. Just restart it once the network works: `sudo systemctl restart batalj-setup.service`. New burns wait for DNS and retry automatically |
| Option B: `sqv returned an error code ... SHA1 is not considered secure` | Old burns installed .NET from Microsoft's apt repo, whose signatures newer Debian/RPi OS policy rejects. Current burns don't install .NET at all (the agent is self-contained) — re-burn, or complete the remaining steps manually (WireGuard, stack, agent) and disable the service |
| Agent logs `Replica set sync ... SKIP` every minute | MongoDB runs without `--replSet` (repo root compose). Expected in single-Pi forwarding tests |

## After the test

Remove the app to tear everything down cleanly:

```bash
curl -s -X DELETE http://localhost:8080/admin/api/apps/<APP-ID> \
  -H "X-Admin-Key: dev-admin-key"
```

This stops and removes the gateway container, the arbiter container, the
WireGuard interface and all config files. Then stop the proxy
(`Ctrl+C` or `docker compose down`).
