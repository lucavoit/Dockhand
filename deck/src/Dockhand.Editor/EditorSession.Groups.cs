using System.Text.Json;
using Dockhand.Core.Configuration;
using Dockhand.Device;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Key groups: neighbouring keys that show one picture together. Their presses stay per key.</summary>
public sealed partial class EditorSession
{
    /// <summary>The editor's deck is the 3 × 2 grid of the AKP03.</summary>
    public const int DeckColumns = 3, DeckRows = 2;

    private Page? CurrentPage => Document.Profile.Pages.GetValueOrDefault(Page);

    public (KeyGroup Group, int Column, int Row)? GroupCell(int key) => CurrentPage?.GroupOf(key, DeckColumns);

    /// <summary>A stand-in for a group of kind "app" in the editor: the name of the app's action on the first key (the app's live content only exists on the deck).</summary>
    private GroupAppFace? AppFaceOf(KeyGroup group)
    {
        if (group.Show != GroupOptions.AppKind || SlotOf(Control.Key(group.KeyAt(0, 0, DeckColumns))) is not { } slot)
            return null;
        var id = slot.Display?.Action is { Length: > 0 } shown ? shown : slot.Action;
        var registration = Catalog.Registry.Get(id);
        return id.Length == 0 ? null : new GroupAppFace(slot.Title ?? registration?.DisplayName ?? id, "\u2026", 0.6, null, null, null);
    }

    public KeyGroup? GroupOf(int key) => GroupCell(key)?.Group;

    /// <summary>Changes when a group is made, removed or reshaped, or changes kind: the inspector rebuilds then, not while text is typed.</summary>
    public string GroupsKey => CurrentPage?.Groups is { } groups ? string.Join(';', groups.Select(g => $"{g.Column},{g.Row},{g.Columns},{g.Rows},{g.Indicator},{PictureAt(g)},{g.Carousel?.Turn},{g.Carousel?.Seconds},"
        + string.Join('/', g.Pictures.Select(p => $"{p.Show}:{p.Press}:{string.Join('+', p.Actions?.Select(a => a?.Action) ?? [])}")))) : "";

    /// <summary>True if a group of this size fits with <paramref name="key"/> as its top left key and takes no key of another group.</summary>
    public bool CanGroup(int key, int columns, int rows)
    {
        var (column, row) = (key % DeckColumns, key / DeckColumns);
        if (column + columns > DeckColumns || row + rows > DeckRows)
            return false;
        var wanted = new KeyGroup { Column = column, Row = row, Columns = columns, Rows = rows };
        return !(CurrentPage?.Groups ?? []).Any(g => g.Overlaps(wanted));
    }

    public void CreateGroup(int key, int columns, int rows)
    {
        if (!CanGroup(key, columns, rows))
            return;
        var group = new KeyGroup { Column = key % DeckColumns, Row = key / DeckColumns, Columns = columns, Rows = rows };
        Document.Edit(p => (p.Pages[Page].Groups ??= []).Add(group));
        Changed?.Invoke();
    }

    private (string Page, KeyGroup Group, int At)? _picture;

    /// <summary>Which of a group's pictures is open in the sidebar; the editor's deck shows that one.</summary>
    public int PictureAt(KeyGroup group) =>
        _picture is { } open && open.Page == Page && (open.Group.Column, open.Group.Row) == (group.Column, group.Row) ? Math.Clamp(open.At, 0, group.Pictures.Count - 1) : 0;

    public void OpenPicture(KeyGroup group, int at)
    {
        _picture = (Page, group, at);
        Changed?.Invoke();
    }

    /// <summary>Adds a picture with the presses that suit it, and opens it.</summary>
    public void AddPicture(KeyGroup group, string show)
    {
        if (group.Pictures.Count >= KeyCarousel.MaxItems)
            return;
        ChangePictures(group, pictures =>
        {
            if (pictures.Count == 1 && group.Indicator == GroupLayouts.Off)
                group.Indicator = GroupLayouts.IconOnly; // what a key does changes with the picture now
            var picture = new GroupPicture { Show = show };
            if (show == GroupOptions.MediaKind)
            {
                (picture.Press, picture.Actions) = (GroupPicture.Each, [.. (group.Count == 2 ? new[] { "playPause", "next" } : ["previous", "playPause", "next"])
                    .Select(k => new Slot { Action = "media.key", Settings = JsonSerializer.SerializeToElement(new { key = k }) })]);
            }
            else if (show == GroupOptions.StatsKind)
                (picture.Press, picture.Actions) = (GroupPicture.One, [TaskManager()]);
            pictures.Add(picture);
        });
        OpenPicture(group, group.Pictures.Count - 1);
    }

    internal static Slot TaskManager() => new() { Action = "system.launch", Title = T("Task Manager", "Task-Manager"), Settings = JsonSerializer.SerializeToElement(new { path = "taskmgr.exe", label = T("Tasks", "Tasks") }) };

    public void MovePicture(KeyGroup group, int from, int to)
    {
        var count = group.Pictures.Count;
        if (from == to || from < 0 || to < 0 || from >= count || to >= count)
            return;
        ChangePictures(group, pictures =>
        {
            var moved = pictures[from];
            pictures.RemoveAt(from);
            pictures.Insert(to, moved);
        });
        OpenPicture(group, to);
    }

    public void RemovePicture(KeyGroup group, int at)
    {
        var count = group.Pictures.Count;
        if (count < 2 || at < 0 || at >= count)
            return;
        var open = PictureAt(group);
        ChangePictures(group, pictures => pictures.RemoveAt(at));
        OpenPicture(group, open > at ? open - 1 : open);
    }

    /// <summary>Changes one picture. Edits of the same <paramref name="field"/> in quick succession are one undo step.</summary>
    public void ChangePicture(KeyGroup group, int at, Action<GroupPicture> edit, string? field = null) => ChangePictures(group, pictures =>
    {
        if (at < pictures.Count)
            edit(pictures[at]);
    }, field);

    public void ChangeTurning(KeyGroup group, Action<GroupCarousel> edit)
    {
        Document.Edit(_ => edit(group.Carousel ??= new GroupCarousel()), null);
        Changed?.Invoke();
    }

    private void ChangePictures(KeyGroup group, Action<List<GroupPicture>> edit, string? field = null)
    {
        var before = group.Fingerprint;
        Document.Edit(_ =>
        {
            List<GroupPicture> pictures = [.. group.Pictures];
            edit(pictures);
            group.SetPictures(pictures);
        }, field is null ? null : $"group {field} {Page} {group.Column},{group.Row}");
        if (group.Fingerprint != before)
            Changed?.Invoke();
    }

    /// <summary>What the sidebar's form for one picture says. The gap and the signs are for the whole group.</summary>
    public void SetPictureOptions(KeyGroup group, int at, JsonElement? values)
    {
        if (at == 0)
        {
            SetGroupOptions(group, values);
            return;
        }
        if (values is not { ValueKind: JsonValueKind.Object } v || v.Deserialize<GroupOptions>(ProfileJson.Options) is not { } options)
            return;
        var picture = group.Pictures[at];
        var first = group.Pictures[0];
        ChangePictures(group, pictures =>
        {
            group.CopyOptions(options);
            (picture.Show, picture.Layout, picture.Text, picture.Image) = (group.Show, group.Layout, group.Text, group.Image);
            pictures[0] = first;
        }, $"picture {at}");
    }

    public void SetGroupOptions(KeyGroup group, JsonElement? values)
    {
        if (values is not { ValueKind: JsonValueKind.Object } v || v.Deserialize<GroupOptions>(ProfileJson.Options) is not { } options)
            return;
        var before = group.Fingerprint;
        Document.Edit(_ => group.CopyOptions(options));
        if (group.Fingerprint != before)
            Changed?.Invoke();
    }

    public void RemoveGroup(KeyGroup group)
    {
        Document.Edit(p =>
        {
            var page = p.Pages[Page];
            page.Groups?.Remove(group);
            if (page.Groups is { Count: 0 })
                page.Groups = null;
        });
        Changed?.Invoke();
    }

    /// <summary>Whether a key of a group names its action on the picture: null = as the group says.</summary>
    public void SetIndicator(Control control, string? mode)
    {
        if (SlotOf(control) is not { } slot || slot.Indicator == mode)
            return;
        slot.Indicator = mode;
        Document.Set(Page, control, slot, $"indicator {Page} {control}");
        Changed?.Invoke();
    }
}
