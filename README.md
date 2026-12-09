# Sefirah

[Website](https://sefirah-app.vercel.app/)

Sefirah brings Windows click-to-call, a redesigned call window, and local stereo call recording to Sefirah on Windows 11 ARM64. The fork works with the existing Sefirah Android companion. [Android companion](https://github.com/shrimqy/Sefirah-Android)

## Features added in this fork

| Feature | What it does |
| --- | --- |
| Windows click-to-call | Opens `tel:` links in the dialer with the number filled in. Enable **Dial TEL links immediately** in **Calling options** for direct dialing. |
| Faster dialing | Paste a number or TEL link with **Ctrl+V**, save per-phone favorites, or open the dialer from the tray or with **Ctrl+Shift+D** inside the app. |
| Landscape call window | Shows the caller and call timer above a row of Mute, Audio, Record, and End controls. A second call appears below when available. |
| Local stereo recording | Saves one WAV per recording, with the microphone on the left and PC communications audio on the right. Windows audio timestamps keep both channels on the same timeline. |
| Bluetooth calling controls | Shows calling readiness and gives you shortcuts to retry setup or open Windows Bluetooth settings. |
| Call history actions | Call back or open an SMS draft addressed to the caller. |
| Settings backup | Export and import general preferences and settings for the active phone from **About**. The current app keeps its own pairing credentials and remote storage location. |

Version **3.2.6** adds audio headroom and smooths small capture timestamp jumps to reduce recording crackle. It also keeps the sidebar compact in narrow windows so the dialer stays visible, gives the fork a separate tray icon identity, and shows an empty state when there are no notifications.

**3.2.7** stops media progress updates while playback is paused, has reached the end, or the device is disconnected. Windows also skips preparing media metadata and artwork when no connected device can receive it.

## Get started

1. Install a signed Windows ARM64 build of Sefirah and pair your phone using the Sefirah Android companion.
2. Enable Bluetooth calling in Sefirah. If the Store app is using the phone's calling line, exit it from its tray menu before setting up the fork.
3. Open **Windows Settings → Apps → Default apps**, search for **TEL**, and select **Sefirah**.
4. Open a TEL link to preview the number, or open **Calls** to enter or paste a number directly.

The fork installs alongside the Store app with its own Windows package identity and settings.

## Record a call

With the call audio routed to your PC, get everyone's consent, select **Record**, then select **Start recording**. A timer shows when capture is active. Recording finishes when you stop it, end the call, mute or hold it, switch calls, or move audio back to the phone.

Find saved WAV files in **Calls → Calling options → Open recordings folder**. The PC channel can also include other sound playing through the same communications output. Check both channels on a short test call before relying on recording.

## Build for Windows ARM64

Use the ARM64 .NET 10 SDK and Windows SDK 10.0.26100.0. From the repository root, run PowerShell.

```powershell
dotnet build .\src\Sefirah\Sefirah.csproj -c Release -f net10.0-windows10.0.26100 -r win-arm64 `
  -p:Platform=ARM64 -p:TargetFrameworks=net10.0-windows10.0.26100 `
  -p:PublishProfile=win-arm64 -p:PublishTrimmed=false -p:GenerateAppxPackageOnBuild=true `
  -p:AppxBundle=Never -p:AppxPackageSigningEnabled=false
```

The unsigned MSIX is written under `src/Sefirah/AppPackages`. For sideloading, sign the MSIX with a trusted code-signing certificate whose subject matches the publisher in the package manifest. [Package manifest](src/Sefirah/Package.appxmanifest)

## Credits and license

**Reyansh Varshney** maintains this fork. **shrimqy and contributors** develop the original Sefirah project, including its Android companion and the clipboard, file sharing, notifications, messaging, and screen mirroring features this fork builds on. The project is licensed under GPLv3. [Upstream Sefirah](https://github.com/shrimqy/Sefirah) · [License](LICENSE)
