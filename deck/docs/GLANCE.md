# Glance, trains, weather and water

## Glance

![Glance: all cards, one route in full, and the key for the next departure](images/glance.png)

*Glance* is a menu that only shows things. It opens with all cards; turn the knob to go through them one by one, each with
everything it knows. A press closes it, and so do 8 seconds without a turn (`seconds`, 0 = it stays open). With `"look": "single"` it
starts with the first card instead.

In the editor, click *Glance* on the shelf's *Menus* tab. Cards can be added, sorted, renamed, hidden and removed, and each has its own
settings. The same kind can be there several times, e.g. one *Train and bus* card per route. You can also make more menus of this kind.

| Card | `show` | Settings |
|---|---|---|
| Train and bus | `departures` | The route (below), and `count`: departures in the overview, 1 to 4 |
| Weather | `weather` | The place (below), `rain`: say when it rains next, `days`: 0 to 3 days in the overview |
| Water | `water` | `next`: the next drink in the overview. On its own page also the last 7 days. Goal and glass: see [Water](#water) |
| Toggl | `toggl` | `today` (today's hours), `goal` (hours a day, shown as a bar) |
| PC | `pc` | `processor`, `memory`, `graphics`, `temperature`: what the overview shows |
| AI usage | `ai` | `provider` (claude, copilot), `claudeLimit` |
| Countdown | `countdown` | `date` (2027-07-10), `everyYear` |

```jsonc
"Glance": { "show": "glance", "cards": [
  { "show": "departures", "name": "To work", "settings": { "from": { … }, "fromWalk": 6, "to": { … }, "backFrom": "13:00" } },
  { "show": "pc" }, { "show": "toggl", "hidden": true } ] }
```

A route has these settings, on the card and on the `info.departure` key:

- `from` and `to`: type a stop in the editor and pick it from the results. `alsoFrom` and `alsoTo` add a second stop on each side,
  e.g. the bus stop next to the station. Only direct rides are shown, trains and buses in one list.
- `fromWalk`, `alsoFromWalk`: minutes on foot to those stops. What you can't reach any more is left out, and Glance says when to go.
- `backFrom`: from this time until midnight the route is shown the other way round, with `backWalk` minutes to the stop there.
- `show` (trains and buses, only trains, only buses and trams) and `lines` (e.g. `["S1", "100"]`; empty = all).
- `source`: where the data comes from.

The first source is [Transitous](https://transitous.org), a free service run by volunteers, with
[timetables of many countries](https://transitous.org/sources/). Whether delays are known depends on the operator; without them the card says
*timetable*. Dockhand asks only while a key or a card shows the route: every 2 minutes before a departure, otherwise every 10 to 30.

## Weather

![Weather: six keys, and the card in Glance](images/weather.png)

The weather card and the `info.weather` key share these settings:

- `place`: type a town in the editor and pick it. For two places, add a card or key for each.
- `units`: `celsius` (with km/h) or `fahrenheit` (with mph).
- `rainFrom`: how likely rain has to be, in percent, before it is mentioned (60).
- `source`: where the forecast comes from.

The first source is [meteoblue](https://www.meteoblue.com). It needs a key, which is [free for a year](https://docs.meteoblue.com/en/weather-apis/free-weather-api/overview);
the editor asks for it at *Place* and keeps it in Windows Credential Manager. Every forecast uses up some of the key's credits, so
Dockhand asks at 6:00, 12:00 and 18:00, once for each place, and remembers the answer over a restart. What the *rain* key says can
therefore be a few hours old.

## Water

![Water: six keys, and the card in Glance](images/water.png)

One press logs a glass. There is no fixed timer: the day's goal is spread evenly over your hours, and a glass is due when you are
behind. Drink more now and the next one comes later. A reminder is only an amber frame on the key that shows the next drink, with no
sound and no window.

These settings are the same for all water keys and the card. Change them on any of them; the profile keeps them once:

```jsonc
"shared": { "water": { "goal": 2, "glass": 250, "from": 9, "until": 18, "onlyWithToggl": false } }
```

- `goal` in liters (2 is only a number to start with), `glass` in ml.
- `from`, `until`: the hours in which you want to be reminded.
- `onlyWithToggl`: remind only while a Toggl timer runs.

To take back a wrong press, add a double or long press with *Takes the last one back*. The log is the file `water.json` next to
Dockhand's other data; it stays on your PC. A streak counts the days in a row at your goal and skips days without any drink.
