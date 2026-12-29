using Dockhand.Core.Configuration;
using Dockhand.Device;

namespace Dockhand.Editor;

/// <summary>Turning integrations off and on. All of it is part of the profile, so Undo takes it back.</summary>
public sealed partial class EditorSession
{
    /// <summary>The editor was closed; an answer from the deck can still come after that.</summary>
    internal bool IsClosed => _disposed;

    public Integrations Integrations => Catalog.Registry.Integrations;

    /// <summary>An integration's name: a built-in one's, or the connected app's.</summary>
    public string IntegrationName(string id) => Integrations.BuiltIn.FirstOrDefault(i => i.Id == id)?.Name
        ?? Catalog.ConnectedApps.FirstOrDefault(a => string.Equals(Integrations.OfApp(a.Id), id, StringComparison.OrdinalIgnoreCase))?.Name
        ?? id[(id.IndexOf(':') + 1)..];

    /// <summary>The menus that can be picked: all but those of integrations that are off.</summary>
    public IReadOnlyList<string> OfferedMenus => [.. Menus.Where(m => !Integrations.IsMenuOff(MenuOf(m)) && HereOnly.HasIntegration(Integrations.OfMenu(MenuOf(m))))];

    /// <summary>The integration a press belongs to, if that is off.</summary>
    public string? OffOf(string? action, string? menu) =>
        Integrations.OfPress(action, menu, Document.Profile) is { } id && Integrations.IsOff(id) ? id : null;

    /// <summary>The controls that use it, on all pages and pads.</summary>
    public IReadOnlyList<(string Page, Control Control)> UsesOf(string integration) => Integrations.UsesOf(integration, Document.Profile);

    /// <summary>Turns an integration off. What uses it is kept, or taken off the controls with <paramref name="remove"/>.</summary>
    public void TurnOff(string integration, bool remove = false)
    {
        if (Integrations.IsOff(integration))
            return;
        Document.Edit(p =>
        {
            p.Off = [.. p.Off ?? [], integration];
            if (remove)
                Integrations.RemoveFrom(integration, p);
        }, mergeKey: null);
        Revision++;
        Changed?.Invoke();
    }

    public void TurnOn(string integration)
    {
        if (!Integrations.IsOff(integration))
            return;
        Document.Edit(p =>
        {
            p.Off!.RemoveAll(o => string.Equals(o, integration, StringComparison.OrdinalIgnoreCase));
            if (p.Off.Count == 0)
                p.Off = null;
        }, mergeKey: null);
        Revision++;
        Changed?.Invoke();
    }
}
