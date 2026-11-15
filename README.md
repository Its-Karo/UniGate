# UniGate

Windows tray app for the Urmia University Wi-Fi gateway (Sophos/Cyberoam captive portal).
It logs in, keeps the session alive, and spreads usage over several accounts so the
connection never drops when one account's monthly quota runs out.

- Single file: `UniGate.cs` (C# 5, .NET Framework 4.x, WinForms). No dependencies.
- Build with the compiler that ships with Windows:
  ```
  C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize /r:System.Security.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:UniGate.exe UniGate.cs
  ```
- Parser self-check: `UniGate.exe --selftest` (exit code 0 = ok).
- Data: `%APPDATA%\UniGate\accounts.bin` (accounts + threshold, DPAPI-encrypted for the current Windows user), `%APPDATA%\UniGate\log.txt`.

## Gateway protocol (verified 2026-10-19)

### Captive portal — `https://gate1.urmia.ac.ir:8090/`
Session is bound to the client IP. All bodies are `application/x-www-form-urlencoded`; `a` is a millisecond timestamp.

| Action | Request | Response (XML, values in CDATA) |
|---|---|---|
| Login | `POST login.xml` `mode=191&username=U&password=P&a=TS&producttype=0` | `<status>LIVE</status>` = ok; `LOGIN` = rejected, reason in `<message>` (wrong password, "Your data transfer has been exceeded") |
| Heartbeat | `GET live?mode=192&username=u(lowercase)&a=TS&producttype=0` | `<ack>ack</ack>` alive; `nack` / `login_again` = session gone |
| Logout | `POST logout.xml` `mode=193&username=U&a=TS&producttype=0` | `<status>LOGIN</status>` |

The portal page sends the heartbeat every 180 s. The app uses 120 s.

### User portal (quota) — `https://gate1.urmia.ac.ir:8450/userportal/`
1. `POST Controller` with `mode=451&json={"username":U,"password":P,"languageid":"1"}&__RequestType=ajax&t=TS`,
   header `X-Requested-With: XMLHttpRequest`. Success: `{"s$t":1800,"redirectionURL":"/webpages/myaccount/index.jsp","status":200}`. Wrong password: `"status":-1`.
   Before JSON-encoding, the page escapes `'` as `\'` in the username, and `\` and `'` in the password. The app does the same.
2. `GET webpages/myaccount/index.jsp` (with the session cookie), then read the CSRF token from `Cyberoam.c$rFt0k3n = '...'`.
3. `GET webpages/myaccount/AccountStatus.jsp?popup=0&t=TS` with headers `X-CSRF-Token: <token>`, `X-Requested-With: XMLHttpRequest`
   and **`Referer: .../userportal/webpages/myaccount/index.jsp`**. Without the Referer the response is `{"status":"Session Expired"}`.
   **Any portal request without the token kills the session.**
4. Read the quota from the table row that starts with `<label id='Language.CycleDownloadedData'>`. It has 5 cells:
   Allotted | Up to last session | Current session | Total | **Remaining**. Each cell looks like `3271.99&nbsp;<label id='Language.MB'></label>`; `Language.NAWithDot` means no limit.
   Only download traffic counts against the quota (9000 MB per month on the tested account). "Current session" updates live.

The portal session lasts 1800 s. The app reuses it and logs in again only when it expires.

## Switching logic
- The connected account's quota is checked every 15 s, and the others every 10 min, so a switch never waits on a network read.
- Download speed is estimated from consecutive quota readings. The app switches when
  `remaining <= threshold + speed * 45 s`.
- The target is the account with the most remaining quota, and it must have more than `1.5 × threshold`.
- A switch is logout of the old account followed by login of the new one, which takes about 70–140 ms in practice. If the new login fails, the app logs back in to the old account, and the failed account is skipped for 5 minutes.
- On a network change, the app logs in again. On heartbeat `nack`, it logs in again, or switches if that fails.

## Code map (`UniGate.cs`)
- `UniGate`: worker thread (every network call is serialized through `Do()` and the job queue), captive portal and user portal HTTP, switching, storage, tray icon.
- `Account`: per-account state (quota, speed, portal cookie jar and token, status).
- `MainForm`: dark, owner-drawn window (GDI+, DPI-aware, Tab/Enter/arrow keys work): connection ring with speed and time to next auto-switch, quota pool, account rows, threshold slider, autostart toggle and activity log. `Theme` holds the colors, fonts and icons; `AddForm` checks a login with the user portal before saving it. The UI only reads state and enqueues actions. To replace the UI, keep `UniGate.Do(...)`, `Switch`, `SmartConnect`, `Disconnect`, `RefreshAll`, `AddAccount`, `RemoveAccount`, `Threshold` and `AutoStart`, and render from `Account[]` the same way `MainForm.Fill` does.
