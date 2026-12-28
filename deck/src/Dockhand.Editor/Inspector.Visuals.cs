using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using KeyCanvas = Dockhand.Core.Rendering.KeyCanvas;
using KeyRenderer = Dockhand.Core.Rendering.KeyRenderer;
using KeyStyle = Dockhand.Core.Rendering.KeyStyle;
using LiveKey = Dockhand.Core.Rendering.LiveKey;
using LiveLook = Dockhand.Core.Rendering.LiveLook;
using LiveStateAttribute = Dockhand.Core.Rendering.LiveStateAttribute;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The parts of the inspector for <see cref="VisualSettings"/>: on a key its live states, under Deck the screens for the whole deck.</summary>
internal sealed partial class Inspector
{
    private void BuildLive(DeckControl control, Slot slot)
    {
        var states = _session.StatesOf(slot);
        if (states.Count == 0)
            return;
        var on = _session.Visuals.LiveStates;
        var card = Folded("live", T("Live states", "Live-Zustände"), on ? T("How this key looks in each state. What you leave empty looks as usual.", "Wie diese Taste in jedem Zustand aussieht. Was du leer lässt, sieht aus wie immer.") : T("Live states are off. You turn them on under Deck.", "Live-Zustände sind aus. Du schaltest sie unter „Deck“ ein."));
        if (!on)
            return;
        // A color set for the whole key counts for its states too, so it isn't a preset.
        var ownColor = slot.Settings is { ValueKind: JsonValueKind.Object } s && s.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.String && c.GetString() is { Length: > 0 };
        foreach (var state in states)
        {
            var sample = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), ClipToBounds = true };
            void Show() => sample.Child = new Image { Source = new Bitmap(new MemoryStream(StateSample(states, state, _session.SlotOf(control) ?? slot))) };
            Show();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0) };
            head.Children.Add(sample);
            head.Children.Add(new TextBlock { Text = state.Name, FontWeight = Avalonia.Media.FontWeight.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            card.Children.Add(head);

            static JsonElement? Json(object? value) => value is null ? null : JsonSerializer.SerializeToElement(value);
            var fields = SettingsSchema.ForSettings(typeof(LiveLook)).Select(f => f.Key switch
            {
                "color" => f with { Default = ownColor || state.Color.Length == 0 ? null : Json(state.Color), Description = state.Color.Length == 0 ? T("Without one, the project's color.", "Ohne eigene gilt die Farbe des Projekts.") : null },
                "look" => f with { Default = Json(state.Look), Choices = state.Progress ? LiveLook.Measured : LiveLook.Simple },
                _ => f with { Default = Json(state.Pulse) },
            }).ToList();
            var values = slot.Live?.GetValueOrDefault(state.Id) is { } own ? JsonSerializer.SerializeToElement(own, ProfileJson.Options) : (JsonElement?)null;
            var editor = new SettingsEditor(fields, values);
            foreach (var field in fields)
            {
                var input = FieldEditor(editor, field, v =>
                {
                    _session.SetLive(control, state.Id, v);
                    Show();
                });
                card.Children.Add(input);
            }
        }
    }

    /// <summary>A small key in one state, without the action's own picture.</summary>
    private byte[] StateSample(IReadOnlyList<LiveStateAttribute> states, LiveStateAttribute state, Slot slot)
    {
        var style = KeyStyle.Merge(Themes.ForKey(_session.DeckStyle, slot, _session.Selected.Index), new KeyStyle { Live = new LiveKey(states, slot.Live) });
        return KeyRenderer.RenderPreviewPng(canvas =>
        {
            if (canvas.Live(state.Id, out var shown, state.Color.Length == 0 ? Dockhand.Core.Actions.Theme.Accent : null, state.Progress ? 0.6f : null))
                canvas.Circle(KeyCanvas.Center, KeyCanvas.Center, 24, canvas.IconColor(shown.Color));
        }, size: 80, style);
    }

    private void BuildLiveScreen()
    {
        var visuals = _session.Visuals;
        AddForm(Section(null), new VisualSettings { LiveStates = visuals.LiveStates }, v => _session.SetVisuals(x => x.LiveStates = v.LiveStates));
        var album = visuals.Album ?? new AlbumSettings();
        AddForm(Section(T("Album colors", "Albumfarben")), album, v => _session.SetVisuals(x => x.Album = v), f => f.Key == "keys" || album.Keys != AlbumSettings.None, reloadOn: "keys");
    }

    private static string MotionName(string key, string value) => SettingsSchema.ForSettings(typeof(MotionSettings)).First(f => f.Key == key).NameOf(value) is var name && German ? name : name.ToLowerInvariant();

    private void BuildMotionScreen()
    {
        var motion = Section(null);
        AddForm(motion, _session.Visuals.Motion ?? new MotionSettings(), v => _session.SetVisuals(x => x.Motion = v));
        var check = Ui.Button(T("Check my deck's speed", "Tempo meines Decks prüfen"), "ghost", _session.Live ? T("All keys move for three seconds", "Alle Tasten bewegen sich drei Sekunden lang") : T("Start Dockhand to try this", "Starte Dockhand, um das auszuprobieren"));
        check.Name = "CheckSpeed";
        check.IsEnabled = _session.Live;
        check.HorizontalAlignment = HorizontalAlignment.Left;
        var result = Note("");
        result.IsVisible = false;
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            result.IsVisible = true;
            result.Text = T("Watch the keys: the bar should move without jumps\u2026", "Schau auf die Tasten: Der Balken sollte sich ohne Sprünge bewegen…");
            var speed = await _session.MeasureSpeedAsync();
            result.Text = speed is null ? T("No deck answered. Is it plugged in?", "Kein Deck hat geantwortet. Ist es angesteckt?")
                : T($"Your deck took {speed.PicturesPerSecond:0} pictures a second on all {speed.Keys} keys. ", $"Dein Deck hat {speed.PicturesPerSecond:0} Bilder pro Sekunde auf allen {speed.Keys} Tasten geschafft. ")
                    + (speed.IsFull ? T("That is enough for every animation.", "Das reicht für jede Animation.") : T("Animations take as long as planned, with fewer steps.", "Animationen dauern so lange wie geplant, mit weniger Schritten."));
            check.IsEnabled = _session.Live;
        };
        motion.Children.Add(check);
        motion.Children.Add(result);
    }

    /// <summary>Fields for a settings class. Changing <paramref name="reloadOn"/> builds the panel again, as other fields depend on it.</summary>
    private void AddForm<T>(StackPanel card, T current, Action<T> save, Func<SettingField, bool>? show = null, string? reloadOn = null) where T : class, new()
    {
        var fields = SettingsSchema.ForSettings(typeof(T));
        var editor = new SettingsEditor(fields, JsonSerializer.SerializeToElement(current, ProfileJson.Options));
        foreach (var field in fields.Where(f => show?.Invoke(f) != false))
        {
            var input = FieldEditor(editor, field, v =>
            {
                save(EditorSession.FromForm<T>(v));
                if (field.Key == reloadOn)
                    Avalonia.Threading.Dispatcher.UIThread.Post(Reload); // not from inside the selection event
            });
            card.Children.Add(input);
        }
    }
}
