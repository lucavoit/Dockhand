# How keys look

## Themes

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/themes-dark.png">
  <img alt="The theme picker: every theme shown on your own keys" src="images/themes-light.png">
</picture>

**Deck** > *Change theme* shows every theme on your own keys; a click switches. *Use on* picks between the whole deck and
the page you are on. Menus, the on-screen deck and the screensaver follow the theme.

- **Colors by role.** Background, text, two accents, active (a running timer, an open mic) and warning. Red stays red in
  every theme, and keys with a color of their own keep it.
- **Modern, Glass and Cartoon can't be changed.** Edit one and Dockhand saves your version as a new theme.
- **What wins:** the key's own look, then the page's theme, then the deck's. *Reset* under **Deck** removes the looks of
  single keys.
- **Add a theme** from a picture, from six ready-made schemes, or from a file: a Dockhand theme, a
  [Base16](https://github.com/tinted-theming/schemes) scheme (`.yaml`, `.json`) or a classic Winamp skin (`.wsz`, only its
  playlist colors and font). *Share* saves a theme as a `.dockhand-theme.json`. It holds looks only, so a theme from
  someone else can't run anything.
- **After the update** your old settings are a theme called *My deck*, and the keys look as they did.

```json
"theme": "Harbour",
"themes": {
  "Harbour": {
    "look": "glass", "icons": "two",
    "day": { "background": "#dfe7f7", "text": "#1b2140", "accent": "#4f46e5", "accent2": "#0284c7", "active": "#0f8a63", "warning": "#c2410c" },
    "night": { "background": "#0c2a35", "text": "#eaf6f2", "accent": "#7fe0c3", "accent2": "#8fd0ee", "active": "#7fe0c3", "warning": "#f3c777" }
  }
},
"pages": { "Media": { "theme": "Cartoon" } }
```

`icons` says which colors icons take: `one` (the accent), `two` (both accents in turn) or `varied` (by what the key does).
Without `night` a theme has the same colors all day.

### Holiday themes

![Halloween, Christmas, New Year and Easter on the same six keys](images/holidays.png)

Halloween, Christmas, New Year and Easter are one moving picture behind all keys, and each key reacts when you press it: a
ghost looks out, the snow falls off, a firework goes off, a chick hatches.

- **Movement:** *Full*, *Now and then* (something passes by every few seconds) or *None*. The movement stops while the
  deck sleeps or shows the screensaver, and a slower deck shows fewer pictures.
- **Switch on by date:** off until you turn it on, for each holiday by itself. The usual days are Halloween 14 before and 1
  after, Christmas 24 and 4, New Year 2 and 1, Easter 14 and 1; Easter's date is worked out for each year. If two
  overlap, the nearer holiday shows. Afterwards your own theme returns.
- **Another theme chosen meanwhile** sends the holiday away until next year. Choose the holiday theme to bring it back.
- **What stays:** warnings that fill a key, like a muted mic, cover the picture. Pages with their own theme, keys with
  their own background or look, and key groups don't take part. Album colors rest.

```json
"visuals": { "holidays": { "movement": "full", "dates": { "Christmas": { "on": true, "before": 24, "after": 4 } } } }
```

## Visuals

![Live states in four looks: plain, the Modern theme by day, the Glass theme at night, and the colors of an album cover](images/visuals.png)

All of this is set in the editor under **Deck**; the look of a single key's states is on the key, under *Display* > *Live states*.

- **Live states.** Keys change with what happens. Muted is a still red frame, a running timer closes a line around its
  key and turns amber near the end, PC load rises like water, and a Toggl timer you forgot has an amber frame. Only a
  finished timer pulses. Each state of each key has its own color, look (`icon`, `frame`, `glow`, `fill`, and for
  progress `edge`, `level`, `bar`) and pulse.
- **Day and night.** A theme can have two sets of colors. The deck shows the night ones all day, the day ones all day, or
  both in turn: at set times, or with Windows' light and dark mode. When they take turns, each has its brightness.
- **Album colors.** The music keys, or all keys, take their colors from the cover of the song: `icons` only, the whole
  `key`, or the `cover` itself spread over the deck. Warnings and live states stay as they are.
- **Animations.** A pressed key moves (`dip`, `ripple`, `bounce`, `invert`) and a page change does too (`split-flap`,
  `slide`, `deal`, `fade`). *Check my deck's speed* measures how many pictures a second your deck takes; a slower deck
  shows fewer steps in the same time.

Live states and animations are on. Album colors are off until you turn them on.

```json
"visuals": {
  "liveStates": true,
  "theme": { "switch": "time", "dayFrom": "07:00", "nightFrom": "19:00", "dayBrightness": 100, "nightBrightness": 70 },
  "album": { "keys": "music", "strength": "key", "backWhenPaused": true },
  "motion": { "press": "dip", "page": "split-flap", "speed": "normal" }
},
"pages": { "main": { "keys": [ { "action": "audio.mute", "live": { "muted": { "color": "#ff3355", "look": "fill", "pulse": true } } } ] } }
```

## The look of one key

A key's own `style` wins over the theme, field by field. The deck-wide `style` holds only the two sizes; the rest is in the [theme](#themes).

| Style field | Meaning |
|---|---|
| `preset` | `modern` (default: flat and quiet), `glass` (frosted pane over soft colour) or `cartoon` (bright pastel sticker, thick outline, rounded Fredoka font). |
| `font` | Any font family installed on the PC. Default: Segoe UI. |
| `textColor` | `#rrggbb`. Replaces white and grey text; coloured text (gauges, warnings, accents) keeps its colour so it still means something. |
| `textSize` | Percent of normal, 50–200. |
| `iconSize` | Percent of normal, 50–200. Icons stop growing where they would touch the label; without a label they can nearly fill the key. |
| `background` | `#rrggbb`. Replaces the action's background colour. |

## Icons

Keys with a `label`, `color` and `icon` (hotkey, text, launch, media, page, multi, Toggl) take
`"icon": "mic"`: any of the ~2,500 built-in [Lucide](https://lucide.dev/icons) icons by name;
`"icon": "brand:spotify"`: any of the ~3,400 [Simple Icons](https://simpleicons.org) brand logos,
drawn in the brand's own colour unless `color` is set; or the path of your own PNG, JPEG or animated GIF. Images
keep their colours unless `color` is set. The editor's icon picker starts with the icons on your deck and
common ones, and one search covers icons and brands by name and keyword. Brand logos are trademarks of their owners; some brands (Slack,
Microsoft Teams) asked Simple Icons to remove theirs, so use your own PNG for those.
