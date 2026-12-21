using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.CommandPalette.Extensions;

namespace ManiCommandPalette;

// Keep this GUID in sync with Package.appxmanifest and installer\setup.iss.
[Guid("85d5a061-11f0-450f-b555-7a9ba4b72185")]
public sealed partial class ManiExtension : IExtension, IDisposable
{
    private readonly ManualResetEvent _extensionDisposedEvent;
    private readonly ManiCommandsProvider _provider = new();

    public ManiExtension(ManualResetEvent extensionDisposedEvent)
    {
        _extensionDisposedEvent = extensionDisposedEvent;
    }

    public object? GetProvider(ProviderType providerType)
    {
        return providerType switch
        {
            ProviderType.Commands => _provider,
            _ => null,
        };
    }

    public void Dispose() => _extensionDisposedEvent.Set();
}
