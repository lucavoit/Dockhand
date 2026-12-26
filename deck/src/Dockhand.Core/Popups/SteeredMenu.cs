using Dockhand.Core.Rings;

namespace Dockhand.Core.Popups;

/// <summary>
/// The open menu, whatever its look, for the PC's mouse and keyboard. A ring always listens to them; a list or
/// dial only when they opened it, so that one opened on the deck never takes a click from a program.
/// </summary>
public sealed class SteeredMenu(ActionRing ring, PopupMenus menus)
{
    /// <summary>Never waits: the mouse hook asks this for every event of the PC.</summary>
    public bool IsOpen => ring.IsOpen || menus.IsSteered;

    /// <summary>It closes when the button or key that opened it is let go.</summary>
    public bool IsHeld => ring.IsHeld || menus.IsHeld;

    /// <summary>Raised when <see cref="IsOpen"/> may have changed.</summary>
    public event Action<bool>? OpenChanged
    {
        add
        {
            ring.OpenChanged += value;
            menus.SteeredChanged += value;
        }
        remove
        {
            ring.OpenChanged -= value;
            menus.SteeredChanged -= value;
        }
    }

    /// <summary>Opens a menu of the profile. False if it can't open now.</summary>
    public bool Open(string menu, bool held) => menus.Open(menu, held);

    public void Move(int x, int y) => ring.Move(x, y);

    /// <summary>What opened it was let go.</summary>
    public void Release()
    {
        ring.Release();
        menus.Release();
    }

    /// <summary>A left click. On a list or dial it takes the choice, wherever it is.</summary>
    public void Click(int x, int y)
    {
        if (ring.IsOpen)
            ring.Click(x, y);
        else
            menus.Confirm();
    }

    public void Confirm()
    {
        if (ring.IsOpen)
            ring.Confirm();
        else
            menus.Confirm();
    }

    public void Turn(int delta)
    {
        if (ring.IsOpen)
            ring.Turn(delta);
        else
            menus.Turn(delta);
    }

    public void Cancel()
    {
        ring.Cancel();
        if (menus.IsSteered)
            menus.Cancel();
    }
}
