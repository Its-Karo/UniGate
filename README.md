<div align="center">

<img src="docs/logo.png" width="96" height="96" alt="UniGate by Karo logo">

# UniGate

**A campus Wi-Fi & quota manager for Urmia University — crafted by [Karo](https://github.com/Its-Karo)**

[![License: MIT](https://img.shields.io/badge/License-MIT-34D3B8.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platforms-Windows%20%7C%20Android%20%7C%20Linux%20%7C%20iOS%20%7C%20macOS-11151E.svg)](#install-from-releases)

[Install](#install-from-releases) · [Windows](#windows) · [Android](#android) · [Linux](#linux) · [iOS & macOS](#ios-and-macos) · [Build & Releases](#build-from-source) · [License](#license)

<img src="docs/windows-ui.png" width="960" alt="UniGate on Windows with custom dark title bar, Karo branding, active account and quota pool">

<br>

<img src="docs/about-ui.png" width="420" alt="UniGate About & Licenses dialog crafted by Karo">

</div>

UniGate keeps track of your Urmia University Wi-Fi session and remaining data without opening the university portal every time. Add one or more campus logins, view live quota across all accounts, and let **Smart connect** switch automatically before your active account runs dry.

> **Disclaimer:** UniGate speaks the captive portal and user portal protocols used by the Urmia University gateway (`gate1.urmia.ac.ir`). It is an independent open-source project by **Karo** and is not affiliated with Urmia University.

---

## Features

- **Smart Connect & Auto-Switch** — Picks the eligible account with the most remaining data and switches automatically before hitting your configured reserve (default `300 MB`, with 45-second speed-aware lookahead on Windows & Android).
- **Manual Mode** — Choose **Connect** on any account to lock it until you manually switch or disconnect. Switching waits for confirmed gateway logout before logging into the next account.
- **Encrypted Local Storage** — Windows protects credentials with **DPAPI** (current Windows user only); Android uses **Android Keystore** encrypted preferences.
- **Custom Dark Theme & Tray / Tile Support** — Seamless obsidian-mint dark UI across platforms, custom borderless dark frame on Windows, system tray icon on Windows, and Quick Settings Tile + foreground monitor on Android.
- **In-App About & License Viewer** — Inspect version details, MIT license, and third-party notices directly inside every client.

---

## Install from Releases

Download prebuilt packages for your platform from the [**GitHub Releases**](../../releases) page:

| Platform | Package | Requirements & Install Notes |
| --- | --- | --- |
| **Windows (Portable)** | `UniGate-Windows-win-x64-portable.zip` | Windows 10 / 11 (x64). Extract and run `UniGate.exe` — no runtime install needed. |
| **Windows (Slim)** | `UniGate-Windows-win-x64-dotnet10.zip` | Smaller download; requires [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |
| **Android** | `UniGate-Android-release-signed.apk` *(or `debug.apk`)* | Android 8.0+ (API 26+). Enable *Install unknown apps* and open the `.apk`. |
| **Linux** | `UniGate-Linux.tar.gz` | Python 3.10+ & `python3-tk`. Extract and run `./install.sh` (or `python3 unigate.py`). |
| **iOS** | `UniGate-iOS-unsigned.ipa` | iOS 16.0+. Sideload with AltStore, SideStore, or Sideloadly (or build via Xcode). |
| **macOS** | `UniGate-macOS-unsigned.zip` | macOS 13.0+. Extract `UniGate.app`; if Gatekeeper warns on unsigned build, run `xattr -cr UniGate.app`. |

### Linux Quick Install (from Release Tarball)

```sh
sudo apt install python3-tk   # Debian / Ubuntu (on Fedora: sudo dnf install python3-tkinter)
tar -xzf UniGate-Linux.tar.gz
cd UniGate-Linux
./install.sh
```

This installs `unigate` into `~/.local/bin`, adds the desktop icon, and registers an application menu entry.

---

## Getting Connected

1. Join the Urmia University campus Wi-Fi network and open **UniGate**.
2. Click **Add account** and enter your campus Wi-Fi credentials.
3. Choose **Connect** for a specific account, or **Smart connect** to automatically pick the eligible account with the most data left.

- **Manual mode** keeps your chosen account active even when quota drops low. Click **Smart connect** to re-enable automatic switching.
- **Smart connect** uses a `300 MB` default reserve (`450 MB` minimum to select a backup). On Windows and Android, you can adjust the reserve slider (`50 MB – 3000 MB`).

---

## Platform Support

| Client | Session Checks | Credential Storage | Status |
| --- | --- | --- | --- |
| [Windows](windows) | Tray, network-change listener & heartbeat | Windows DPAPI (current user) | Release build + unit tests |
| [Android](android) | Foreground service & Quick Settings tile | Android Keystore EncryptedSharedPreferences | APK build + JVM unit tests |
| [Linux](linux) | Every 30 seconds while running | In-memory | Python unit tests + desktop launcher |
| [iOS & macOS](apple) | Every 30 seconds while active & on foreground | In-memory | XcodeGen + SwiftUI (`ci.yml` / `release.yml`) |

Windows and Android poll the active quota every 15 seconds and check session status every 2 minutes (subject to network latency and OS background limits).

---

## Build from Source

Run all commands from the repository root.

### Windows

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows:

```powershell
# Framework-dependent build + tests + offline self-test:
.\build.ps1 -Target windows

# Standalone single-file portable build (no .NET runtime needed on target PC):
.\build.ps1 -Target windows -SelfContained
```

Closing the window minimizes UniGate to the system tray. Double-click the tray icon to reopen it, or use **Disconnect** before **Exit** to end your session cleanly.

### Android

Requires JDK 17 (or 21), Android SDK 35, and Build Tools 36.0.0 (`ANDROID_HOME` configured):

```powershell
.\build.ps1 -Target android
```

On macOS or Linux:

```sh
sh android/gradlew -p android testDebugUnitTest assembleDebug
```

Debug builds use `.debug` application ID suffix (`ir.urmia.unigate.debug`). For release distribution, configure your own signing keystore (`assembleRelease`).

### Linux

Requires Python 3.10+ and Tkinter (`python3-tk`):

```sh
python3 -m unittest discover -s linux
python3 linux/unigate.py
```

### iOS and macOS

Requires a Mac with Xcode and [XcodeGen](https://github.com/yonaskolb/XcodeGen) (deployment targets: iOS 16.0 / macOS 13.0):

```sh
brew install xcodegen
cd apple
xcodegen generate
open UniGate.xcodeproj
```

Choose the **UniGate-iOS** or **UniGate-macOS** scheme. For physical devices, select your Apple Developer Signing Team and a unique bundle identifier.

---

## Automated GitHub Releases

This repository includes [`.github/workflows/release.yml`](.github/workflows/release.yml) to build and publish all platforms automatically to **GitHub Releases**:

1. Push a version tag:
   ```sh
   git tag v2.0.0
   git push origin v2.0.0
   ```
2. GitHub Actions builds **Windows** (portable + .NET 10 zip), **Android** (APK), **Linux** (`tar.gz`), **macOS** (`.app` zip), and **iOS** (`.ipa`) in parallel and attaches them to the release.
3. *(Optional)* To auto-sign the Android release APK in CI, add these repository secrets in **Settings → Secrets and variables → Actions**:
   - `ANDROID_KEYSTORE_BASE64`
   - `ANDROID_KEYSTORE_PASSWORD`
   - `ANDROID_KEY_ALIAS`
   - `ANDROID_KEY_PASSWORD`

---

## Troubleshooting

| Message | What to check |
| --- | --- |
| Gateway unavailable or timed out | Confirm the campus login page opens on the same Wi-Fi connection, then retry. |
| TLS check failed | Verify your device date/time and the certificate presented by the campus gateway. |
| Quota stale or unavailable | The user portal could not refresh data; a previous reading may still be shown. |
| Logout unconfirmed | Check your active session in the campus portal before switching accounts. |
| No eligible account | Refresh quotas and check your reserve threshold. Manual connect can still use a low-quota account. |

## Local Data & Privacy

Windows stores encrypted credentials under `%APPDATA%\UniGate` using DPAPI. Its local activity log (`log.txt`) may include account usernames. Remove account names, cookies, and portal responses before sharing logs in issue reports.

---

## License

Licensed under the [MIT License](LICENSE) — Copyright © 2026 **Karo**.  
See [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md) for open-source dependency notices.
