using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Device;

namespace Dockhand.Core.Runtime;

/// <summary>
/// Key groups with several pictures, or with actions of their own (see <see cref="GroupPicture"/>). As with
/// carousel keys, everything a key can do has a binding of its own, and the one that counts right now is
/// the one in <see cref="_bindings"/>.
/// </summary>
public sealed partial class DeckRuntime
{
    /// <summary>The groups of the page on show that need this, by their first key.</summary>
    private readonly Dictionary<int, GroupTurn> _groupTurns = new();

    /// <summary>Which picture showed last, so that a page looks the same when you come back to it.</summary>
    private readonly Dictionary<(string Page, int First), int> _groupAt = new();

    private sealed class GroupTurn(KeyGroup group, int columns, CarouselTurner turner, string keysKey)
    {
        /// <summary>As the profile has it. Replaced when only the look was edited.</summary>
        public KeyGroup Group { get; set; } = group;

        public int[] Keys { get; } = [.. group.Keys(columns)];
        public CarouselTurner Turner { get; set; } = turner;

        /// <summary>Changes when the keys' bindings have to be made again.</summary>
        public string KeysKey => keysKey;

        /// <summary>For each key, its binding for every picture. The same one for all pictures that leave the key its own action.</summary>
        public Dictionary<Control, IReadOnlyList<Binding>> Faces { get; } = [];

        public Dictionary<Control, Binding> Own { get; } = [];

        /// <summary>What was pressed gets the release too, even if another picture shows by then.</summary>
        public Dictionary<Control, Binding> Pressed { get; } = [];

        /// <summary>The song that played at the last look; null before the first one.</summary>
        public string? Song { get; set; }

        public GroupCarousel Settings => Group.Carousel ?? new GroupCarousel();
        public bool Turns => Group.More is { Count: > 0 };
        public bool TurnsByHolding => Turns && Settings.Turn == KeyCarousel.ByHolding;
        public KeyGroup View => Group.Showing(Turner.At);
    }

    private GroupTurn? TurnOf(Control control)
    {
        if (control.Type != ControlType.Key)
            return null;
        lock (_gate)
            return _groupTurns.Values.FirstOrDefault(g => g.Keys.Contains(control.Index));
    }

    private bool GroupTurnsByHolding(Control control) => TurnOf(control) is { TurnsByHolding: true };

    /// <summary>Brings <see cref="_groupTurns"/> in line with a page. Call within the lock, before its bindings are made.</summary>
    private void SyncGroupTurns(string page, Page definition, int displayKeys, bool afresh)
    {
        if (afresh)
            _groupTurns.Clear();
        var columns = ColumnsOf(displayKeys);
        var wanted = (definition.Groups ?? []).Where(g => g.TakesPart && g.Keys(columns).All(k => k < displayKeys)).ToDictionary(g => g.KeyAt(0, 0, columns));
        foreach (var gone in _groupTurns.Keys.Except(wanted.Keys).ToList())
            _groupTurns.Remove(gone);
        foreach (var (first, group) in wanted)
        {
            var pictures = group.Pictures;
            var holding = group is { More.Count: > 0, Carousel.Turn: KeyCarousel.ByHolding };
            var key = $"\u0001group {group.Columns}x{group.Rows} {holding} "
                + string.Join('\u0002', pictures.Select(p => string.Join('\u0003', Enumerable.Range(0, group.Count).Select(i => FingerprintOf(p.ActionOf(i))))));
            CarouselTurner Turner(int at) => new(pictures.Count, group.Carousel?.Seconds ?? KeyCarousel.DefaultSeconds, attention: false, at, Environment.TickCount64);
            if (_groupTurns.GetValueOrDefault(first) is not { } known || known.KeysKey != key)
            {
                _groupTurns[first] = new GroupTurn(group, columns, Turner(_groupAt.GetValueOrDefault((page, first))), key);
                continue;
            }
            if (known.Settings.Seconds != (group.Carousel?.Seconds ?? KeyCarousel.DefaultSeconds))
                known.Turner = Turner(known.Turner.At);
            known.Group = group;
        }
    }

    /// <summary>The bindings of a key in such a group; returns the one that counts now.</summary>
    private Binding CreateGroupKey(Control control, Slot? slot, GroupTurn group, string? fingerprint)
    {
        var own = slot is null ? new Binding(this, control, new Slot(), new DisplayOnlyAction(), [], _log) : CreateCarousel(control, slot) ?? CreateBinding(control, slot);
        var cell = Array.IndexOf(group.Keys, control.Index);
        var faces = group.Group.Pictures.Select(p => p.SlotOn(slot, cell) is { } mine ? CreateBinding(control, mine) : own).ToList();
        IReadOnlyList<Binding> all = [.. own.Family, .. faces.Where(f => f != own)];
        foreach (var binding in all)
        {
            binding.Fingerprint = fingerprint;
            binding.Family = all;
            if (slot is { Action.Length: > 0 })
                binding.CountedAs = slot.Action;
        }
        (group.Faces[control], group.Own[control]) = (faces, own);
        return faces[group.Turner.At];
    }

    /// <summary>Lets <paramref name="turn"/> change which picture a group shows, and shows it.</summary>
    private void Turn(GroupTurn group, Func<CarouselTurner, bool> turn)
    {
        List<Binding> shown = [];
        lock (_gate)
        {
            if (!_groupTurns.ContainsValue(group) || !turn(group.Turner))
                return; // another page meanwhile, or nothing changed
            foreach (var (control, faces) in group.Faces)
            {
                _bindings[control] = faces[group.Turner.At];
                shown.Add(faces[group.Turner.At]);
            }
            _groupAt[(_page, group.Keys[0])] = group.Turner.At;
        }
        foreach (var binding in shown)
            binding.RequestRedraw();
    }

    private List<GroupTurn> GroupTurns()
    {
        lock (_gate)
            return [.. _groupTurns.Values.Where(g => g.Turns)];
    }

    private void TickGroupTurns()
    {
        foreach (var group in GroupTurns())
        {
            LookForSong(group);
            if (_popups?.IsOpen != true)
                Turn(group, t => t.Tick(Environment.TickCount64));
        }
    }

    private void LookForSong(GroupTurn group)
    {
        var at = group.Group.Pictures.ToList().FindIndex(p => p.Show == GroupOptions.MediaKind);
        if (at < 0 || !group.Settings.Songs)
            return;
        var before = group.Song;
        group.Song = Groups?.Track() is { Playing: true } track ? $"{track.Title}\u0001{track.Artist}" : before ?? "";
        if (before is not null && before != group.Song && _popups?.IsOpen != true)
            Turn(group, t => t.Bring(at, Environment.TickCount64));
    }

    /// <summary>The binding a touch of a group's key is meant for.</summary>
    private Binding? AimGroup(Control control, Binding? binding, InputKind kind, bool releases)
    {
        if (TurnOf(control) is not { } group)
            return binding;
        if (kind == InputKind.Up)
        {
            lock (_gate)
            {
                group.Turner.Release();
                return group.Pressed.Remove(control, out var pressed) ? pressed : binding;
            }
        }
        if (_popups?.IsOpen != true)
            Turn(group, t => t.Press(Environment.TickCount64, releases));
        lock (_gate)
        {
            binding = _bindings.GetValueOrDefault(control);
            if (releases && binding is not null)
                group.Pressed[control] = binding;
        }
        return binding;
    }

    /// <summary>The group as it looks right now: with the picture whose turn it is.</summary>
    private KeyGroup ViewOf(KeyGroup group, int columns)
    {
        lock (_gate)
            return _groupTurns.GetValueOrDefault(group.KeyAt(0, 0, columns)) is { Turns: true } turn ? turn.View : group;
    }
}
