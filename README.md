# MixDesk

**A digital mixing console for Windows.** MixDesk is a software mixer in the look of a real hardware desk: a touchscreen
on top, motor faders, scribble strips and lit keys below. Route microphones, single apps (Discord, Spotify, games …)
and the PC sound to speakers, five headphone mixes, a stream mix and a recording mix, with EQ and dynamics on every channel.

*Deutsch weiter unten.*

![The full console](docs/screenshots/console.png)

| | |
|---|---|
| ![Channel page: EQ, gate, compressor](docs/screenshots/console-channel.png) | ![Sends of a channel to the eight mixes](docs/screenshots/console-sends.png) |
| ![MixDesk Compact, half a screen](docs/screenshots/compact.png) | ![Compact channel page](docs/screenshots/compact-channel.png) |

## Download

Grab `MixDesk-Setup-x.y.z.exe` from the [Releases](../../releases) page and run it. No admin rights needed, .NET is included.
The installer adds two programs: **MixDesk** (the full console, fullscreen) and **MixDesk Compact** (half a 1080p screen, 960×1080).
Both drive the same mixer, only one runs at a time.

Requirements: Windows 10 (version 2004 or newer) or Windows 11, 64-bit.

> The installer isn't code-signed yet, so Windows SmartScreen may warn on first launch ("More info" → "Run anyway").

## Features

- **Inputs:** microphones and line-ins, "PC sound" (all apps except MixDesk), single apps captured per process, and the
  loopback of any playback device.
- **Per channel:** gain, phase, high-pass, gate, compressor, 4-band parametric EQ (drag the curve on the screen), pan,
  fader, mute, solo and sends to all mixes (level, pre/post).
- **Apps in the console:** press **IM PULT** on an app channel and the app plays only through MixDesk (it is sent to a
  silent device), so fader, mute and EQ control what you hear. Given back to Windows when MixDesk closes.
- **8 mixes:** MAIN, HP1–HP5 (headphones), STR (stream/voice chat, e.g. VB-CABLE for Discord/OBS) and REC. Every mix has
  its own output device, fader, mute and limiter.
- **Works like a digital desk:** 4 layers of 12 strips (6 per bank in Compact), SEL keys, MIX keys with sends on fader,
  motor fader moves on layer changes and scene recalls, 8 scenes.
- **Two views:** the full console in true fullscreen (F11) and MixDesk Compact for half a screen. Switch on the SETUP page.
- Tray icon, start with Windows, low latency (2–20 ms safety buffer).

## Virtual cable

Own virtual sound cards need a kernel driver signed by Microsoft, so MixDesk uses an existing virtual cable:
install [VB-CABLE](https://vb-audio.com/Cable/), pick "CABLE Input" on the STR mix, and "CABLE Output" as microphone in Discord/OBS.

## Controls

- Knobs and faders: drag (Shift = fine), mouse wheel, double-click = default value
- Double-click a scribble strip to rename the channel, right-click a layer key to rename the layer
- Store a scene: SPEICHERN, then the scene number. Right-click a scene to delete it.

## Data

Settings and scenes live in `%APPDATA%\MixDesk\settings.json`. MixDesk makes no network connections.

## Build from source

Requires the .NET 8 SDK; the installer needs Inno Setup 6.

```
powershell -File tools\build.ps1
```

Result: `publish\` (self-contained) and `dist\MixDesk-Setup-x.y.z.exe`.
`MixDesk.exe --shot file.png [--compact] [--page channel]` renders a screenshot and exits, `--selftest out.txt` checks
the audio engine without playing sound.

## License

All rights reserved, see [LICENSE](LICENSE). The source code is public for viewing; please ask before reusing it.

MixDesk is an independent project and not affiliated with VB-Audio, Yamaha, MA Lighting or any other company mentioned.

---

# MixDesk (Deutsch)

**Ein Digitalmischpult für Windows.** Software-Mischpult im Look eines echten Pults: Bildschirm oben, Motorfader,
Scribble-Strips und beleuchtete Tasten unten. Mikrofone, einzelne Apps (Discord, Spotify, Spiele …) und PC-Sound gehen auf
Lautsprecher, fünf Kopfhörer-Mixe, einen Stream- und einen Aufnahme-Mix, mit EQ und Dynamik auf jedem Kanal.

**Installieren:** `MixDesk-Setup-x.y.z.exe` unter [Releases](../../releases) herunterladen und starten. Keine Adminrechte
nötig, .NET ist enthalten. Es gibt zwei Programme: **MixDesk** (großes Pult, Vollbild) und **MixDesk Compact**
(halber 1080p-Bildschirm). Voraussetzung: Windows 10 (ab 2004) oder Windows 11.

**Funktionen:** Eingänge von Mikrofonen, PC-Sound, einzelnen Apps und Loopback; Gain, Hochpass, Gate, Kompressor und
4-Band-EQ pro Kanal; „IM PULT“ holt eine App komplett ins Pult; 8 Mixe mit eigenem Gerät, Fader und Limiter;
4 Layer à 12 Kanäle, Sends on Fader, Motorfader, 8 Szenen; Tray und Autostart.

**Daten:** Einstellungen und Szenen unter `%APPDATA%\MixDesk`. MixDesk baut keine Netzwerkverbindungen auf.

**Lizenz:** Alle Rechte vorbehalten. Der Quellcode ist zum Ansehen öffentlich.
