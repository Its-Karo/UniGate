# UniGate — University Internet Gateway Manager

Native clients for the Urmia University Wi-Fi gateway (Sophos / Cyberoam captive portal).

The system handles:
1. **Captive Portal Login & Heartbeat**: Authenticates against `https://gate1.urmia.ac.ir:8090/` (`login.xml`), sends live heartbeats every 120 seconds (`live?mode=192`), and logs out (`logout.xml`).
2. **Quota Scraping**: Interacts with the user portal `https://gate1.urmia.ac.ir:8450/userportal/` to track remaining monthly download volume.
3. **Smart Switching**: Seamlessly auto-switches to the account with the most remaining quota before the active account is depleted (`remaining <= threshold + speed * 45s`).
4. **Credential Security**: Passwords are encrypted at rest using native OS cryptographic stores.

---

## Worktrees & Branches

This repository is organized into isolated branches and **Git Worktrees** so platforms are completely separated and do not collide:

| Platform | Branch | Worktree Directory | Technology Stack |
|---|---|---|---|
| **Android** | `android` | `worktrees/android` | Kotlin, Jetpack Compose, Material 3, Foreground Service, Quick Settings Tile, Android Keystore |
| **Windows** | `windows` | `worktrees/windows` | Modern .NET / C#, System Tray Runner, High-DPI GDI+, DPAPI Encryption, xUnit |

To inspect or switch worktrees:
```bash
# List all active worktrees
git worktree list

# Navigate to Android client
cd worktrees/android

# Navigate to Windows client
cd worktrees/windows
```

---

## 📱 Android Client (`worktrees/android`)

A 100% native Android application built with Kotlin and Jetpack Compose.

- **Foreground Service**: Keeps the 120s heartbeat and 15s quota checks alive with an ongoing notification.
- **Quick Settings Tile**: Toggle connection directly from the Android notification shade.
- **Network Change Detection**: Automatically reconnects when Wi-Fi connects or IP changes via `ConnectivityManager.NetworkCallback`.
- **Boot Autostart**: Auto-launches upon device reboot via `BootReceiver`.
- **Encrypted Storage**: Uses `EncryptedSharedPreferences` backed by hardware **Android Keystore (AES-256-GCM)**.

### Build & Run Android
```bash
cd worktrees/android

# Run unit tests
./gradlew test

# Build Debug APK
./gradlew assembleDebug
```

---

## 💻 Windows Client (`worktrees/windows`)

A native Windows desktop & system tray application built with modern C# and .NET (`net10.0-windows` / `net8.0-windows`).

- **System Tray Runner**: Lives in the notification area with a dynamic colored status dot (Red = offline, Amber = low quota, Teal = connected).
- **Per-Monitor V2 High-DPI**: Smooth, vector-rendered dark theme matching Windows 10 & 11 design guidelines.
- **Windows Autostart**: Toggle to run on Windows sign-in via HKCU Run key.
- **DPAPI Encryption**: Passwords encrypted with Windows Data Protection API (`DataProtectionScope.CurrentUser`).
- **Self-Test Engine**: `UniGate.exe --selftest` returns exit code 0 if all parsers pass.

### Build & Run Windows
```powershell
cd worktrees/windows

# Build and verify with self-test
.\build.ps1 -Configuration Release -SelfTest

# Build single-file executable
.\build.ps1 -SingleFile
```

---

## Protocol Specifications

### Captive Portal (`https://gate1.urmia.ac.ir:8090/`)
- **Login**: `POST login.xml` with `mode=191&username=U&password=P&a=TS&producttype=0`
  - Success response: `<status>LIVE</status>`
- **Heartbeat**: `GET live?mode=192&username=u(lowercase)&a=TS&producttype=0`
  - Response: `<ack>ack</ack>` (healthy), `<ack>nack</ack>` or `<ack>login_again</ack>` (session expired)
- **Logout**: `POST logout.xml` with `mode=193&username=U&a=TS&producttype=0`
  - Response: `<status>LOGIN</status>`

### User Portal Quota (`https://gate1.urmia.ac.ir:8450/userportal/`)
1. `POST Controller` with `mode=451&json={"username":U,"password":P,"languageid":"1"}&__RequestType=ajax&t=TS`
2. `GET webpages/myaccount/index.jsp` to extract `c$rFt0k3n`
3. `GET webpages/myaccount/AccountStatus.jsp?popup=0&t=TS` with `X-CSRF-Token`, `X-Requested-With`, and `Referer`
4. Parse table row `Language.CycleDownloadedData`: `Allotted | Up to last session | Current session | Total | Remaining`
