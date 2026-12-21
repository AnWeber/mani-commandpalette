using System;
using System.Diagnostics;
using ManiCommandPalette.Models;
using ManiCommandPalette.Services;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ManiCommandPalette.Commands;

/// <summary>Opens the project in VS Code, connected to the WSL distribution.</summary>
internal sealed partial class OpenInVsCodeCommand : InvokableCommand
{
    private readonly string _distro;
    private readonly ManiProject _project;

    public OpenInVsCodeCommand(string distro, ManiProject project)
    {
        _distro = distro;
        _project = project;
        Name = "Open in VS Code (WSL)";
        Icon = new IconInfo("\uE943"); // Code
    }

    public override CommandResult Invoke()
    {
        if (!_project.Exists)
        {
            return CommandResult.ShowToast(new ToastArgs
            {
                Message = $"{_project.Name} is not cloned: {_project.LinuxPath}",
                Result = CommandResult.KeepOpen(),
            });
        }

        var error = VsCodeLauncher.OpenFolder(_distro, _project.LinuxPath);
        if (error != null)
        {
            return CommandResult.ShowToast(new ToastArgs { Message = error, Result = CommandResult.KeepOpen() });
        }

        return CommandResult.Dismiss();
    }
}

/// <summary>Shows the project folder in Windows Explorer through \\wsl.localhost.</summary>
internal sealed partial class OpenInExplorerCommand : InvokableCommand
{
    private readonly string _uncPath;

    public OpenInExplorerCommand(string distro, ManiProject project)
    {
        _uncPath = Wsl.ToUnc(distro, project.LinuxPath);
        Name = "Show in Explorer";
        Icon = new IconInfo("\uE838"); // OpenFolderHorizontal
    }

    public override CommandResult Invoke()
    {
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { _uncPath }, UseShellExecute = true })?.Dispose();
        return CommandResult.Dismiss();
    }
}

/// <summary>Opens a WSL shell in the project folder (Windows Terminal when available).</summary>
internal sealed partial class OpenTerminalCommand : InvokableCommand
{
    private readonly string _distro;
    private readonly string _linuxPath;

    public OpenTerminalCommand(string distro, ManiProject project)
    {
        _distro = distro;
        _linuxPath = project.LinuxPath;
        Name = "Open WSL terminal here";
        Icon = new IconInfo("\uE756"); // CommandPrompt
    }

    public override CommandResult Invoke()
    {
        try
        {
            var psi = new ProcessStartInfo("wt.exe") { UseShellExecute = true };
            psi.ArgumentList.Add("wsl.exe");
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(_distro);
            psi.ArgumentList.Add("--cd");
            psi.ArgumentList.Add(_linuxPath);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception)
        {
            var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = true };
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add(_distro);
            psi.ArgumentList.Add("--cd");
            psi.ArgumentList.Add(_linuxPath);
            Process.Start(psi)?.Dispose();
        }

        return CommandResult.Dismiss();
    }
}

/// <summary>Re-reads the mani config in the background now (the automatic refresh only runs every 24 hours).</summary>
internal sealed partial class ReloadCommand : InvokableCommand
{
    private readonly Action _onReload;

    public ReloadCommand(Action onReload)
    {
        _onReload = onReload;
        Name = "Reload mani config";
        Icon = new IconInfo("\uE72C"); // Refresh
    }

    public override CommandResult Invoke()
    {
        _onReload(); // show the spinner first: the refresh may finish (and clear it) very quickly
        ManiConfigService.Instance.Reload();
        return CommandResult.KeepOpen();
    }
}
