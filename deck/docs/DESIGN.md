# How Dockhand works

Dockhand is one background process per user, and the editor is a second one that runs only while it is open. Why it is
built like this is in [DECISIONS.md](DECISIONS.md).

```
 sign-in ──► Dockhand (tray icon)
             ├─ device      reads presses, sends pictures, notices unplugging and sleep
             ├─ runtime     finds the action for a press on the current page
             ├─ actions     draw their key and do their job
             ├─ services    what actions need: Toggl, weather, usage, songs
             └─ pipe        the editor and "Dockhand ctl" talk to it here
 profile.json ◄── the editor writes it, Dockhand notices and applies it
```

## Keys light up at once

1. Task Scheduler (Windows) or the autostart entry (Linux) starts Dockhand at sign-in, without the delay of the Startup folder.
2. Every picture sent to the deck is also saved, already encoded and turned the right way. When the deck opens, all saved
   pictures go out before any action or service is loaded.
3. A key without a saved picture first draws a placeholder from its settings alone.
4. When services are ready, actions draw the real thing. A picture is sent only if it changed.
5. Waking up, unplugging and USB resets take the same path again.

## Services start before the actions that need them

An action names what it needs as constructor parameters:

```csharp
public sealed class WeatherAction(WeatherService weather) : DeckAction<WeatherKeySettings>
```

- The services start in the order in which they need each other, side by side where possible.
- A service calls `Ready()` when it can answer. Until then its keys show the placeholder with a small dot.
- One that fails is started again after 1 second, then 2, up to 60.
- With `StartOnFirstUse` it starts only when a key needs it.
- `ProcessService` wraps a separate program: it starts hidden, waits for a port or an address, and ends with Dockhand.

[How to add one](DEVELOPING.md#adding-a-service)

## Safety

- **Only this code runs.** There are no plugins and no downloads of code, apart from new versions of Dockhand itself, which are
  checked against the checksums of the release.
- **Secrets** are in Windows Credential Manager or the Linux desktop's password store. The profile only has their names.
- **Each service lists the hosts it talks to,** and its HTTP client refuses all others. That guards against mistakes; it isn't
  a sandbox.
- **The control pipe** can be opened by your user only.
- **Other apps** connect on `127.0.0.1` only, and each needs your OK once ([CONNECT.md](CONNECT.md#security)).
- **The phone remote** is the only port open to the network, off by default, and its link has a token.
