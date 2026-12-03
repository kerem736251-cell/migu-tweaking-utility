# Migu Tweaking Utility

A premium Windows optimization app (Windows 10/11, 64-bit), exclusive to the Migu Discord community. It's a native C# / WPF Visual Studio solution, with a small Cloudflare Worker backend for the Discord sign-in and role checks.

## What's in the repo

| Path | What it is |
| --- | --- |
| `MiguTweakingUtility.sln` | The Visual Studio 2022 solution (x64). |
| `src/Migu.App` | The WPF app: window, pages, theme, icons, German/English text. |
| `src/Migu.Core` | The engine: Discord sign-in, signed server data, tweaks with backup and revert, CleanUP, NVIDIA, BIOS (SCEWIN), drivers, updates, logs. |
| `backend` | The Cloudflare Worker: Discord OAuth exchange, membership and role checks, the signed tweak library. |
| `installer` | Inno Setup script for the installer. |

## Build the app (Visual Studio)

1. Install **Visual Studio 2022** with the **.NET desktop development** workload (it includes the .NET 8 SDK).
2. Open `MiguTweakingUtility.sln`, choose **Release | x64**, and build.
3. Run `Migu.App`. The app starts as a normal user and asks for administrator rights (UAC) only for actions that need them.

From a terminal instead: `dotnet build MiguTweakingUtility.sln -c Release`.

## Make the installer

```powershell
dotnet publish src\Migu.App -c Release -r win-x64 --self-contained true -o publish
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\MiguTweakingUtility.iss
```

The installer is written to `release\`.

## Deploy the backend (one time)

Setting up the backend needs a free Cloudflare account. Run these commands in `backend/`:

```bash
npm install --legacy-peer-deps
npx wrangler login
npx wrangler kv namespace create SESSIONS          # put the printed id into wrangler.toml
npx wrangler secret put DISCORD_CLIENT_SECRET
npx wrangler secret put DISCORD_BOT_TOKEN
npx wrangler secret put SIGNING_KEY                # private key from: npm run keygen
npx wrangler deploy
```

Then do these four steps:

1. Put the Worker URL into `src/Migu.Core/AppConfig.cs` (`BackendUrl`).
2. Put the matching public key into `SigningPublicKey` in the same file.
3. In the Discord Developer Portal, go to **OAuth2 → Redirects** and add these addresses:
   - `http://127.0.0.1:53682/callback`
   - `http://127.0.0.1:53683/callback`
   - `http://127.0.0.1:53684/callback`
4. The bot must be in the Migu server so the backend can read members and roles.

Secrets never go into git. Locally they live in `backend/.dev.vars`, which is gitignored.

## How access works

- **Sign-in.** Users sign in with Discord (OAuth2, `identify` scope). The backend exchanges the code and checks membership on the Migu server with the bot.
- **Roles.** Each role unlocks a tier: Member → Server Booster / Customer → VIP → Developer. The server re-checks roles every time the app opens and every 10 minutes while it runs.
- **Signed responses.** Every response that grants access or delivers tweak definitions is signed with ECDSA P-256 and verified in the app, so it can't be forged locally.
- **Locked items.** Locked tweaks arrive from the server without their actions. They stay visible with a lock and the role they need, but they can't run.

## Safety

- **Tweak backups.** Every tweak records the exact previous state, such as registry values, service start types and scheduled tasks, before changing anything. Revert restores that state.
- **Rollback on failure.** If one step of a tweak fails, the steps already done are rolled back.
- **Restore points.** A System Restore point is created before system-wide changes (this can be turned off in Settings).
- **CleanUP.** It always scans first and shows a preview. It deletes only the scanned files, never follows links, and empties the Recycle Bin only after an explicit confirmation.
- **BIOS.** BIOS changes go through the user's own copy of AMI SCEWIN. The first export is kept as the original backup, only changed settings are written, and every change is verified by exporting again.
- **NVIDIA drivers.** Only official NVIDIA installers are offered. Each download is checked against its SHA-256 (when published) and its Authenticode signature must belong to NVIDIA Corporation before it may run.
