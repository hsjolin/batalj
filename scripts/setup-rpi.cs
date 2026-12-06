using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
// ─── Entry point ─────────────────────────────────────────────────────────────

const string RpiImageUrl = "https://downloads.raspberrypi.com/raspios_lite_arm64_latest";
var cacheDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".cache", "batalj-rpi");
var repoRoot = FindRepoRoot();

PrintBanner();

await CheckRootAsync();

// Step 1 – select USB drive
PrintStep(1, "Select USB drive");
var device = await SelectUsbDriveAsync();

// Step 2 – download Raspberry Pi OS
PrintStep(2, "Raspberry Pi OS image");
var imagePath = await EnsureRpiImageAsync(cacheDir);

// Step 3 – agent config
PrintStep(3, "Batalj agent configuration");
var (proxyUrl, proxyToken, localAppUrl) = PromptAgentConfig();

// Step 4 – RPi system config + build
PrintStep(4, "Raspberry Pi system configuration");
var rpiUsername = Prompt("Username", "pi");
var rpiPassword = PromptPassword("Password");
Console.WriteLine();

PrintStep(5, "Building rpi-agent (linux-arm64)");
var agentBinaryPath = await BuildRpiAgentAsync(repoRoot);

// Step 6 – burn
PrintStep(6, "Burn image to USB drive");
await ConfirmAndBurnAsync(device, imagePath);

// Step 7 – configure boot partition
PrintStep(7, "Configure boot partition");
await ConfigureBootAsync(
    device, agentBinaryPath,
    proxyUrl, proxyToken, localAppUrl,
    rpiUsername, rpiPassword,
    repoRoot);

PrintSuccess("\n✓ Klar! Sätt i USB-minnet i din Raspberry Pi och starta.");
Console.WriteLine("  - Koppla in ethernet – internet krävs under första uppstart.");
Console.WriteLine("  - Vid första boot installeras Docker, WireGuard, MongoDB och agenten automatiskt.");
Console.WriteLine("  - Apparna (backend, webapp) hämtas automatiskt från proxyn när VPN-anslutningen är upprättad.");
Console.WriteLine("  - Batalj-agenten startar automatiskt när installationen är klar.");
Console.WriteLine("  - Logg: /var/log/batalj-setup.log\n");

// ─── Steps ───────────────────────────────────────────────────────────────────

static async Task CheckRootAsync()
{
    var (uid, _, _) = await RunAsync("id", "-u");
    if (uid.Trim() != "0")
    {
        Console.Error.WriteLine("Fel: scriptet måste köras som root. Använd: sudo dotnet run setup-rpi.cs");
        Environment.Exit(1);
    }
}

static async Task<string> SelectUsbDriveAsync()
{
    var (json, _, _) = await RunAsync("lsblk", "-J -b -o NAME,SIZE,TRAN,TYPE,MOUNTPOINTS,MODEL");

    var drives = new List<(string Device, string Label, long Bytes)>();

    try
    {
        var root = JsonNode.Parse(json);
        foreach (var dev in root?["blockdevices"]?.AsArray() ?? [])
        {
            if (dev?["tran"]?.GetValue<string>() == "usb" &&
                dev?["type"]?.GetValue<string>() == "disk")
            {
                var name = dev["name"]?.GetValue<string>() ?? "";
                var model = (dev["model"]?.GetValue<string>() ?? "Unknown USB").Trim();
                var bytes = dev["size"]?.GetValue<long>() ?? 0;
                drives.Add(($"/dev/{name}", model, bytes));
            }
        }
    }
    catch
    {
        Console.Error.WriteLine("Kunde inte tolka lsblk-utdata.");
        Environment.Exit(1);
    }

    if (drives.Count == 0)
    {
        Console.Error.WriteLine("Inga USB-enheter hittades. Sätt i ett USB-minne och försök igen.");
        Environment.Exit(1);
    }

    Console.WriteLine();
    for (int i = 0; i < drives.Count; i++)
    {
        var (dev, label, bytes) = drives[i];
        Console.WriteLine($"  [{i + 1}] {dev}  {label}  ({bytes / 1_000_000_000.0:F1} GB)");
    }

    Console.Write("\nVälj enhet [1]: ");
    var input = Console.ReadLine()?.Trim();
    if (!int.TryParse(string.IsNullOrEmpty(input) ? "1" : input, out var idx) || idx < 1 || idx > drives.Count)
    {
        Console.Error.WriteLine("Ogiltigt val.");
        Environment.Exit(1);
    }

    var selected = drives[idx - 1];
    Console.WriteLine($"Vald: {selected.Device} ({selected.Label})\n");
    return selected.Device;
}

static async Task<string> EnsureRpiImageAsync(string cacheDir)
{
    Directory.CreateDirectory(cacheDir);

    // Offer existing .img files
    var existing = Directory.GetFiles(cacheDir, "*.img");
    if (existing.Length > 0)
    {
        Console.WriteLine("Hittade cachade avbildningar:");
        for (int i = 0; i < existing.Length; i++)
        {
            var fi = new FileInfo(existing[i]);
            Console.WriteLine($"  [{i + 1}] {Path.GetFileName(existing[i])}  ({fi.Length / 1024 / 1024} MB)");
        }
        Console.Write("  [N] Ladda ner ny\n\nVal [1]: ");
        var choice = Console.ReadLine()?.Trim().ToUpperInvariant();

        if (choice != "N")
        {
            if (!int.TryParse(string.IsNullOrEmpty(choice) ? "1" : choice, out var idx) || idx < 1 || idx > existing.Length)
                idx = 1;
            Console.WriteLine($"Använder: {existing[idx - 1]}\n");
            return existing[idx - 1];
        }
    }

    // Download
    Console.WriteLine("Laddar ner Raspberry Pi OS Lite (arm64)...");

    using var handler = new HttpClientHandler { AllowAutoRedirect = true };
    using var client = new HttpClient(handler);
    client.DefaultRequestHeaders.Add("User-Agent", "batalj-rpi-setup/1.0");
    client.Timeout = TimeSpan.FromHours(2);

    using var response = await client.GetAsync(RpiImageUrl, HttpCompletionOption.ResponseHeadersRead);
    response.EnsureSuccessStatusCode();

    var fileName = response.RequestMessage?.RequestUri?.Segments.Last()
                   ?? "raspios_lite_arm64_latest.img.xz";
    var xzPath = Path.Combine(cacheDir, fileName);
    var imgPath = xzPath.EndsWith(".xz") ? xzPath[..^3] : xzPath;

    Console.WriteLine($"Fil: {fileName}");

    var totalBytes = response.Content.Headers.ContentLength ?? -1;
    using (var src = await response.Content.ReadAsStreamAsync())
    using (var dst = File.Create(xzPath))
    {
        var buf = new byte[65536];
        long downloaded = 0;
        int read;
        int lastPct = -1;

        while ((read = await src.ReadAsync(buf)) > 0)
        {
            await dst.WriteAsync(buf.AsMemory(0, read));
            downloaded += read;
            if (totalBytes > 0)
            {
                var pct = (int)(downloaded * 100 / totalBytes);
                if (pct != lastPct)
                {
                    Console.Write($"\r  {downloaded / 1024 / 1024} / {totalBytes / 1024 / 1024} MB ({pct}%)   ");
                    lastPct = pct;
                }
            }
            else
            {
                Console.Write($"\r  {downloaded / 1024 / 1024} MB nedladdat...");
            }
        }
    }
    Console.WriteLine("\nNedladdning klar.");

    // Decompress
    if (xzPath.EndsWith(".xz") && !File.Exists(imgPath))
    {
        Console.WriteLine("Packar upp...");
        await RunCheckedAsync("xz", $"-d -k \"{xzPath}\"");
    }

    Console.WriteLine($"Avbildning: {imgPath}\n");
    return imgPath;
}

static (string ProxyUrl, string Token, string LocalAppUrl) PromptAgentConfig()
{
    Console.WriteLine();
    var url = Prompt("Proxy-URL", "https://batalj.app");
    var token = Prompt("App-token (från Batalj-admin)");
    var local = Prompt("Lokal app-URL", "http://localhost:7701");
    Console.WriteLine();
    return (url, token, local);
}

static async Task<string> BuildRpiAgentAsync(string repoRoot)
{
    var projectPath = Path.Combine(repoRoot, "rpi-agent", "src", "Batalj.RpiAgent");
    var outputDir = Path.Combine(projectPath, "bin", "publish-setup-rpi");

    Console.WriteLine($"Projekt: {projectPath}");
    await RunCheckedAsync("dotnet",
        $"publish \"{projectPath}\" -c Release -o \"{outputDir}\"");

    var binary = Path.Combine(outputDir, "Batalj.RpiAgent");
    if (!File.Exists(binary))
    {
        Console.Error.WriteLine($"Bygge misslyckades – binären saknas: {binary}");
        Environment.Exit(1);
    }

    Console.WriteLine($"Binär: {binary}\n");
    return binary;
}

static async Task ConfirmAndBurnAsync(string device, string imagePath)
{
    var imageInfo = new FileInfo(imagePath);
    Console.WriteLine($"  Avbildning : {Path.GetFileName(imagePath)} ({imageInfo.Length / 1024 / 1024} MB)");
    Console.WriteLine($"  Mål        : {device}");
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"\n  VARNING: Allt innehåll på {device} raderas permanent!\n");
    Console.ResetColor();
    Console.Write("  Skriv enhetens sökväg för att bekräfta: ");
    var confirm = Console.ReadLine()?.Trim();

    if (confirm != device)
    {
        Console.WriteLine("Avbrutet.");
        Environment.Exit(0);
    }

    // Unmount any mounted partitions
    await RunAsync("bash", $"-c \"umount {device}* 2>/dev/null; true\"");

    Console.WriteLine("\nBränner avbildning (kan ta flera minuter)...");
    await RunCheckedAsync("dd", $"if=\"{imagePath}\" of=\"{device}\" bs=4M status=progress conv=fsync");
    await RunAsync("sync", "");
    Console.WriteLine("Bränning klar.\n");

    // Re-read partition table
    await RunAsync("partprobe", device);
    await Task.Delay(3000);
}

static async Task ConfigureBootAsync(
    string device,
    string agentBinaryPath,
    string proxyUrl, string proxyToken, string localAppUrl,
    string rpiUsername, string rpiPassword,
    string repoRoot)
{
    var bootPartition = await FindBootPartitionAsync(device);
    var mountPoint = Path.Combine(Path.GetTempPath(), "batalj-rpi-boot");
    Directory.CreateDirectory(mountPoint);

    try
    {
        await RunCheckedAsync("mount", $"{bootPartition} \"{mountPoint}\"");

        // Enable SSH
        File.WriteAllText(Path.Combine(mountPoint, "ssh"), "");
        Console.WriteLine("  ✓ SSH aktiverat");

        // User account
        var (hashedPw, _, _) = await RunAsync("openssl", $"passwd -6 \"{rpiPassword}\"");
        File.WriteAllText(
            Path.Combine(mountPoint, "userconf.txt"),
            $"{rpiUsername}:{hashedPw.Trim()}");
        Console.WriteLine($"  ✓ Användare '{rpiUsername}' konfigurerad");

        // config.json
        var configJson = JsonSerializer.Serialize(
              new AgentConfigJson(new ProxyConfig (
                    proxyUrl, proxyToken ), localAppUrl),
              AppJsonContext.Default.AgentConfigJson);

        File.WriteAllText(Path.Combine(mountPoint, "batalj-config.json"), configJson);
        Console.WriteLine("  ✓ Agent-config skriven");

        // Agent binary
        File.Copy(agentBinaryPath, Path.Combine(mountPoint, "batalj-agent"), overwrite: true);
        Console.WriteLine("  ✓ Agent-binär kopierad");

        // Service file
        var serviceFileSrc = Path.Combine(repoRoot, "rpi-agent", "batalj-agent.service");
        File.Copy(serviceFileSrc, Path.Combine(mountPoint, "batalj-agent.service"), overwrite: true);
        Console.WriteLine("  ✓ Systemd-service kopierad");

        // batalj-setup.sh – actual installer, runs after network-online.target
        File.WriteAllText(Path.Combine(mountPoint, "batalj-setup.sh"),
            GenerateSetupScript(rpiUsername));
        Console.WriteLine("  ✓ batalj-setup.sh skapad");

        // firstrun.sh – orchestrator via systemd.run= (no network required)
        File.WriteAllText(Path.Combine(mountPoint, "firstrun.sh"), GenerateFirstrunScript());
        Console.WriteLine("  ✓ firstrun.sh skapad");

        // Append to cmdline.txt
        var cmdlinePath = Path.Combine(mountPoint, "cmdline.txt");
        if (File.Exists(cmdlinePath))
        {
            var cmdline = File.ReadAllText(cmdlinePath).TrimEnd('\n', '\r', ' ');
            if (!cmdline.Contains("systemd.run="))
            {
                cmdline += " systemd.run=/boot/firmware/firstrun.sh" +
                           " systemd.run_success_action=reboot" +
                           " systemd.unit=kernel-command-line.target";
                File.WriteAllText(cmdlinePath, cmdline + "\n");
            }
            Console.WriteLine("  ✓ cmdline.txt uppdaterad");
        }

        Console.WriteLine("\nBoot-partition konfigurerad.\n");
    }
    finally
    {
        await RunAsync("sync", "");
        await RunAsync("umount", $"\"{mountPoint}\"");
        try { Directory.Delete(mountPoint); } catch { }
    }
}

// ─── Script generators ───────────────────────────────────────────────────────

static string GenerateFirstrunScript() => """
    #!/bin/bash
    # Phase 1 – runs early via systemd.run= (no network needed).
    # Installs a proper systemd service that runs the real setup after network is up.
    set -e

    BOOT=/boot/firmware

    cp "$BOOT/batalj-setup.sh" /usr/local/bin/batalj-setup.sh
    chmod +x /usr/local/bin/batalj-setup.sh

    cat > /etc/systemd/system/batalj-setup.service << 'EOF'
    [Unit]
    Description=Batalj First-Boot Setup (installs Docker, WireGuard, MongoDB, agent)
    After=network-online.target
    Wants=network-online.target
    ConditionPathExists=/usr/local/bin/batalj-setup.sh

    [Service]
    Type=oneshot
    ExecStart=/usr/local/bin/batalj-setup.sh
    RemainAfterExit=yes
    Restart=on-failure
    RestartSec=30s
    StandardOutput=journal+console
    StandardError=journal+console

    [Install]
    WantedBy=multi-user.target
    EOF

    systemctl daemon-reload
    systemctl enable batalj-setup.service

    # Remove ourselves from cmdline.txt so we don't run again after reboot
    sed -i \
      -e 's| systemd\.run=[^ ]*||g' \
      -e 's| systemd\.run_success_action=[^ ]*||g' \
      -e 's| systemd\.unit=[^ ]*||g' \
      /boot/firmware/cmdline.txt

    rm -f "$BOOT/firstrun.sh" "$BOOT/batalj-setup.sh"
    """;

static string GenerateSetupScript(string username) => $$"""
    #!/bin/bash
    # Phase 2 – runs after network-online.target on first boot.
    # Installs Docker, WireGuard, MongoDB (base platform) and the agent.
    # Apps are NOT deployed here - the agent fetches them from the proxy
    # once the VPN connection is up.
    set -e

    exec > >(tee -a /var/log/batalj-setup.log) 2>&1
    echo "[$(date '+%F %T')] === Batalj First-Boot Setup ==="

    # network-online.target kan nås innan DNS faktiskt fungerar - vänta
    # ordentligt innan installationen börjar (upp till 10 minuter).
    echo "Väntar på nätverk/DNS..."
    for i in $(seq 1 60); do
        if curl -fsS --max-time 5 https://get.docker.com -o /dev/null 2>/dev/null; then
            echo "Nätverk klart."
            break
        fi
        sleep 10
    done

    BOOT=/boot/firmware

    # ── Docker ────────────────────────────────────────────────────────────────
    echo "Installerar Docker..."
    curl -fsSL https://get.docker.com -o /tmp/get-docker.sh
    sh /tmp/get-docker.sh
    rm -f /tmp/get-docker.sh
    systemctl enable docker
    usermod -aG docker {{username}}
    echo "Docker installerat."

    # ── .NET ─────────────────────────────────────────────────────────────────
    # Behövs inte: agenten är en self-contained single-file-binär och
    # resten (MongoDB, backend, webapp) kör i Docker. Microsofts apt-repo
    # installeras därför inte - dess SignRelease-signaturer avvisas dessutom
    # av nyare Debian/RPi OS-policy (SHA-1 ej tillåtet).

    # ── WireGuard ────────────────────────────────────────────────────────────
    echo "Installerar WireGuard..."
    apt-get update -q
    apt-get install -y wireguard wireguard-tools
    echo "WireGuard installerat."

    # ── Basplattform: MongoDB ──────────────────────────────────────────────────
    # Setup-skriptet installerar enbart VPN + proxyanslutning + MongoDB.
    # Apparna (backend, webapp, ...) deployas av agenten när den hunnit
    # ansluta till proxyn - proxyn talar om vilka appar som ska köras.
    echo "Startar MongoDB (basplattform)..."
    mkdir -p /etc/batalj/base /var/lib/batalj/mongodb
    cat > /etc/batalj/base/docker-compose.yml << 'COMPOSE_EOF'
    services:
      mongodb:
        image: mongo:7
        container_name: batalj-mongodb
        restart: unless-stopped
        command: ["mongod", "--replSet", "batalj", "--bind_ip_all"]
        volumes:
          - /var/lib/batalj/mongodb:/data/db
        ports:
          - "27017:27017"
        healthcheck:
          test: ["CMD", "mongosh", "--eval", "db.adminCommand('ping')"]
          interval: 10s
          timeout: 5s
          retries: 5
    COMPOSE_EOF
    if docker compose -f /etc/batalj/base/docker-compose.yml up -d; then
        echo "MongoDB startad."
    else
        echo "VARNING: kunde inte starta MongoDB (kör 'docker compose -f /etc/batalj/base/docker-compose.yml up -d' manuellt senare)."
    fi

    # ── Batalj agent ──────────────────────────────────────────────────────────
    echo "Installerar Batalj-agent..."
    cp "$BOOT/batalj-agent" /usr/local/bin/batalj-agent
    chmod +x /usr/local/bin/batalj-agent
    mkdir -p /etc/batalj
    cp "$BOOT/batalj-config.json" /etc/batalj/config.json
    chmod 600 /etc/batalj/config.json
    cp "$BOOT/batalj-agent.service" /etc/systemd/system/batalj-agent.service
    systemctl daemon-reload
    systemctl enable batalj-agent
    systemctl start batalj-agent

    # ── Städa upp ─────────────────────────────────────────────────────────────
    rm -f "$BOOT/batalj-agent" "$BOOT/batalj-config.json" "$BOOT/batalj-agent.service"

    systemctl disable batalj-setup.service
    rm -f /etc/systemd/system/batalj-setup.service /usr/local/bin/batalj-setup.sh
    systemctl daemon-reload

    echo "[$(date '+%F %T')] === Setup klar! ==="
    """;

// ─── Utilities ───────────────────────────────────────────────────────────────

static async Task<string> FindBootPartitionAsync(string device)
{
    await Task.Delay(2000);

    var (json, _, _) = await RunAsync("lsblk", $"-J -o NAME,TYPE,FSTYPE {device}");
    try
    {
        var root = JsonNode.Parse(json);
        var disk = root?["blockdevices"]?.AsArray().FirstOrDefault();
        foreach (var child in disk?["children"]?.AsArray() ?? [])
        {
            if (child?["fstype"]?.GetValue<string>()?.ToLowerInvariant() is "vfat" or "fat32")
                return $"/dev/{child["name"]?.GetValue<string>()}";
        }
    }
    catch { }

    return device + "1"; // fallback
}

static string Prompt(string label, string? defaultValue = null)
{
    var hint = defaultValue != null ? $" [{defaultValue}]" : "";
    Console.Write($"  {label}{hint}: ");
    var input = Console.ReadLine()?.Trim();
    return string.IsNullOrEmpty(input) ? (defaultValue ?? "") : input;
}

static string PromptPassword(string label)
{
    Console.Write($"  {label}: ");
    var pw = new StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Enter) break;
        if (key.Key == ConsoleKey.Backspace)
        {
            if (pw.Length > 0) { pw.Remove(pw.Length - 1, 1); Console.Write("\b \b"); }
        }
        else
        {
            pw.Append(key.KeyChar);
            Console.Write('*');
        }
    }
    Console.WriteLine();
    return pw.ToString();
}

static async Task<(string Output, string Error, int ExitCode)> RunAsync(string cmd, string args)
{
    var psi = new ProcessStartInfo(cmd, args)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    using var proc = Process.Start(psi) ?? throw new Exception($"Kunde inte starta: {cmd}");
    var stdout = await proc.StandardOutput.ReadToEndAsync();
    var stderr = await proc.StandardError.ReadToEndAsync();
    await proc.WaitForExitAsync();
    return (stdout, stderr, proc.ExitCode);
}

static async Task RunCheckedAsync(string cmd, string args)
{
    var psi = new ProcessStartInfo(cmd, args) { UseShellExecute = false };
    using var proc = Process.Start(psi) ?? throw new Exception($"Kunde inte starta: {cmd}");
    await proc.WaitForExitAsync();
    if (proc.ExitCode != 0)
    {
        Console.Error.WriteLine($"\nKommando misslyckades (exit {proc.ExitCode}): {cmd} {args}");
        Environment.Exit(proc.ExitCode);
    }
}

static string FindRepoRoot()
{
    // In script mode AppContext.BaseDirectory points to a temp dir,
    // so walk up from the current working directory instead.
    var dir = Directory.GetCurrentDirectory();
    while (dir is not null)
    {
        if (Directory.Exists(Path.Combine(dir, ".git"))) return dir;
        dir = Directory.GetParent(dir)?.FullName;
    }
    throw new Exception(
        "Kunde inte hitta repo-roten. Kör scriptet från någonstans inom batalj/-katalogen.");
}

static void PrintBanner()
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("╔══════════════════════════════════════╗");
    Console.WriteLine("║     Batalj – RPi Setup Script        ║");
    Console.WriteLine("╚══════════════════════════════════════╝");
    Console.ResetColor();
    Console.WriteLine("Förbereder ett USB-minne med Raspberry Pi OS och Batalj-agenten.\n");
}

static void PrintStep(int n, string title)
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.Write($"[Steg {n}] ");
    Console.ResetColor();
    Console.WriteLine(title);
}

static void PrintSuccess(string msg)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine(msg);
    Console.ResetColor();
}

[JsonSerializable(typeof(AgentConfigJson))]
internal partial class AppJsonContext : JsonSerializerContext { }

internal record AgentConfigJson(ProxyConfig proxy, string localAppUrl);
internal record ProxyConfig (string url, string token);