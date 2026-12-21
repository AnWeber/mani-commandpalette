using System;
using System.Diagnostics;
using System.IO;

namespace ManiCommandPalette.Services;

/// <summary>Opens a WSL folder in VS Code using the WSL remote extension.</summary>
public static class VsCodeLauncher
{
    /// <summary>Returns null on success, otherwise an error message.</summary>
    public static string? OpenFolder(string distro, string linuxPath)
    {
        var settings = ManiSettings.Instance;

        try
        {
            var exe = FindCodeExe(settings.CodeExe);
            if (exe != null)
            {
                // Code.exe is called directly (not via code.cmd -> cli.js), so nothing converts a plain
                // path into a remote URI. A bare "/home/..." would be treated as a Windows path, so pass
                // the folder explicitly as a vscode-remote URI instead of using --remote <authority> <path>.
                var psi = new ProcessStartInfo(exe)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                if (settings.NewWindow)
                {
                    psi.ArgumentList.Add("--new-window");
                }

                psi.ArgumentList.Add("--folder-uri");
                psi.ArgumentList.Add($"vscode-remote://wsl+{Uri.EscapeDataString(distro)}{EscapePath(linuxPath)}");
                Process.Start(psi)?.Dispose();
                return null;
            }

            // Fallback: URI handler registered by VS Code.
            var uri = $"vscode://vscode-remote/wsl+{Uri.EscapeDataString(distro)}{EscapePath(linuxPath)}";
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not start VS Code: {ex.Message}";
        }
    }

    private static string EscapePath(string linuxPath)
    {
        var parts = linuxPath.Split('/');
        return string.Join('/', Array.ConvertAll(parts, Uri.EscapeDataString));
    }

    private static string? FindCodeExe(string configured)
    {
        if (!string.IsNullOrEmpty(configured) && File.Exists(configured))
        {
            return configured;
        }

        // `code.cmd` on PATH lives in <install>\bin, Code.exe in <install>.
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var cmd = Path.Combine(dir.Trim().Trim('"'), "code.cmd");
                if (File.Exists(cmd))
                {
                    var candidate = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cmd)!, "..", "Code.exe"));
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            catch
            {
                // malformed PATH entry
            }
        }

        string[] roots =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code"),
        ];

        foreach (var root in roots)
        {
            var candidate = Path.Combine(root, "Code.exe");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
