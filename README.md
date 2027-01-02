<p align="center"><img src="docs/img/logo.png" width="112" alt="Headset Studio logo"></p>
<h1 align="center">Headset Studio</h1>
<p align="center">A headset amp for your PC: volume, game/chat balance, EQ, 7.1 surround, noise reduction and 45 mic effects.<br>One small Windows app that runs on your processor, not in the cloud.</p>
<p align="center">
<a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/NotKazuma/Headset-Studio?label=download&color=4fd8c4&labelColor=2a2c30" alt="Latest release"></a>
<img src="https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-ede9df?labelColor=2a2c30" alt="Windows 10 or 11, x64">
<a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-ede9df?labelColor=2a2c30" alt="MIT license"></a>
</p>

![The Volume page: four knobs for headphone, game and chat balance, microphone and noise reduction](docs/img/volume.png)

## What it does

| | |
|---|---|
| **Noise reduction (ENC)** | Press *Teach my voice* and talk for 8 seconds. It learns how loud you are and how much bass your voice has up close, then blocks claps, clicks, fans and quieter voices in the room. It keeps one taught voice per headset. |
| **7.1 surround** | Places all seven speakers around your head on normal stereo headphones. With an 8-channel virtual speaker, games send it real 7.1, with the deep bass channel (LFE) at its proper level. Without one, it widens stereo. *Play demo* walks footsteps around you, then rumbles the LFE, so you can hear if it works. |
| **Equalizer** | 15 bands from 40 Hz to 16 kHz, with presets and three slots of your own. It applies to everything your PC plays. |
| **Mic effects** | 45 voices, from Demon and Robot to Walkie-Talkie and Cathedral. Each is matched to your normal loudness, so switching doesn't blast your friends. |
| **Game / Chat balance** | One knob makes the game or your friends louder by turning the other one down. It works with Discord, TeamSpeak, Teams, Zoom and similar apps, and puts every app's volume back when you quit. |
| **Keyboard shortcuts** | Mute your mic, switch the mic effect or 7.1 on and off, or move the balance without leaving your game. You pick the keys, and two short notes tell you if it went on or off. |
| **Finds your headset** | Plug in a new USB or Bluetooth headset and the app asks if you want to use it. Plug in one you've used before and it switches the sound and the mic to it, with the voice you taught on it. |
| **Stays out of the way** | Lives in the tray and puts your normal sound settings back when you quit. |

| | |
|---|---|
| ![The 7.1 page while the demo plays the right side speaker](docs/img/surround.png) | ![The equalizer with the Gaming preset](docs/img/eq.png) |
| ![The mic effects, grouped by kind](docs/img/mic-effects.png) | ![The Settings page: devices, keyboard shortcuts and virtual mic](docs/img/settings.png) |

## Install

1. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64), if you don't have it.
2. Download `HeadsetStudio-Setup.exe` from the [latest release](../../releases/latest) and run it. It doesn't need administrator rights.
3. A USB or Bluetooth headset is found by itself. For one with a 3.5 mm plug, pick the headset and its microphone in **Settings**.

Windows SmartScreen may warn you, because the setup isn't signed. Choose *More info*, then *Run anyway*, or [build it yourself](#build-from-source).

**Updates:** when a new version is out, an *Update* button appears at the top of the app. One click downloads it, checks it and installs it, and your settings are kept. The app asks GitHub about every 6 hours while its window is open, and sends nothing about you or your PC beyond what any web request does. You can turn this off in Settings. Version 1.12.0 can't do this yet, so update that one by running the new setup.

### Two free extras

Volume and EQ work without these. The app has a button for each.

| To get | Install | Then |
|---|---|---|
| Noise reduction and mic effects in Discord and games | [VB-CABLE](https://vb-audio.com/Cable/) | Restart the PC, and choose **CABLE Output** as the microphone in Discord or your game |
| Real 7.1 instead of widened stereo | [FxSound](https://www.fxsound.com) | Quit FxSound and turn off its start with Windows. Only its virtual speaker is needed, and the two apps can't run at the same time |

**In Discord**, set *Voice & Video > Input Profile* to **Studio**. Voice Isolation treats the mic effects as noise and removes them.

## How light is it?

Measured on a laptop with an i7-6700HQ, as a share of **one** processor core:

| Part | Processor use |
|---|---|
| Noise reduction | 3% |
| 7.1 surround | about 1% |
| Equalizer | under 1% |
| A mic effect | 0.1 to 1.4% |

## Known limits

- **It has only been used with two headsets**, the Stellar WHG05 and the COSMIC V, on Windows 10. It should work with any USB, wireless-dongle or 3.5 mm headset. Bluetooth ones often drop to call quality while their mic is on.
- **A wireless headset whose USB dongle stays plugged in always looks connected.** The app notices the dongle being plugged in, not the headset being turned on.
- **Noise made while you talk gets through.** ENC opens and closes a gate; it doesn't separate your voice from other sounds.
- A phone or a person nearly as loud as you can open the gate. In tests with computer-made sounds, at most 1 clap in 12 got through, but about 4 in 10 mouse clicks did right after a word.
- **The balance can't separate voice chat inside a game, or Discord in a browser,** because Windows sees one program. Everything that isn't a chat app counts as the game, music too.
- If a chat app closes while it's turned down and you then quit Headset Studio, it stays quiet until Headset Studio runs again. Windows remembers each app's volume, and only a running app can be changed.
- LFE only exists in real 5.1 and 7.1 sound, and games mostly save it for explosions. How deep it goes depends on your headset.
- Surround on headphones is an illusion. If a game has its own headphone 3D audio (HRTF), use that instead, not both.
- The noise reduction delays your mic by about 75 ms.

## Build from source

Needs Windows x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). There are no packages to restore.

```powershell
dotnet publish src -c Release -o publish
```

`publish\HeadsetStudio.exe` is both the app and its setup. Rename it so its name contains `Setup`, and it opens the installer.

The sound checks need no audio device:

```powershell
dotnet run --project tests -c Release
```

[How it works](docs/how-it-works.md) explains the sound path, the noise reduction and the code.

## License

[MIT](LICENSE). VB-CABLE and FxSound are separate programs with their own terms; see [third-party notices](THIRD-PARTY-NOTICES.md).
