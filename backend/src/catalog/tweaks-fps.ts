// Fifth batch: FPS, input delay and ping. Inspired by the categories big tweaking packs advertise (alt-tab, sound,
// memory, HID power saving, game priority), but only changes with a real, measurable effect and a real revert.
// Registry values are backed up by the app; PowerShell tweaks save what they change under
// HKCU\Software\Migu Tweaking Utility\Backup and restore exactly that.
import type { Tweak, Preset, RegAction, PsAction, Localized } from '../types';
import { adapterProp } from './tweaks-net-apps';

const L = (en: string, de: string): Localized => ({ en, de });
const dw = (path: string, name: string, value: number, revertTo?: number | 'delete'): RegAction => ({
  type: 'reg', path, name, valueType: 'DWord', value,
  revertTo: revertTo === undefined ? undefined : revertTo === 'delete' ? { delete: true } : { value: revertTo },
});
const ps = (admin: boolean, apply: string, revert: string, detect: string): PsAction => ({ type: 'ps', admin, apply, revert, detect });

const BK = 'HKCU:\\Software\\Migu Tweaking Utility\\Backup';
const IFEO = 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options';
const EXPLORER = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer';
const ADV = `${EXPLORER}\\Advanced`;

const gamePriority = (exe: string): RegAction[] => [
  dw(`${IFEO}\\${exe}\\PerfOptions`, 'CpuPriorityClass', 3, 'delete'),
  dw(`${IFEO}\\${exe}\\PerfOptions`, 'IoPriority', 3, 'delete'),
];

const game = (id: string, name: string, exe: string): Tweak => ({
  id: `games.${id}`, category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
  title: L(`${name}: high priority`, `${name}: hohe Priorität`),
  description: L(`${name} always starts with high CPU and I/O priority.`, `${name} startet immer mit hoher CPU- und I/O-Priorität.`),
  consequences: L(`Background apps get less CPU time while ${name} runs.`, `Hintergrund-Apps bekommen weniger CPU-Zeit, während ${name} läuft.`),
  actions: gamePriority(exe),
});

/** Turns off "Allow the computer to turn off this device to save power" for every USB and HID device. */
const hidPower: PsAction = ps(true,
  `$d = Get-CimInstance -Namespace root\\wmi -ClassName MSPower_DeviceEnable -ErrorAction Stop | Where-Object { $_.InstanceName -match '^(USB|HID)' -and $_.Enable }; $b = '${BK}\\input.usb-power'; if (-not (Test-Path $b)) { New-Item $b -Force | Out-Null }; $old = @((Get-ItemProperty $b -Name Devices -ErrorAction SilentlyContinue).Devices) | Where-Object { $_ }; Set-ItemProperty $b -Name Devices -Value (@($old) + @($d.InstanceName) | Select-Object -Unique) -Type MultiString; foreach ($x in $d) { $x.Enable = $false; Set-CimInstance -CimInstance $x -ErrorAction SilentlyContinue }`,
  `$n = (Get-ItemProperty '${BK}\\input.usb-power' -Name Devices -ErrorAction SilentlyContinue).Devices; if ($n) { Get-CimInstance -Namespace root\\wmi -ClassName MSPower_DeviceEnable | Where-Object { $n -contains $_.InstanceName } | ForEach-Object { $_.Enable = $true; Set-CimInstance -CimInstance $_ -ErrorAction SilentlyContinue } }; Remove-Item '${BK}\\input.usb-power' -Force -ErrorAction SilentlyContinue`,
  `-not (Get-CimInstance -Namespace root\\wmi -ClassName MSPower_DeviceEnable -ErrorAction SilentlyContinue | Where-Object { $_.InstanceName -match '^(USB|HID)' -and $_.Enable })`);

/** Memory manager feature via Disable-/Enable-MMAgent; revert only re-enables it if it was on before. */
const mmAgent = (key: string, feature: 'MemoryCompression' | 'PageCombining'): PsAction => ps(true,
  `$on = (Get-MMAgent).${feature}; $b = '${BK}\\${key}'; if (-not (Test-Path $b)) { New-Item $b -Force | Out-Null }; if ($null -eq (Get-ItemProperty $b -Name WasOn -ErrorAction SilentlyContinue)) { Set-ItemProperty $b -Name WasOn -Value ([int]$on) -Type DWord }; Disable-MMAgent -${feature}`,
  `$w = (Get-ItemProperty '${BK}\\${key}' -Name WasOn -ErrorAction SilentlyContinue).WasOn; if ($w -ne 0) { Enable-MMAgent -${feature} }; Remove-Item '${BK}\\${key}' -Force -ErrorAction SilentlyContinue`,
  `-not (Get-MMAgent).${feature}`);

export const fpsTweaks: Tweak[] = [
  // ===================================================================== input delay
  {
    id: 'input.usb-power', category: 'windows', group: 'input', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Mouse & keyboard never power down', 'Maus & Tastatur nie in den Energiesparmodus'),
    description: L('Turns off "Allow the computer to turn off this device" for every USB and HID device, so your mouse, keyboard and headset never drop into power saving.', 'Schaltet „Computer kann das Gerät ausschalten“ für alle USB- und HID-Geräte aus, damit Maus, Tastatur und Headset nie in den Energiesparmodus fallen.'),
    consequences: L('Fixes short input drop-outs and wake-up lag. Laptops use slightly more power.', 'Behebt kurze Eingabe-Aussetzer und Aufwach-Verzögerungen. Laptops verbrauchen etwas mehr Strom.'),
    actions: [hidPower],
  },
  {
    id: 'input.alt-tab', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'explorer', recommended: true,
    title: L('Faster Alt+Tab', 'Schnelleres Alt+Tab'),
    description: L('Alt+Tab shows only open windows instead of also listing Edge tabs, so switching out of and back into a game is quicker.', 'Alt+Tab zeigt nur offene Fenster statt zusätzlich Edge-Tabs, damit du schneller aus dem Spiel und zurück wechselst.'),
    consequences: L('Edge tabs no longer appear in Alt+Tab.', 'Edge-Tabs erscheinen nicht mehr in Alt+Tab.'),
    actions: [dw(ADV, 'MultiTaskingAltTabFilter', 3, 'delete')],
  },
  {
    id: 'input.audio-ducking', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Game audio stays loud during calls', 'Spielsound bleibt bei Calls laut'),
    description: L('Windows no longer turns down your game when Discord or another voice app is active.', 'Windows dreht dein Spiel nicht mehr leiser, wenn Discord oder eine andere Sprach-App aktiv ist.'),
    consequences: L('You hear footsteps at full volume while in a call.', 'Du hörst Schritte in voller Lautstärke, auch im Call.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Multimedia\\Audio', 'UserDuckingPreference', 3, 'delete')],
  },
  {
    id: 'input.system-sounds', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Turn off startup sound', 'Startsound aus'),
    description: L('Windows does not play its startup sound.', 'Windows spielt keinen Startsound.'),
    consequences: L('None besides the missing sound.', 'Keine, außer dem fehlenden Sound.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI\\BootAnimation', 'DisableStartupSound', 1, 'delete')],
  },

  // ===================================================================== FPS · memory
  {
    id: 'mem.compression', category: 'windows', group: 'memory', tier: 'vip', risk: 'medium', requiresRestart: 'reboot',
    title: L('Turn off memory compression', 'Speicherkomprimierung aus'),
    description: L('Windows stops compressing RAM pages, which costs CPU time while you play. Worth it with 16 GB RAM or more.', 'Windows komprimiert keine RAM-Seiten mehr, was beim Zocken CPU-Zeit kostet. Lohnt sich ab 16 GB RAM.'),
    consequences: L('With 8 GB or less, Windows may page to disk sooner. Revert if games stutter more.', 'Mit 8 GB oder weniger lagert Windows evtl. früher aus. Zurücksetzen, wenn Spiele mehr ruckeln.'),
    actions: [mmAgent('mem.compression', 'MemoryCompression')],
  },
  {
    id: 'mem.page-combining', category: 'windows', group: 'memory', tier: 'vip', risk: 'low', requiresRestart: 'reboot',
    title: L('Turn off page combining', 'Page Combining aus'),
    description: L('Windows stops scanning memory for identical pages in the background.', 'Windows durchsucht den Speicher nicht mehr im Hintergrund nach identischen Seiten.'),
    consequences: L('Slightly higher RAM use, less background CPU work.', 'Etwas mehr RAM-Verbrauch, weniger CPU-Arbeit im Hintergrund.'),
    actions: [mmAgent('mem.page-combining', 'PageCombining')],
  },

  // ===================================================================== FPS · GPU
  {
    id: 'gpu.tdr-delay', category: 'gpu', group: 'wingfx', tier: 'vip', risk: 'low', requiresRestart: 'reboot',
    title: L('Fewer driver resets under load', 'Weniger Treiber-Resets unter Last'),
    description: L('Gives the GPU 8 instead of 2 seconds before Windows resets the driver, which stops "display driver stopped responding" crashes during shader compiles.', 'Gibt der GPU 8 statt 2 Sekunden, bevor Windows den Treiber zurücksetzt. Verhindert „Anzeigetreiber reagiert nicht mehr“ beim Shader-Kompilieren.'),
    consequences: L('A truly frozen GPU takes a few seconds longer to recover.', 'Eine wirklich hängende GPU erholt sich ein paar Sekunden später.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers', 'TdrDelay', 8, 'delete')],
  },

  // ===================================================================== ping
  {
    id: 'net.rss', category: 'network', group: 'net-adapter', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Receive Side Scaling on', 'Receive Side Scaling an'),
    description: L('Spreads incoming network packets over several CPU cores instead of one, which keeps ping stable while the CPU is busy with a game.', 'Verteilt eingehende Pakete auf mehrere CPU-Kerne statt auf einen. Hält den Ping stabil, wenn die CPU mit dem Spiel ausgelastet ist.'),
    consequences: L('The adapter resets for a second. Adapters without RSS are skipped.', 'Der Adapter startet kurz neu. Adapter ohne RSS werden übersprungen.'),
    actions: [adapterProp('net.rss', ['*RSS'], '1')],
  },
  {
    id: 'net.transmit-buffers', category: 'network', group: 'net-adapter', tier: 'vip', risk: 'low', requiresRestart: 'none',
    title: L('Larger transmit buffers', 'Größere Sendepuffer'),
    description: L('Raises the adapter transmit buffers to 2048 so outgoing packets are not held back during bursts.', 'Erhöht die Sendepuffer des Adapters auf 2048, damit ausgehende Pakete bei Spitzen nicht warten müssen.'),
    consequences: L('Uses a little more memory. Adapters with a lower maximum keep their value.', 'Belegt etwas mehr Speicher. Adapter mit niedrigerem Maximum behalten ihren Wert.'),
    actions: [adapterProp('net.transmit-buffers', ['*TransmitBuffers'], '2048')],
  },
  {
    id: 'net.qos-reserve', category: 'network', group: 'network', tier: 'member', risk: 'low', requiresRestart: 'reboot',
    title: L('No reserved QoS bandwidth', 'Keine reservierte QoS-Bandbreite'),
    description: L('Sets the QoS packet scheduler limit to 0 %, so no bandwidth is held back for Windows services.', 'Setzt das Limit des QoS-Paketplaners auf 0 %, damit keine Bandbreite für Windows-Dienste zurückgehalten wird.'),
    consequences: L('Only matters when QoS policies are active. Harmless otherwise.', 'Wirkt nur, wenn QoS-Richtlinien aktiv sind. Sonst harmlos.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Psched', 'NonBestEffortLimit', 0, 'delete')],
  },
  {
    id: 'net.update-bandwidth', category: 'network', group: 'net-bufferbloat', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Updates never eat your bandwidth', 'Updates fressen keine Bandbreite'),
    description: L('Windows Update and Store downloads use at most 20 % of your bandwidth while you are active, so they do not spike your ping mid-game.', 'Windows-Update- und Store-Downloads nutzen höchstens 20 % deiner Bandbreite, solange du aktiv bist. So steigt dein Ping im Spiel nicht.'),
    consequences: L('Large updates take longer to download while you use the PC.', 'Große Updates laden länger, während du den PC nutzt.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization', 'DOPercentageMaxForegroundBandwidth', 20, 'delete')],
  },

  // ===================================================================== game priority
  game('r6', 'Rainbow Six Siege', 'RainbowSix.exe'),
  game('rocketleague', 'Rocket League', 'RocketLeague.exe'),
  game('overwatch', 'Overwatch 2', 'Overwatch.exe'),
  game('lol', 'League of Legends', 'League of Legends.exe'),
  game('cod', 'Call of Duty', 'cod.exe'),
  game('gta5', 'GTA V', 'GTA5.exe'),
  game('pubg', 'PUBG', 'TslGame.exe'),
  game('rivals', 'Marvel Rivals', 'Marvel-Win64-Shipping.exe'),
  game('roblox', 'Roblox', 'RobloxPlayerBeta.exe'),
  game('deadlock', 'Deadlock', 'deadlock.exe'),
];

export const fpsPresets: Preset[] = [
  {
    id: 'preset.ping', category: 'network', tier: 'booster',
    title: L('Lowest ping', 'Niedrigster Ping'),
    description: L('Adapter, scheduler and update settings that keep ping low and stable.', 'Adapter-, Planer- und Update-Einstellungen für niedrigen, stabilen Ping.'),
    tweakIds: ['net.nagle', 'net.adapter-power', 'net.eee', 'net.rss', 'net.flow-control', 'net.do-limit', 'net.update-bandwidth', 'net.qos-reserve', 'power.wifi-max'],
  },
  {
    id: 'preset.no-input-lag', category: 'windows', tier: 'booster',
    title: L('No input lag', 'Kein Input-Lag'),
    description: L('Mouse, keyboard and USB stay awake and respond instantly.', 'Maus, Tastatur und USB bleiben wach und reagieren sofort.'),
    tweakIds: ['input.usb-power', 'gaming.mouse-accel', 'input.filter-keys', 'input.key-repeat', 'cpu.usb-suspend', 'power.usb3-link', 'gaming.gamemode', 'gaming.dvr'],
  },
];
