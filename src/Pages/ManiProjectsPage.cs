using System;
using System.Collections.Generic;
using System.Linq;
using ManiCommandPalette.Commands;
using ManiCommandPalette.Models;
using ManiCommandPalette.Services;
using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;

namespace ManiCommandPalette.Pages;

internal sealed partial class ManiProjectsPage : ListPage
{
    private const int MaxTagChips = 3;

    // Tag -> icon glyph (Segoe Fluent Icons). The first tag of a project that has a mapping decides the icon.
    private static readonly Dictionary<string, IconInfo> TagIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bl"] = new IconInfo("\uF277"),
        ["api"] = new IconInfo("\uE800"),
        ["testing"] = new IconInfo("\uF196"),
        ["deploy"] = new IconInfo("\uF2AE"),
        ["ui"] = new IconInfo("\uEB3B"),
        ["other"] = new IconInfo("\uE794"),
        ["main"] = new IconInfo("\uEB78"),
    };

    private static readonly IconInfo FolderIcon = new("\uf6c7");   // Folder

    private static IconInfo ChooseIcon(ManiProject project)
    {
        if (!project.Exists)
        {
            return FolderIcon;
        }

        foreach (var tag in project.Tags)
        {
            if (TagIcons.TryGetValue(tag, out var icon))
            {
                return icon;
            }
        }

        return FolderIcon;
    }
    public ManiProjectsPage()
    {
        Id = "mani.projects";
        Icon = IconHelpers.FromRelativePath("Assets\\StoreLogo.png");
        Title = "Mani Projects";
        Name = "Open";
        PlaceholderText = "Search mani projects by name, path or tag...";

        ManiConfigService.Instance.Updated += OnConfigUpdated;
    }

    // A background refresh finished: stop the spinner and redraw, but only when something actually changed
    // (a redraw can reset the user's selection while they are typing).
    private void OnConfigUpdated(bool changed)
    {
        IsLoading = ManiConfigService.Instance.IsRefreshing;

        if (changed)
        {
            RaiseItemsChanged();
        }
    }

    public override IListItem[] GetItems()
    {
        var result = ManiConfigService.Instance.GetProjects();
        var items = new List<IListItem>();
        var reload = new CommandContextItem(new ReloadCommand(() => IsLoading = true));

        if (result.IsLoading)
        {
            // First start without a disk cache: the list is being read in the background, OnConfigUpdated fills it in.
            IsLoading = true;
            return
            [
                new ListItem(new NoOpCommand())
                {
                    Title = "Loading mani projects...",
                    Subtitle = "Reading the mani config from WSL",
                    Icon = new IconInfo("\uE895"), // Sync
                },
            ];
        }

        IsLoading = ManiConfigService.Instance.IsRefreshing;

        if (result.Error != null)
        {
            items.Add(new ListItem(new NoOpCommand())
            {
                Title = "Could not read the mani config",
                Subtitle = result.Error,
                Icon = new IconInfo("\uE783"), // ErrorBadge
                MoreCommands = [reload],
            });
            return items.ToArray();
        }

        foreach (var project in result.Projects)
        {
            items.Add(CreateItem(result, project, reload));
        }

        if (items.Count == 0)
        {
            items.Add(new ListItem(new NoOpCommand())
            {
                Title = "No projects found",
                Subtitle = "The mani config does not define any projects.",
                MoreCommands = [reload],
            });
        }

        foreach (var warning in result.Warnings)
        {
            items.Add(new ListItem(new NoOpCommand())
            {
                Title = "Warning",
                Subtitle = warning,
                Icon = new IconInfo("\uE7BA"), // Warning
                Section = "Warnings",
            });
        }

        return items.ToArray();
    }

    private ListItem CreateItem(ManiLoadResult result, ManiProject project, CommandContextItem reload)
    {
        var distro = result.Distro;

        var more = new List<IContextItem>
        {
            new CommandContextItem(new OpenInExplorerCommand(distro, project)),
            new CommandContextItem(new OpenTerminalCommand(distro, project)),
            new CommandContextItem(new CopyTextCommand(project.LinuxPath) { Name = "Copy WSL path" }),
        };

        if (!string.IsNullOrEmpty(project.Url))
        {
            more.Add(new CommandContextItem(new OpenUrlCommand(project.Url) { Name = "Open repository URL" }));
            more.Add(new CommandContextItem(new CopyTextCommand($"git clone {project.Url} {project.LinuxPath}") { Name = "Copy git clone command" }));
        }

        more.Add(reload);

        // Tags are part of the subtitle so the palette's fuzzy search also matches them.
        var subtitle = project.LinuxPath;
        if (project.Tags.Count > 0)
        {
            subtitle += "  " + string.Join(' ', project.Tags.Select(t => "#" + t));
        }

        if (!project.Exists)
        {
            subtitle = "not cloned  -  " + subtitle;
        }

        return new ListItem(new OpenInVsCodeCommand(distro, project))
        {
            Title = project.Name,
            Subtitle = subtitle,
            Icon = ChooseIcon(project),
            Tags = project.Tags.Take(MaxTagChips).Select(t => new Tag { Text = t }).ToArray(),
            MoreCommands = more.ToArray(),
        };
    }
}
