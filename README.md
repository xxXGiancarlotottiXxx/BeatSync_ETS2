# BeatSync ETS2 (Alpha 2.1)

Windows app that makes your Euro Truck Simulator 2 truck lights react to music by simulating key presses.
English by default, Italian available from the **Language** box.

**Bugs and more info / Bug e informazioni:** https://discord.gg/mfXSy4tjNv

All versions were tested in game by the author.

## How to install
1. Install the [.NET 8 SDK (x64)](https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.exe).
2. Download the ZIP and extract it.
3. Double-click `Avvia-build.bat` (no PowerShell commands needed).
4. Open `BeatSyncETS2\bin\Release\net8.0-windows\win-x64\publish` and run `BeatSyncETS2.exe`.
5. Click each key box and press the key you use in ETS2. No keys are preset; yours are saved.
6. Start with lights off, click **START BEATSYNC** and go back to the game. Press `Pause` to stop.

## Installazione (italiano)
1. Installa il [.NET 8 SDK (x64)](https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-win-x64.exe).
2. Scarica lo ZIP ed estrailo.
3. Fai doppio clic su `Avvia-build.bat` (nessun comando PowerShell).
4. Apri `BeatSyncETS2\bin\Release\net8.0-windows\win-x64\publish` e avvia `BeatSyncETS2.exe`.
5. Clicca ogni campo e premi il tasto che usi in ETS2. Non ci sono tasti preimpostati; i tuoi vengono salvati.
6. Parti con le luci spente, premi **AVVIA BEATSYNC** e torna in gioco. Premi `Pausa` per fermare.

## Version history
| Version | Changes |
|---|---|
| 0.1 (C++) | No interface or key settings, basic bass and beat detection |
| 0.2 (C#) | Partial beat detection, settings not saved |
| 1.0 | Had a build error (CS0266), keys likely not sent, settings partly overwritten |
| 1.1 | Fixed the 1.0 issues; added bass/beat modes, audio device, STOP and Pause key |
| 1.2 | Added "Follow the song"; it was too slow |
| 1.3 | Faster detection, bass analysed separately |
| 1.4 | Intermediate: audio reconnects automatically; hazards did not follow the beat |
| 1.5 | Indicators and hazards on the beat, high beam flash and lights on bass |
| 1.6 | Always starts in "Follow the song"; status messages |
| 1.7 | Fixed stuck high beam and light sequence |
| 1.8 | Hazards turn off by themselves |
| 1.9 | Hazard key moved from `X` to `=` (HaulMP radio conflict) |
| 2.0 | English and Italian interface |
| 2.1 | No preset keys: each user sets and saves their own |

## Still to do
- Capture Spotify only (it currently hears the whole selected audio device)
- TruckersMP and Convoy profiles
- New graphics

**Check your multiplayer server rules before using light macros.**

---

## 🆕 Alpha 2.2: first official release

### Lights
- Bass hits fire high beams, light horn, hazards, beacon and interior lights together
- Turn indicators follow vocals and melody
- More responsive bass detection
- New keys: High beam `K`, Beacon `O`, Interior lights `-`, Light horn `F` (preset)

### Player (Full edition only)
- Built-in MP3 / MP4 player with seek and volume
- Synced `.lrc` lyrics that drive the indicators

### App
- **Full** edition (16 GB RAM or more) and **Lite** edition (less than 16 GB RAM, no player)
- Music source selector with your open apps (it filters when lights react, but still hears the whole device)
- Light and dark theme, new logo and app icon
- New languages: German, Slovenian, Croatian, Serbian, Bosnian, Albanian, Macedonian, Bulgarian, Greek, Romanian, French, Spanish, Portuguese, Dutch, Polish, Czech, Slovak, Hungarian, Turkish, Ukrainian (partial translations)

### New install steps (replace steps 3 and 4 above)
- Double-click the `create Full...bat` or `create Lite...bat` file (the first build needs internet)
- Run `dist\Full\BeatSyncETS2.exe` or `dist\Lite\BeatSyncETS2_Lite.exe`

⚠️ **Before using the app, check your server's rules. You use it at your own risk.**
