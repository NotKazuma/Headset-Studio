# How it works

## PC sound: EQ and 7.1

```mermaid
flowchart LR
  G[Games, music, Discord] --> V[Spare speaker, muted]
  V -->|recorded before the mute| S[7.1] --> E[EQ] --> L[Limiter] --> H[Your headset]
```

Windows has no simple way to change what other programs play. So the app makes a speaker you don't use the default one, mutes it, records what programs play there, and plays the processed sound to your headset.

- **Real 7.1 needs a speaker with 8 channels.** FxSound's virtual speaker has them. While 7.1 is on, the app switches it to 8 channels, then puts it back.
- **The bass channel (LFE) plays 10 dB louder than the center.** It is mixed that much lower on purpose, and players are meant to turn it back up. Only sound below about 150 Hz gets through, and it has its own limiter, so an explosion doesn't turn footsteps down.
- On a stereo speaker, 7.1 only spreads what differs between left and right. Voices and bass stay in the middle.
- Turning EQ and 7.1 off, or quitting, restores your default speaker, its volume and its mute. After a crash, the next start does it.

## Game / Chat balance

Windows keeps a volume for every program, the one you see in its volume mixer. The knob lowers it for the chat programs or for all the others, 3 dB per step. It only turns things down, so nothing can distort, and it stops at 30 dB so nobody thinks Discord broke.

Windows also remembers that volume after a program closes. So the app saves the normal volume before it changes anything, and puts it back when the knob returns to even, when you quit, or the next time it sees that program. A change you make in Windows' mixer becomes the new normal.

## Shortcuts and mute

Shortcuts are registered with Windows (`RegisterHotKey`), which tells the app when one is pressed. The app never watches your keyboard. A key used alone, like F8, also works while you hold Ctrl or Shift.

Mute works on the mic itself, so every program loses it. Quitting unmutes it. If you were muted, the next start mutes it again, so an update can't put you on air.

## Finding your headset

Windows calls most headsets "Speakers", so the app looks for a speaker and a microphone with the same product name, connected by USB or Bluetooth. That leaves out desk speakers, webcams and separate mics. It looks every 3 seconds.

- **New:** it asks at the top of the window, and in a Windows notification if the window isn't in front. The answer is remembered.
- **Used before:** it switches when you plug the headset in, but only if the current one has been connected for about 30 seconds and the other was away for as long. Otherwise a loose cable, or a PC waking from sleep, would look like a new headset.
- **Unplugged:** another headset you've used takes over until yours is back.

Windows gives a headset a new ID in every USB port, so it is remembered by name too. A separate mic you picked in Settings stays when the headset changes.

## Microphone

```mermaid
flowchart LR
  M[Headset mic] --> N[Noise reduction] --> F[Mic effect] --> B[Boost for quiet mics] --> C[VB-CABLE] --> D[Discord or your game]
```

### Noise reduction

1. **Steady noise is subtracted** at each frequency: whatever has been there for the last second or so without a break, like a fan.
2. **A gate opens only for you.** Sound has to have a pitch, be close to your taught loudness, and have the bass of a voice near the mic. A clap, a click or a phone's small speaker has almost no bass. The less it has, the louder it must be to get in.
3. **A loud, thin sound right after a word shuts the gate at once**, because that's a clap, not the end of the word.

It listens about 50 ms ahead, so the gate is open before your word starts.

### Mic effects

Each effect is one line in [`Presets.cs`](../src/Presets.cs). To add your own, copy a line and change its name and numbers:

```csharp
new("Demon", Semitones: -5, Drive: 2.5f) { Harmony = -12, HarmonyMix = 0.9f, Reverb = 0.25f, RoomSize = 1.2f },
```

## The code

| File in `src` | What it does |
|---|---|
| `Engine.cs` | Chooses devices, decides which streams run, restores your sound afterwards |
| `Headsets.cs` | Tells headsets from other devices, and notices them being plugged in |
| `Balance.cs` | The game and chat balance, and each program's volume |
| `Shortcuts.cs` | Keyboard shortcuts and their beeps |
| `Pipeline.cs` | Real-time recording and playback, and correcting for devices whose clocks drift apart |
| `Dsp.cs` | EQ, limiter, 7.1, noise reduction and mic effects |
| `Demo.cs` | The 7.1 footsteps and the LFE rumble |
| `Presets.cs` | EQ and mic effect presets |
| `Wasapi.cs`, `VolumeLink.cs` | Windows audio calls, written by hand |
| `MainWindow.xaml`, `Controls.cs`, `App.xaml` | The window, the knobs and the look |
| `Settings.cs`, `Paths.cs` | Saved settings, and every file and registry location used |
| `Installer.cs`, `SetupWindow.xaml` | Install, update and uninstall |

Settings are in `%APPDATA%\Headset Studio`, and the app is in `%LOCALAPPDATA%\Programs\Headset Studio`. The app only goes online to look for updates.

## Updates

1. The app asks `github.com/NotKazuma/Headset-Studio/releases/latest`, which forwards to a page named after the newest version. Nothing is downloaded for that.
2. *Update* downloads the setup into memory and compares it with the release's `SHA256.txt`. It is only saved and started if they match and it is the version the page promised.
3. The setup asks the app to close, so your normal sound is restored first, then replaces it and opens it again.

If a step fails, the installed version stays as it was. The checksum catches a damaged download. It can't tell if someone took over the GitHub account, because both files come from there, and the setup isn't signed.

The app also watches the setup file it was installed from, so replacing that file with a newer build offers an update too.

## Tests

`dotnet run --project tests -c Release` checks the sound code without an audio device. More checks run with options after `--`, such as `--idle` for processor use. Read [`tests/Program.cs`](../tests/Program.cs) first: some options use your real speakers and mic, and a few change their settings.

To try installing without touching a real copy, set `HEADSETSTUDIO_TEST` to an empty folder. Files, registry names and shortcuts all move there, and the app stays offline unless `HEADSETSTUDIO_TEST_SITE` names a releases page to use.
