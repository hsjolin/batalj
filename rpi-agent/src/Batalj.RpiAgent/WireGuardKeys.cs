using System.Diagnostics;

namespace Batalj.RpiAgent;

/// <summary>
/// WireGuard key helpers: reads this device's private key from its
/// wg-quick config, derives the public key, and generates new keypairs.
/// </summary>
public static class WireGuardKeys
{
    public static string GeneratePrivateKey()
    {
        var privateKey = Run("wg", "genkey", stdin: null).Trim();
        return privateKey;
    }

    public static string DerivePublicKey(string privateKey) =>
        Run("wg", "pubkey", stdin: privateKey).Trim();

    /// <summary>
    /// Derives this device's WireGuard public key from the private key
    /// in its wg-quick config file. Returns null if unavailable.
    /// </summary>
    public static string? GetPublicKeyFromConfig(string configFile)
    {
        try
        {
            var privateKey = File.ReadAllLines(configFile)
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("PrivateKey", StringComparison.OrdinalIgnoreCase)
                                      && l.Contains('='));
            if (privateKey == null) return null;
            return DerivePublicKey(privateKey.Split('=', 2)[1].Trim());
        }
        catch
        {
            return null;
        }
    }

    private static string Run(string fileName, string arguments, string? stdin)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = stdin != null,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        if (stdin != null)
        {
            process.StandardInput.Write(stdin);
            process.StandardInput.Close();
        }

        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit(5000);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"'{fileName} {arguments}' failed: {process.StandardError.ReadToEnd().Trim()}");
        }

        return output;
    }
}
