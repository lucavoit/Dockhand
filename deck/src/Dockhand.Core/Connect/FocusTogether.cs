namespace Dockhand.Core.Connect;

/// <summary>What Pensum says about its focus mode (docs/CONNECT.md, "Together with Pensum").</summary>
/// <param name="On">Focus mode is on.</param>
/// <param name="Visits">Calmilla may come to Dockmar's key meanwhile.</param>
/// <param name="Quiet">The keys of everything else fade meanwhile.</param>
public sealed record FocusState(bool On = false, bool Visits = false, bool Quiet = false);

/// <summary>Pensum's focus mode on the deck. It lasts only as long as Pensum is listening.</summary>
public sealed class FocusTogether
{
    public const string Partner = "pensum";

    private readonly ConnectHub _hub;
    private volatile FocusState _state = new();

    public FocusTogether(ConnectHub hub)
    {
        _hub = hub;
        hub.Unsubscribed += app =>
        {
            if (app == Partner && !hub.IsOnline(app))
                Update(new());
        };
    }

    public event Action? Changed;

    private FocusState State => _state.On && _hub.IsOnline(Partner) ? _state : new();

    /// <summary>Calmilla sits with Dockmar.</summary>
    public bool Visiting => State.Visits;

    /// <summary>Other apps' keys are faded.</summary>
    public bool Quiet => State.Quiet;

    public void Update(FocusState state)
    {
        if (_state == state)
            return;
        _state = state;
        Changed?.Invoke();
    }
}
