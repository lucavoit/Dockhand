using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>How new versions look in the editor. Everything else about them comes from otter-kit.</summary>
internal static class UpdateParts
{
    public static UpdateLook Look { get; } = new("Dockhand", T,
        () => new(Ui.Card, Ui.Text, Ui.Dim, Ui.Line, Ui.Raised, Ui.Amber, Ui.AmberHover, Ui.OnAmber, Ui.AmberInk, Ui.AmberSoft, Ui.AmberSoft, Ui.AmberInk),
        () => T("Your keys and pages stay as they are.", "Deine Tasten und Seiten bleiben, wie sie sind."), () => Otter.Helpmut, 9);
}
