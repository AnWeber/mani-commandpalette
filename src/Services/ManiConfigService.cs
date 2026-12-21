using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ManiCommandPalette.Models;
using YamlDotNet.RepresentationModel;

namespace ManiCommandPalette.Services;

/// <summary>
/// Reads a mani config (root file + recursive <c>import:</c> entries) that lives inside WSL,
/// through the \\wsl.localhost UNC share, and returns the projects it defines.
/// <para>
/// Results are cached stale-while-revalidate: <see cref="GetProjects"/> never blocks on WSL. It returns the last
/// known list immediately (also persisted to disk, so it survives restarts) and refreshes in the background:
/// the full config every 24 hours, the cheap "is it cloned" flags every few minutes, and everything on demand
/// via <see cref="Reload"/>. <see cref="Updated"/> fires when a refresh finishes.
/// </para>
/// </summary>
public sealed class ManiConfigService
{
    /// <summary>How long the parsed config is trusted before it is re-read in the background.</summary>
    private static readonly TimeSpan FullRefreshInterval = TimeSpan.FromHours(24);

    /// <summary>How often the (cheap) "directory exists" flags are re-checked in the background.</summary>
    private static readonly TimeSpan ExistsRefreshInterval = TimeSpan.FromMinutes(5);

    /// <summary>Minimum delay between automatic retries after a failed load.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(1);

    private const string RefreshFailedPrefix = "Refresh failed, showing the previous list: ";
    private const int DiskCacheVersion = 1;

    private static ManiConfigService? _instance;

    private readonly object _lock = new();
    private ManiLoadResult? _cached;
    private string _cachedFingerprint = string.Empty;
    private DateTime _cachedAt = DateTime.MinValue;        // last successful full load (UTC)
    private DateTime _existsCheckedAt = DateTime.MinValue;
    private DateTime _lastAttemptAt = DateTime.MinValue;
    private bool _refreshing;
    private bool _existsRefreshing;
    private bool _rerun;

    public static ManiConfigService Instance => _instance ??= new ManiConfigService();

    /// <summary>Raised (on a background thread) when a refresh finished. The argument is true when the list content changed.</summary>
    public event Action<bool>? Updated;

    /// <summary>True while a full reload is running in the background.</summary>
    public bool IsRefreshing
    {
        get
        {
            lock (_lock)
            {
                return _refreshing;
            }
        }
    }

    /// <summary>Loads the persisted cache (if it matches the current settings) and starts any refresh that is due.</summary>
    public void Warmup()
    {
        try
        {
            var fingerprint = ManiSettings.Instance.ListFingerprint;
            var disk = ReadDiskCache();

            lock (_lock)
            {
                if (_cached == null && disk != null && disk.Fingerprint == fingerprint && disk.Result.Error == null)
                {
                    _cached = disk.Result;
                    _cachedFingerprint = disk.Fingerprint;
                    _cachedAt = disk.CachedAtUtc;
                    _existsCheckedAt = DateTime.MinValue; // re-check which repos are cloned right away
                }
            }

            GetProjects(); // kicks off whatever refresh is due
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Mani] warmup failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns the last known list without blocking. When nothing is cached yet, returns <see cref="ManiLoadResult.Loading"/>
    /// and loads in the background.
    /// </summary>
    public ManiLoadResult GetProjects()
    {
        ManiLoadResult? cached;
        var startFull = false;
        var startExists = false;

        lock (_lock)
        {
            cached = _cached;
            var now = DateTime.UtcNow;

            if (!_refreshing && (cached == null || now - _cachedAt >= FullRefreshInterval) && now - _lastAttemptAt >= RetryInterval)
            {
                _refreshing = true;
                _lastAttemptAt = now;
                startFull = true;
            }
            else if (cached != null && cached.Error == null && !_refreshing && !_existsRefreshing && now - _existsCheckedAt >= ExistsRefreshInterval)
            {
                _existsRefreshing = true;
                startExists = true;
            }
        }

        if (startFull)
        {
            StartRefresh();
        }
        else if (startExists)
        {
            StartExistsRefresh();
        }

        return cached ?? ManiLoadResult.Loading;
    }

    /// <summary>Forces a reload now (ignores the 24 h interval). The old list stays visible until the new one is ready.</summary>
    public void Reload()
    {
        var start = false;

        lock (_lock)
        {
            if (_refreshing)
            {
                _rerun = true; // the load in flight may have started before the user's change
            }
            else
            {
                _refreshing = true;
                _lastAttemptAt = DateTime.UtcNow;
                start = true;
            }
        }

        if (start)
        {
            StartRefresh();
        }
    }

    /// <summary>
    /// Called when a setting changed. Only settings that affect the list (distro, root file, base dir) matter; then the cached
    /// list belongs to a different config, so it is dropped and reloaded.
    /// </summary>
    public void OnSettingsChanged(string fingerprint)
    {
        var start = false;

        lock (_lock)
        {
            if (_cached != null && _cachedFingerprint == fingerprint)
            {
                return; // e.g. "open in a new window" - the list is unaffected
            }

            if (_cached == null && !_refreshing)
            {
                return; // nothing loaded yet; the first GetProjects() reads with the current settings
            }

            _cached = null;
            _cachedAt = DateTime.MinValue;

            if (_refreshing)
            {
                _rerun = true;
            }
            else
            {
                _refreshing = true;
                _lastAttemptAt = DateTime.UtcNow;
                start = true;
            }
        }

        if (start)
        {
            StartRefresh();
        }

        Updated?.Invoke(true); // the page now shows "loading"
    }

    private void StartRefresh()
    {
        Task.Run(() =>
        {
            var changed = false;

            try
            {
                while (true)
                {
                    var fingerprint = ManiSettings.Instance.ListFingerprint;

                    ManiLoadResult result;
                    try
                    {
                        result = Load();
                    }
                    catch (Exception ex)
                    {
                        result = new ManiLoadResult { Error = $"Unexpected error while reading the mani config: {ex.Message}" };
                    }

                    lock (_lock)
                    {
                        changed |= Apply(result, fingerprint);

                        if (_rerun)
                        {
                            _rerun = false;
                            continue;
                        }

                        _refreshing = false;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Mani] refresh failed: {ex.Message}");
                lock (_lock)
                {
                    _refreshing = false;
                    _rerun = false;
                }
            }

            WriteDiskCache();
            Updated?.Invoke(changed);
        });
    }

    /// <summary>Stores a freshly loaded result. Must be called under <c>_lock</c>. Returns true when the visible list changed.</summary>
    private bool Apply(ManiLoadResult result, string fingerprint)
    {
        var now = DateTime.UtcNow;
        var previous = _cached;

        // A failed refresh must not replace a good list with an error: keep the old list and add a warning.
        if (result.Error != null && previous != null && previous.Error == null && _cachedFingerprint == fingerprint)
        {
            var warnings = previous.Warnings
                .Where(w => !w.StartsWith(RefreshFailedPrefix, StringComparison.Ordinal))
                .Append(RefreshFailedPrefix + result.Error)
                .ToList();

            _cached = new ManiLoadResult
            {
                Distro = previous.Distro,
                Home = previous.Home,
                Projects = previous.Projects,
                Warnings = warnings,
            };

            return Signature(_cached) != Signature(previous);
        }

        var changed = previous == null || Signature(result) != Signature(previous);

        _cached = result;
        _cachedFingerprint = fingerprint;
        _cachedAt = result.Error == null ? now : DateTime.MinValue; // an error is retried after RetryInterval
        _existsCheckedAt = now;
        return changed;
    }

    private void StartExistsRefresh()
    {
        Task.Run(() =>
        {
            var changed = false;

            try
            {
                ManiLoadResult? snapshot;
                lock (_lock)
                {
                    snapshot = _cached;
                }

                if (snapshot == null)
                {
                    return;
                }

                var flags = new bool[snapshot.Projects.Count];
                Parallel.For(0, flags.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
                {
                    flags[i] = DirectoryExists(snapshot.Distro, snapshot.Projects[i]);
                });

                lock (_lock)
                {
                    if (!ReferenceEquals(_cached, snapshot))
                    {
                        return; // replaced by a full reload in the meantime
                    }

                    for (var i = 0; i < flags.Length; i++)
                    {
                        if (snapshot.Projects[i].Exists != flags[i])
                        {
                            snapshot.Projects[i].Exists = flags[i];
                            changed = true;
                        }
                    }

                    _existsCheckedAt = DateTime.UtcNow;
                }

                if (changed)
                {
                    WriteDiskCache();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Mani] exists refresh failed: {ex.Message}");
            }
            finally
            {
                lock (_lock)
                {
                    _existsRefreshing = false;
                }
            }

            if (changed)
            {
                Updated?.Invoke(true);
            }
        });
    }

    private static bool DirectoryExists(string distro, ManiProject project)
    {
        try
        {
            return Directory.Exists(Wsl.ToUnc(distro, project.LinuxPath));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Cheap content signature, used to avoid redrawing the list when a refresh found nothing new.</summary>
    private static string Signature(ManiLoadResult r)
    {
        var lines = new List<string> { r.Distro, r.Error ?? string.Empty };
        lines.AddRange(r.Warnings);
        lines.AddRange(r.Projects.Select(p =>
            $"{p.Name}\t{p.LinuxPath}\t{string.Join(',', p.Tags)}\t{p.Url}\t{p.Description}\t{p.Exists}"));
        return string.Join('\n', lines);
    }

    // ---- disk cache -------------------------------------------------------------------------------------------

    private sealed class DiskCache
    {
        public int Version { get; set; }

        public string Fingerprint { get; set; } = string.Empty;

        public DateTime CachedAtUtc { get; set; }

        public ManiLoadResult Result { get; set; } = new();
    }

    private static string DiskCachePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ManiCommandPalette",
        "cache.json");

    private static DiskCache? ReadDiskCache()
    {
        try
        {
            var path = DiskCachePath();
            if (!File.Exists(path))
            {
                return null;
            }

            var disk = JsonSerializer.Deserialize<DiskCache>(File.ReadAllText(path));
            return disk is { Version: DiskCacheVersion } ? disk : null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Mani] could not read cache: {ex.Message}");
            return null;
        }
    }

    private void WriteDiskCache()
    {
        DiskCache disk;

        lock (_lock)
        {
            if (_cached == null || _cached.Error != null)
            {
                return;
            }

            disk = new DiskCache
            {
                Version = DiskCacheVersion,
                Fingerprint = _cachedFingerprint,
                CachedAtUtc = _cachedAt,
                Result = _cached,
            };
        }

        try
        {
            var path = DiskCachePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(disk));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Mani] could not write cache: {ex.Message}");
        }
    }

    private static ManiLoadResult Load()
    {
        var settings = ManiSettings.Instance;

        var distro = Wsl.ResolveDistro(settings.Distro);
        if (distro == null)
        {
            return new ManiLoadResult
            {
                Error = "Could not reach WSL. Is a distribution installed and is wsl.exe available?",
            };
        }

        var home = Wsl.RunSh(distro, "echo \"$HOME\"");
        if (string.IsNullOrEmpty(home))
        {
            return new ManiLoadResult
            {
                Distro = distro,
                Error = $"Could not determine the home directory in WSL distribution '{distro}'.",
            };
        }

        var warnings = new List<string>();
        var rootFile = LinuxPath.Resolve(settings.RootFile, home, "/");

        if (!File.Exists(Wsl.ToUnc(distro, rootFile)))
        {
            return new ManiLoadResult
            {
                Distro = distro,
                Home = home,
                Error = $"Root mani file not found: {rootFile} (distribution '{distro}'). Check the extension settings.",
            };
        }

        var baseDir = string.IsNullOrEmpty(settings.BaseDir)
            ? LinuxPath.Dirname(rootFile)
            : LinuxPath.Resolve(settings.BaseDir, home, "/");

        var projects = new List<ManiProject>();
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        ReadFile(distro, home, baseDir, rootFile, projects, seenNames, visited, warnings);

        Parallel.ForEach(projects, new ParallelOptions { MaxDegreeOfParallelism = 8 }, project =>
        {
            try
            {
                project.Exists = Directory.Exists(Wsl.ToUnc(distro, project.LinuxPath));
            }
            catch
            {
                project.Exists = false;
            }
        });

        return new ManiLoadResult
        {
            Distro = distro,
            Home = home,
            Projects = projects.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Warnings = warnings,
        };
    }

    private static void ReadFile(
        string distro,
        string home,
        string baseDir,
        string file,
        List<ManiProject> projects,
        HashSet<string> seenNames,
        HashSet<string> visited,
        List<string> warnings)
    {
        if (!visited.Add(file))
        {
            return; // already read (diamond or cyclic import)
        }

        YamlMappingNode? root;
        try
        {
            var text = File.ReadAllText(Wsl.ToUnc(distro, file));
            var yaml = new YamlStream();
            yaml.Load(new StringReader(text));
            root = yaml.Documents.Count > 0 ? yaml.Documents[0].RootNode as YamlMappingNode : null;
        }
        catch (Exception ex)
        {
            warnings.Add($"{file}: {ex.Message}");
            return;
        }

        if (root == null)
        {
            return;
        }

        if (TryGet(root, "projects") is YamlMappingNode projectsNode)
        {
            foreach (var entry in projectsNode.Children)
            {
                var name = (entry.Key as YamlScalarNode)?.Value;
                if (string.IsNullOrEmpty(name) || !seenNames.Add(name))
                {
                    continue;
                }

                var node = entry.Value as YamlMappingNode;
                var relPath = Scalar(node, "path");
                if (string.IsNullOrWhiteSpace(relPath))
                {
                    relPath = name;
                }

                projects.Add(new ManiProject
                {
                    Name = name,
                    LinuxPath = LinuxPath.Resolve(relPath, home, baseDir),
                    Tags = Tags(node),
                    Url = Scalar(node, "url"),
                    Description = Scalar(node, "desc"),
                    SourceFile = file,
                });
            }
        }

        if (TryGet(root, "import") is YamlSequenceNode imports)
        {
            foreach (var item in imports.Children)
            {
                var path = item is YamlMappingNode map ? Scalar(map, "path") : (item as YamlScalarNode)?.Value;
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                var importFile = LinuxPath.Resolve(path, home, LinuxPath.Dirname(file));
                if (!File.Exists(Wsl.ToUnc(distro, importFile)))
                {
                    warnings.Add($"Import not found: {importFile} (from {file})");
                    continue;
                }

                ReadFile(distro, home, baseDir, importFile, projects, seenNames, visited, warnings);
            }
        }
    }

    private static YamlNode? TryGet(YamlMappingNode map, string key)
    {
        return map.Children.TryGetValue(new YamlScalarNode(key), out var value) ? value : null;
    }

    private static string? Scalar(YamlMappingNode? map, string key)
    {
        return map != null && TryGet(map, key) is YamlScalarNode scalar ? scalar.Value : null;
    }

    private static string[] Tags(YamlMappingNode? map)
    {
        if (map == null)
        {
            return Array.Empty<string>();
        }

        return TryGet(map, "tags") switch
        {
            YamlSequenceNode seq => seq.Children.OfType<YamlScalarNode>().Select(s => s.Value!).Where(v => !string.IsNullOrEmpty(v)).ToArray(),
            YamlScalarNode single when !string.IsNullOrEmpty(single.Value) => [single.Value],
            _ => Array.Empty<string>(),
        };
    }
}

/// <summary>POSIX path helpers (the paths live in WSL, so System.IO.Path cannot be used).</summary>
public static class LinuxPath
{
    public static string Dirname(string path)
    {
        var i = path.LastIndexOf('/');
        return i <= 0 ? "/" : path[..i];
    }

    /// <summary>Expands '~', makes the path absolute against <paramref name="baseDir"/>, and normalizes '.' / '..'.</summary>
    public static string Resolve(string path, string home, string baseDir)
    {
        path = path.Trim();

        if (path == "~")
        {
            path = home;
        }
        else if (path.StartsWith("~/", StringComparison.Ordinal))
        {
            path = home.TrimEnd('/') + path[1..];
        }
        else if (!path.StartsWith('/'))
        {
            path = baseDir.TrimEnd('/') + "/" + path;
        }

        var stack = new List<string>();
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (stack.Count > 0)
                {
                    stack.RemoveAt(stack.Count - 1);
                }

                continue;
            }

            stack.Add(part);
        }

        return "/" + string.Join('/', stack);
    }
}
