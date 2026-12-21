using System;
using System.IO;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ManiCommandPalette.Services;

/// <summary>Persisted extension settings, shown on the extension's settings page in Command Palette.</summary>
public sealed class ManiSettings : JsonSettingsManager
{
    private const string Namespace = "mani";

    private static ManiSettings? _instance;

    private readonly TextSetting _distro = new(
        Namespaced("distro"),
        "WSL distribution",
        "Name of the WSL distribution (see 'wsl -l'). Leave empty to use the default distribution.",
        string.Empty);

    private readonly TextSetting _rootFile = new(
        Namespaced("root_file"),
        "Root mani file",
        "Path of the root mani.yaml inside WSL. '~' is expanded to the WSL home directory.",
        "~/work/mani.yaml");

    private readonly TextSetting _baseDir = new(
        Namespaced("base_dir"),
        "Project base directory",
        "WSL directory that relative project paths are resolved against. Leave empty to use the directory of the root mani file.",
        string.Empty);

    private readonly TextSetting _codeExe = new(
        Namespaced("code_exe"),
        "VS Code executable",
        "Optional full Windows path to Code.exe (or Code - Insiders.exe). Leave empty to auto-detect.",
        string.Empty);

    private readonly ToggleSetting _newWindow = new(
        Namespaced("new_window"),
        "Open in a new window",
        "Always open projects in a new VS Code window instead of reusing the last active one.",
        false);

    private ManiSettings()
    {
        FilePath = SettingsJsonPath();

        Settings.Add(_distro);
        Settings.Add(_rootFile);
        Settings.Add(_baseDir);
        Settings.Add(_codeExe);
        Settings.Add(_newWindow);

        LoadSettings();

        Settings.SettingsChanged += (_, _) =>
        {
            SaveSettings();
            ManiConfigService.Instance.OnSettingsChanged(ListFingerprint);
        };
    }

    /// <summary>Identifies the settings that determine which projects are listed (changing any of them invalidates the cache).</summary>
    public string ListFingerprint => $"{Distro}|{RootFile}|{BaseDir}";

    public static ManiSettings Instance => _instance ??= new ManiSettings();

    public string Distro => _distro.Value?.Trim() ?? string.Empty;

    public string RootFile => string.IsNullOrWhiteSpace(_rootFile.Value) ? "~/work/mani.yaml" : _rootFile.Value.Trim();

    public string BaseDir => _baseDir.Value?.Trim() ?? string.Empty;

    public string CodeExe => _codeExe.Value?.Trim().Trim('"') ?? string.Empty;

    public bool NewWindow => _newWindow.Value;

    private static string Namespaced(string name) => $"{Namespace}.{name}";

    private static string SettingsJsonPath()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ManiCommandPalette");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "settings.json");
    }
}
