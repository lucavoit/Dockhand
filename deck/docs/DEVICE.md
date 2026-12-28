# The device protocol (AKP03 family)

Reverse engineered by the open-source Rust crates [mirajazz](https://github.com/4ndv/mirajazz) (v0.16) and [ajazz-sdk](https://github.com/mishamyrt/ajazz-sdk) (v0.2.1); values below are from their source. Mirabox does not publish a spec. 

## Transport and identity

- USB HID, vendor interface **usage page `0xFFA0`, usage `0x0001`**. Open only that interface.
- Output reports: report ID `0x00` + **1024-byte** payload, zero padded. Input reports: 512 bytes.
- Firmware version: feature report `0x01`.

| Variant | VID | PID | Protocol | Key image | Key-up events |
|---|---|---|---|---|---|
| AKP03 | `0x0300` | `0x1001` | v2 | 60×60 JPEG | no |
| AKP03R | `0x0300` | `0x1003` | v2 | 60×60 JPEG | no |
| AKP03E | `0x0300` | `0x3002` | v3 | 60×60 JPEG | yes |
| AKP03R rev 2 | `0x0300` | `0x3003` | v3 | 64×64 JPEG, rotated 90° | yes |

Boot logo: 320×240 JPEG, rotated 90°. Which variant you have decides whether hold/long-press can work.

## Commands (host → device)

Every command starts with `00 43 52 54 00 00` (`\0CRT\0\0`) and an ASCII verb:

| Verb | Bytes after header | Meaning |
|---|---|---|
| `DIS` | `44 49 53` | Wake/initialise display. Send first. |
| `LIG` | `4C 49 47 00 00 <pct>` | Brightness 0–100. |
| `CONNECT` | `43 4F 4E 4E 45 43 54` | Keep-alive; without it the device falls back to its idle screen. |
| `CLE` | `43 4C 45 00 00 00 <key+1 \| FF>` | Clear one key or all. v2+ needs this explicitly to blank the screen. |
| `BAT` | `42 41 54 00 00 <len_hi> <len_lo> <key+1>` | Announce a key image of `len` bytes, then stream the JPEG in 1024-byte chunks (report ID `00` + data, zero padded). |
| `STP` | `53 54 50` | Commit pending images. Send several `BAT`s, then one `STP`. |
| `LOG` | `4C 4F 47 00 00 <len_hi> <len_lo>` | Upload boot logo, streamed like `BAT`. |
| `HAN` | `48 41 4E` | Sleep (screen off). |
| `CLE … DC` + `HAN` | `43 4C 45 00 00 44 43` | Clean disconnect. |
| `MOD` | `4D 4F 44 00 00 <0x30+mode>` | Device mode; some firmware needs it before other commands. |
| `LBLIG` / `SETLB` | `4C 42 4C 49 47 <pct>` / `53 45 54 4C 42 (r g b)×n` | Knob LED brightness / colours, on models that have LEDs. |

## Input (device → host)

- Valid reports start with `ACK` (`41 43 4B`). **Byte 9** is the control, **byte 10** the state (1 down / 0 up, v3 only).
- `0x01–0x06` display keys; `0x25`, `0x30`, `0x31` the three plain buttons.
- Knob turns: `0x90/0x91` (knob 0 CCW/CW), `0x50/0x51` (knob 1), `0x60/0x61` (knob 2). Knob presses: `0x33`, `0x35`, `0x34`.

## Budget

A 60×60 JPEG at good quality is about 2–4 KB, i.e. 2–4 packets. All six keys are ~20 packets, a few milliseconds over USB. Refreshing the whole deck is cheap; what costs time in practice is waiting on things *before* the upload.

## Sources

- mirajazz 0.16.0 source and README (protocol versions, commands, AKP03 example): <https://github.com/4ndv/mirajazz>
- ajazz-sdk 0.2.1 source (device table, command codes, input parser): <https://github.com/mishamyrt/ajazz-sdk>
- OpenDeck (reference for how others solved this, GPL-3.0): <https://github.com/nekename/OpenDeck>
- Mirabox StreamDock Plugin SDK (what the official plugin model looks like): <https://github.com/MiraboxSpace/StreamDock-Plugin-SDK>
