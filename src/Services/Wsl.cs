using System;
using System.Diagnostics;
using System.Text;

namespace ManiCommandPalette.Services;

/// <summary>Small helpers around wsl.exe and WSL path conversion.</summary>
public static class Wsl
{
    /// <summary>Runs a POSIX shell snippet inside WSL and returns trimmed stdout (null on failure).</summary>
    public static string? RunSh(string distro, string script, int timeoutMs = 15000)
    {
        var psi = new ProcessStartInfo("wsl.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };

        if (!string.IsNullOrEmpty(distro))
        {
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(distro);
        }

        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add("sh");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(script);

        try
        {
            using var process = Process.Start(psi);
            if (process == null)
            {
                return null;
            }

            var stdout = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(true); } catch { /* ignore */ }
                return null;
            }

            return process.ExitCode == 0 ? stdout.Result.Trim() : null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Mani] wsl.exe failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Resolves the distro name (explicit setting or the default distro).</summary>
    public static string? ResolveDistro(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        var name = RunSh(string.Empty, "echo \"$WSL_DISTRO_NAME\"");
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    /// <summary>Converts a Linux absolute path into a UNC path that Windows can read.</summary>
    public static string ToUnc(string distro, string linuxPath)
    {
        return @"\\wsl.localhost\" + distro + linuxPath.Replace('/', '\\');
    }
}
