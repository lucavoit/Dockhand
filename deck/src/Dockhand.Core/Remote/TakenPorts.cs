namespace Dockhand.Core.Remote;

/// <summary>Ports that another program uses, so that the settings can say why something doesn't answer. null = all is well.</summary>
public sealed class TakenPorts
{
    public int? Remote { get; set; }
    public int? Connect { get; set; }
}
