using Microsoft.CommandPalette.Extensions;
using Microsoft.CommandPalette.Extensions.Toolkit;
using ManiCommandPalette.Pages;
using ManiCommandPalette.Services;

namespace ManiCommandPalette;

public partial class ManiCommandsProvider : CommandProvider
{
    private readonly ICommandItem[] _commands;

    public ManiCommandsProvider()
    {
        Id = "ManiCommandPalette";
        DisplayName = "Mani";
        Icon = IconHelpers.FromRelativePath("Assets\\StoreLogo.png");
        Settings = ManiSettings.Instance.Settings;

        // Load the persisted list and start any due background refresh, so the first palette open is instant.
        ManiConfigService.Instance.Warmup();

        _commands =
        [
            new CommandItem(new ManiProjectsPage())
            {
                Title = "Mani Projects",
                Subtitle = "Open mani projects in VS Code (WSL)",
            },
        ];
    }

    public override ICommandItem[] TopLevelCommands() => _commands;
}
