using System;
using System.Collections.Generic;

namespace ManiCommandPalette.Models;

public sealed class ManiProject
{
    public required string Name { get; init; }

    /// <summary>Absolute path inside WSL (e.g. /home/me/work/allowed/foo).</summary>
    public required string LinuxPath { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    public string? Url { get; init; }

    public string? Description { get; init; }

    /// <summary>The mani file that defines this project.</summary>
    public string SourceFile { get; init; } = string.Empty;

    /// <summary>True when the directory exists in WSL (i.e. the repo is cloned).</summary>
    public bool Exists { get; set; }
}

public sealed class ManiLoadResult
{
    public string Distro { get; init; } = string.Empty;

    public string Home { get; init; } = string.Empty;

    public IReadOnlyList<ManiProject> Projects { get; init; } = Array.Empty<ManiProject>();

    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    public string? Error { get; init; }

    /// <summary>True for the placeholder returned while the very first load is still running in the background.</summary>
    public bool IsLoading { get; init; }

    public static ManiLoadResult Loading { get; } = new() { IsLoading = true };
}
