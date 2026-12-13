**MixDesk für Linux – erste Vorschau.** Das große Pult mit allen Funktionen, für PipeWire und PulseAudio.

### Download
- **`MixDesk-…-x86_64.AppImage`**: eine Datei, `chmod +x` und starten (braucht `libfuse2`).
- **`MixDesk-…-linux-x64.tar.gz`**: entpacken, `./MixDesk` starten; `./install.sh` legt einen Menüeintrag an.

.NET ist enthalten. Voraussetzung: 64-bit-Linux mit PipeWire (pipewire-pulse) oder PulseAudio und `pactl` (Paket `pulseaudio-utils`).

### Unter Linux anders als unter Windows
- Kein VB-CABLE nötig: MixDesk legt **„MixDesk Stream“** an. Der Mix STR spielt dorthin, in Discord/OBS **„MixDesk Stream (Mikrofon)“** als Mikrofon wählen.
- **PC-Sound:** in den Systemeinstellungen **„MixDesk PC-Sound“** als Ausgabe wählen, der Kanal PC-Sound nimmt sie auf.
- **IM PULT** schickt die App auf **„MixDesk Stumm“** und gibt sie beim Beenden zurück.
- Die virtuellen Geräte verschwinden wieder, wenn MixDesk beendet wird.
- MixDesk Compact gibt es vorerst nur unter Windows.

### Stand
Jeder Build spielt in GitHub Actions einen Testton durch das Pult, auf PulseAudio und auf PipeWire: Ausgabe, virtuelles Mikrofon, Aufnahme einer einzelnen App, IM PULT und Aufräumen. Auf echter Hardware ist diese Vorschau noch nicht getestet. Rückmeldungen sind willkommen.

Die Windows-Version bleibt **MixDesk 1.0.0** (Installer unter dem Release v1.0.0).
