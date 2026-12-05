// Network page (latency, adapter, bufferbloat, DNS) and App Tuner page (Discord, Chrome, Brave, OBS, launchers).
// Same rules as tweaks.ts: every tweak is reversible. PowerShell tweaks save what they change under
// HKCU\Software\Migu Tweaking Utility\Backup and restore exactly that on revert.
import type { Tweak, TweakGroup, Preset, RegAction, PsAction, Localized, Tier } from '../types';

const L = (en: string, de: string): Localized => ({ en, de });
const dw = (path: string, name: string, value: number, revertTo?: number | 'delete'): RegAction => ({
  type: 'reg', path, name, valueType: 'DWord', value,
  revertTo: revertTo === undefined ? undefined : revertTo === 'delete' ? { delete: true } : { value: revertTo },
});
const del = (path: string, name: string): RegAction => ({ type: 'reg', path, name, valueType: 'String', delete: true });
const ps = (admin: boolean, apply: string, revert: string, detect: string): PsAction => ({ type: 'ps', admin, apply, revert, detect });

const BK = 'HKCU:\\Software\\Migu Tweaking Utility\\Backup';
const RUN = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run';
const IFEO = 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options';
const CHROME = 'HKLM\\SOFTWARE\\Policies\\Google\\Chrome';
const BRAVE = 'HKLM\\SOFTWARE\\Policies\\BraveSoftware\\Brave';

/**
 * Sets an advanced driver property (by registry keyword, e.g. *InterruptModeration) on every physical adapter that
 * has it. The previous value per adapter is saved and restored on revert. Adapters reset for a second.
 */
export function adapterProp(key: string, keywords: string[], value: string): PsAction {
  const kw = keywords.map((k) => `'${k}'`).join(',');
  const find = `$props = Get-NetAdapter -Physical -ErrorAction SilentlyContinue | ForEach-Object { Get-NetAdapterAdvancedProperty -Name $_.Name -AllProperties -ErrorAction SilentlyContinue | Where-Object { @(${kw}) -contains $_.RegistryKeyword } }`;
  return ps(true,
    `${find}; if (-not $props) { throw 'No network adapter on this PC has this setting' }; $b = '${BK}\\${key}'; if (-not (Test-Path $b)) { New-Item $b -Force | Out-Null }; foreach ($p in $props) { $n = $p.Name + '|' + $p.RegistryKeyword; if ($null -eq (Get-ItemProperty $b -Name $n -ErrorAction SilentlyContinue)) { Set-ItemProperty $b -Name $n -Value ([string]$p.RegistryValue[0]) }; Set-NetAdapterAdvancedProperty -Name $p.Name -RegistryKeyword $p.RegistryKeyword -RegistryValue '${value}' -NoRestart -ErrorAction SilentlyContinue }; $props | Select-Object -ExpandProperty Name -Unique | ForEach-Object { Restart-NetAdapter -Name $_ -ErrorAction SilentlyContinue }`,
    `$b = Get-ItemProperty '${BK}\\${key}' -ErrorAction SilentlyContinue; if ($b) { $b.PSObject.Properties | Where-Object { $_.Name -like '*|*' } | ForEach-Object { $a, $k = $_.Name -split '\\|', 2; Set-NetAdapterAdvancedProperty -Name $a -RegistryKeyword $k -RegistryValue $_.Value -NoRestart -ErrorAction SilentlyContinue; Restart-NetAdapter -Name $a -ErrorAction SilentlyContinue }; Remove-Item '${BK}\\${key}' -Force }`,
    `${find}; [bool]$props -and -not ($props | Where-Object { [string]$_.RegistryValue[0] -ne '${value}' })`);
}

/**
 * Changes keys in an app's JSON settings file. The app is closed first so it does not overwrite the change.
 * Only the previous values of these keys are saved, so reverting one tweak never undoes another.
 */
function jsonSetting(key: string, process: string, file: string, values: Record<string, boolean | number | string>): PsAction {
  const lit = (v: boolean | number | string) => (typeof v === 'boolean' ? (v ? '$true' : '$false') : typeof v === 'number' ? String(v) : `'${v}'`);
  const names = Object.keys(values).map((k) => `'${k}'`).join(',');
  const set = Object.entries(values).map(([k, v]) => `$j | Add-Member -NotePropertyName '${k}' -NotePropertyValue ${lit(v)} -Force`).join('; ');
  const check = Object.entries(values).map(([k, v]) => `($j.'${k}' -eq ${lit(v)})`).join(' -and ');
  const open = `$f = [Environment]::ExpandEnvironmentVariables('${file}'); if (-not (Test-Path $f)) { throw 'App is not installed or was never started' }`;
  const close = `Get-Process ${process} -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 800`;
  const save = `$j | ConvertTo-Json -Depth 20 | Set-Content $f -Encoding UTF8`;
  return ps(false,
    `${open}; ${close}; $j = Get-Content $f -Raw | ConvertFrom-Json; $b = '${BK}\\Files'; if (-not (Test-Path $b)) { New-Item $b -Force | Out-Null }; if ($null -eq (Get-ItemProperty $b -Name '${key}' -ErrorAction SilentlyContinue)) { $old = @{}; foreach ($n in @(${names})) { $old[$n] = if ($j.PSObject.Properties.Name -contains $n) { $j.$n } else { '__missing__' } }; Set-ItemProperty $b -Name '${key}' -Value ($old | ConvertTo-Json -Compress) }; ${set}; ${save}`,
    `$v = (Get-ItemProperty '${BK}\\Files' -Name '${key}' -ErrorAction SilentlyContinue).'${key}'; if ($null -ne $v) { ${open}; ${close}; $j = Get-Content $f -Raw | ConvertFrom-Json; ($v | ConvertFrom-Json).PSObject.Properties | ForEach-Object { if ($_.Value -eq '__missing__') { $j.PSObject.Properties.Remove($_.Name) } else { $j | Add-Member -NotePropertyName $_.Name -NotePropertyValue $_.Value -Force } }; ${save}; Remove-ItemProperty '${BK}\\Files' -Name '${key}' }`,
    `$f = [Environment]::ExpandEnvironmentVariables('${file}'); if (-not (Test-Path $f)) { return $false }; $j = Get-Content $f -Raw | ConvertFrom-Json; ${check}`);
}

/** Same policy for Chrome and Brave. */
function browserPolicy(idBase: string, tier: Tier, name: string, value: number, title: [string, string], desc: [string, string], cons: [string, string], recommended = false): Tweak[] {
  return ([['chrome', CHROME, 'Chrome'], ['brave', BRAVE, 'Brave']] as const).map(([g, path, label]) => ({
    id: `${g}.${idBase}`, category: 'apps' as const, group: g, tier, risk: 'low' as const, requiresRestart: 'none' as const, recommended,
    title: L(`${label}: ${title[0]}`, `${label}: ${title[1]}`), description: L(...desc), consequences: L(...cons),
    actions: [dw(path, name, value, 'delete')],
  }));
}

const autostart = (id: string, group: string, app: string, runName: string): Tweak => ({
  id, category: 'apps', group, tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
  title: L(`${app}: don't start with Windows`, `${app}: nicht mit Windows starten`),
  description: L(`Removes ${app} from autostart so it does not slow down boot or run in the background while you play.`, `Entfernt ${app} aus dem Autostart, damit es den Start nicht bremst und beim Zocken nicht im Hintergrund läuft.`),
  consequences: L(`Start ${app} yourself when you need it.`, `Starte ${app} selbst, wenn du es brauchst.`),
  actions: [del(RUN, runName)],
});

/** DSCP 46 (Expedited Forwarding) for a game's traffic; honored by routers with QoS/SQM. */
const dscp = (exe: string) =>
  `New-NetQosPolicy -Name 'Migu ${exe}' -AppPathNameMatchCondition '${exe}' -DSCPAction 46 -NetworkProfile All -ErrorAction Stop | Out-Null`;
const GAMES = ['FortniteClient-Win64-Shipping.exe', 'cs2.exe', 'VALORANT-Win64-Shipping.exe', 'r5apex.exe', 'RocketLeague.exe', 'cod.exe', 'javaw.exe', 'League of Legends.exe', 'Overwatch.exe', 'RainbowSix.exe'];

export const netAppGroups: TweakGroup[] = [
  { id: 'net-adapter', category: 'network', title: L('Network adapter', 'Netzwerkadapter'), description: L('Driver settings that add delay to every packet.', 'Treibereinstellungen, die jedes Paket verzögern.') },
  { id: 'net-bufferbloat', category: 'network', title: L('Bufferbloat & QoS', 'Bufferbloat & QoS'), description: L('Keep game packets ahead of downloads and uploads.', 'Spielpakete vor Downloads und Uploads halten.') },
  { id: 'net-dns', category: 'network', title: L('DNS & name resolution', 'DNS & Namensauflösung') },

  { id: 'discord', category: 'apps', title: L('Discord', 'Discord') },
  { id: 'chrome', category: 'apps', title: L('Google Chrome', 'Google Chrome') },
  { id: 'brave', category: 'apps', title: L('Brave', 'Brave') },
  { id: 'obs', category: 'apps', title: L('OBS Studio', 'OBS Studio') },
  { id: 'launchers', category: 'apps', title: L('Game launchers', 'Spiele-Launcher') },
];

export const netAppTweaks: Tweak[] = [
  // ===================================================================== NETWORK · latency
  {
    id: 'net.rsc', category: 'network', group: 'network', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Disable Receive Segment Coalescing', 'Receive Segment Coalescing deaktivieren'),
    description: L('The adapter hands every received packet to Windows immediately instead of merging them first.', 'Der Adapter gibt jedes empfangene Paket sofort an Windows weiter, statt es erst zu bündeln.'),
    consequences: L('Slightly higher CPU use during large downloads.', 'Etwas mehr CPU-Last bei großen Downloads.'),
    actions: [ps(true, "Get-NetAdapterRsc -ErrorAction SilentlyContinue | ForEach-Object { Disable-NetAdapterRsc -Name $_.Name -ErrorAction SilentlyContinue }", "Get-NetAdapterRsc -ErrorAction SilentlyContinue | ForEach-Object { Enable-NetAdapterRsc -Name $_.Name -ErrorAction SilentlyContinue }",
      "$r = Get-NetAdapterRsc -ErrorAction SilentlyContinue; [bool]$r -and -not ($r | Where-Object { $_.IPv4Enabled -or $_.IPv6Enabled })")],
  },
  {
    id: 'net.bbr2', category: 'network', group: 'net-bufferbloat', tier: 'vip', risk: 'low', requiresRestart: 'none', minBuild: 22000,
    title: L('BBR2 congestion control', 'BBR2-Staukontrolle'),
    description: L('Switches TCP to BBR2, which keeps upload queues short instead of filling the router buffer. Reduces lag spikes while uploading or streaming.', 'Stellt TCP auf BBR2 um – hält Upload-Warteschlangen kurz, statt den Router-Puffer zu füllen. Weniger Lag-Spitzen beim Hochladen oder Streamen.'),
    consequences: L('Affects outgoing TCP only. Reverting returns to CUBIC (Windows default).', 'Betrifft nur ausgehendes TCP. Zurücksetzen stellt CUBIC (Windows-Standard) wieder her.'),
    actions: [ps(true,
      "'internet','internetcustom','datacenter','datacentercustom','compat' | ForEach-Object { netsh.exe int tcp set supplemental template=$_ congestionprovider=bbr2 | Out-Null }",
      "'internet','internetcustom','datacenter','datacentercustom','compat' | ForEach-Object { netsh.exe int tcp set supplemental template=$_ congestionprovider=cubic | Out-Null }",
      "(Get-NetTCPSetting -SettingName Internet -ErrorAction SilentlyContinue).CongestionProvider -eq 'BBR2'")],
  },
  {
    id: 'net.dscp-games', category: 'network', group: 'net-bufferbloat', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Priority tag for game traffic (DSCP 46)', 'Prioritäts-Markierung für Spieltraffic (DSCP 46)'),
    description: L('Marks packets of popular games as real-time traffic. Routers with QoS / SQM send them ahead of downloads.', 'Markiert Pakete beliebter Spiele als Echtzeitverkehr. Router mit QoS/SQM senden sie vor Downloads.'),
    consequences: L('Only helps if your router honors DSCP (most gaming routers, OpenWrt, pfSense). No effect otherwise.', 'Hilft nur, wenn dein Router DSCP beachtet (die meisten Gaming-Router, OpenWrt, pfSense). Sonst ohne Wirkung.'),
    actions: [
      { type: 'reg', path: 'HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\QoS', name: 'Do not use NLA', valueType: 'String', value: '1', revertTo: { delete: true } },
      ps(true,
        `Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object Name -like 'Migu *' | Remove-NetQosPolicy -Confirm:$false; ${GAMES.map(dscp).join('; ')}`,
        "Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object Name -like 'Migu *' | Remove-NetQosPolicy -Confirm:$false",
        `@(Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object Name -like 'Migu *').Count -ge ${GAMES.length}`),
    ],
  },
  {
    id: 'net.do-limit', category: 'network', group: 'net-bufferbloat', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Limit background update downloads', 'Hintergrund-Update-Downloads begrenzen'),
    description: L('Windows Update and Store downloads in the background may use at most 20% of your bandwidth, so they cannot flood your line mid-game.', 'Windows-Update- und Store-Downloads im Hintergrund nutzen höchstens 20 % deiner Bandbreite und können die Leitung beim Zocken nicht fluten.'),
    consequences: L('Background updates download more slowly.', 'Hintergrund-Updates laden langsamer.'),
    actions: [
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization', 'DOPercentageMaxBackgroundBandwidth', 20, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization', 'DOMaxUploadBandwidth', 1024, 'delete'),
    ],
  },
  {
    id: 'net.interrupt-moderation', category: 'network', group: 'net-adapter', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable interrupt moderation', 'Interrupt-Moderation deaktivieren'),
    description: L('The network card reports every packet right away instead of batching interrupts. Lowers network latency by a fraction of a millisecond.', 'Die Netzwerkkarte meldet jedes Paket sofort, statt Interrupts zu bündeln. Senkt die Netzwerklatenz um Bruchteile einer Millisekunde.'),
    consequences: L('More CPU interrupts under heavy traffic. The adapter reconnects for a second.', 'Mehr CPU-Interrupts bei viel Traffic. Der Adapter verbindet sich kurz neu.'),
    actions: [adapterProp('net.interrupt-moderation', ['*InterruptModeration'], '0')],
  },
  {
    id: 'net.flow-control', category: 'network', group: 'net-adapter', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Disable flow control', 'Flusskontrolle deaktivieren'),
    description: L('Stops pause frames between your PC and router that can stall traffic for a moment.', 'Stoppt Pause-Frames zwischen PC und Router, die den Verkehr kurz anhalten können.'),
    consequences: L('No downside on home networks. The adapter reconnects for a second.', 'Kein Nachteil im Heimnetz. Der Adapter verbindet sich kurz neu.'),
    actions: [adapterProp('net.flow-control', ['*FlowControl'], '0')],
  },
  {
    id: 'net.eee', category: 'network', group: 'net-adapter', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Energy-Efficient Ethernet', 'Energieeffizientes Ethernet deaktivieren'),
    description: L('The Ethernet link no longer naps between packets, which can cause small latency spikes.', 'Die Ethernet-Verbindung schläft nicht mehr zwischen Paketen – das kann kleine Latenzspitzen verursachen.'),
    consequences: L('A few milliwatts more power. The adapter reconnects for a second.', 'Ein paar Milliwatt mehr Verbrauch. Der Adapter verbindet sich kurz neu.'),
    actions: [adapterProp('net.eee', ['*EEE', 'EEELinkAdvertisement', 'AdvancedEEE', 'EnableGreenEthernet', 'GreenEthernet'], '0')],
  },
  {
    id: 'net.wake-adapter', category: 'network', group: 'net-adapter', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable adapter wake features', 'Weckfunktionen des Adapters deaktivieren'),
    description: L('The network card no longer wakes the PC on magic packets or patterns.', 'Die Netzwerkkarte weckt den PC nicht mehr durch Magic Packets oder Muster.'),
    consequences: L('Wake on LAN stops working.', 'Wake on LAN funktioniert nicht mehr.'),
    actions: [adapterProp('net.wake-adapter', ['*WakeOnMagicPacket', '*WakeOnPattern'], '0')],
  },
  {
    id: 'net.receive-buffers', category: 'network', group: 'net-adapter', tier: 'vip', risk: 'low', requiresRestart: 'none',
    title: L('Larger receive buffers', 'Größere Empfangspuffer'),
    description: L('Raises the adapter receive buffers to 2048 so bursts of packets are not dropped.', 'Erhöht die Empfangspuffer des Adapters auf 2048, damit Paketspitzen nicht verworfen werden.'),
    consequences: L('Uses a little more memory. Adapters with a lower maximum keep their value.', 'Belegt etwas mehr Speicher. Adapter mit niedrigerem Maximum behalten ihren Wert.'),
    actions: [adapterProp('net.receive-buffers', ['*ReceiveBuffers'], '2048')],
  },
  {
    id: 'net.netbios', category: 'network', group: 'net-dns', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Disable NetBIOS over TCP/IP', 'NetBIOS über TCP/IP deaktivieren'),
    description: L('Stops legacy NetBIOS broadcasts on every network adapter.', 'Stoppt veraltete NetBIOS-Broadcasts auf jedem Netzwerkadapter.'),
    consequences: L('Very old network shares and devices found by NetBIOS name may not be found.', 'Sehr alte Netzwerkfreigaben und Geräte, die per NetBIOS-Name gefunden werden, sind evtl. nicht auffindbar.'),
    actions: [ps(true,
      "Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\NetBT\\Parameters\\Interfaces' | ForEach-Object { Set-ItemProperty $_.PSPath NetbiosOptions 2 -Type DWord }",
      "Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\NetBT\\Parameters\\Interfaces' | ForEach-Object { Set-ItemProperty $_.PSPath NetbiosOptions 0 -Type DWord }",
      "$i = Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\NetBT\\Parameters\\Interfaces'; [bool]$i -and -not ($i | Where-Object { (Get-ItemProperty $_.PSPath).NetbiosOptions -ne 2 })")],
  },
  {
    id: 'net.llmnr', category: 'network', group: 'net-dns', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable LLMNR', 'LLMNR deaktivieren'),
    description: L('Turns off multicast name resolution, a common attack vector on public Wi-Fi.', 'Schaltet die Multicast-Namensauflösung ab – ein häufiger Angriffsweg in öffentlichen WLANs.'),
    consequences: L('None on normal home networks.', 'Keine im normalen Heimnetz.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows NT\\DNSClient', 'EnableMulticast', 0, 'delete')],
  },
  {
    id: 'net.dns-cloudflare', category: 'network', group: 'net-dns', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Use Cloudflare DNS (1.1.1.1)', 'Cloudflare-DNS nutzen (1.1.1.1)'),
    description: L('Faster, more private DNS lookups than most provider DNS servers. Websites and launchers resolve faster; in-game ping does not change.', 'Schnellere, privatere DNS-Abfragen als die meisten Provider-DNS. Websites und Launcher lösen schneller auf; der Ping im Spiel ändert sich nicht.'),
    consequences: L('Reverting restores your previous DNS servers.', 'Zurücksetzen stellt deine vorherigen DNS-Server wieder her.'),
    actions: [ps(true,
      `$b = '${BK}\\DNS'; if (-not (Test-Path $b)) { New-Item $b -Force | Out-Null }; Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | ForEach-Object { $cur = (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4).ServerAddresses; $static = (Get-ItemProperty "HKLM:\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces\\$($_.InterfaceGuid)" -ErrorAction SilentlyContinue).NameServer; if ($null -eq (Get-ItemProperty $b -Name $_.Name -ErrorAction SilentlyContinue)) { Set-ItemProperty $b -Name $_.Name -Value $(if ($static) { $static } else { 'dhcp' }) }; Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('1.1.1.1','1.0.0.1') }; Clear-DnsClientCache`,
      `$b = Get-ItemProperty '${BK}\\DNS' -ErrorAction SilentlyContinue; if ($b) { $b.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { if ($_.Value -eq 'dhcp') { Set-DnsClientServerAddress -InterfaceAlias $_.Name -ResetServerAddresses -ErrorAction SilentlyContinue } else { Set-DnsClientServerAddress -InterfaceAlias $_.Name -ServerAddresses ($_.Value -split '[, ]+' | Where-Object { $_ }) -ErrorAction SilentlyContinue } }; Remove-Item '${BK}\\DNS' -Force }; Clear-DnsClientCache`,
      "$a = Get-NetAdapter -Physical | Where-Object Status -eq 'Up'; [bool]$a -and -not ($a | Where-Object { (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4).ServerAddresses[0] -ne '1.1.1.1' })")],
  },

  // ===================================================================== APPS · Discord
  {
    id: 'discord.hwaccel', category: 'apps', group: 'discord', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Discord: turn off hardware acceleration', 'Discord: Hardwarebeschleunigung aus'),
    description: L('Discord stops using your GPU, which avoids stutters and FPS drops in games while Discord is open.', 'Discord nutzt deine GPU nicht mehr – vermeidet Ruckler und FPS-Einbrüche, während Discord offen ist.'),
    consequences: L('Discord closes once to apply. Screen sharing may use a little more CPU.', 'Discord wird zum Anwenden einmal geschlossen. Bildschirmübertragung braucht evtl. etwas mehr CPU.'),
    actions: [jsonSetting('discord.hwaccel', 'Discord', '%APPDATA%\\discord\\settings.json', { enableHardwareAcceleration: false })],
  },
  {
    id: 'discord.tray', category: 'apps', group: 'discord', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Discord: start minimized to tray', 'Discord: minimiert im Infobereich starten'),
    description: L('Discord opens quietly in the tray instead of popping up over your desktop.', 'Discord startet leise im Infobereich, statt über dem Desktop aufzugehen.'),
    consequences: L('Discord closes once to apply.', 'Discord wird zum Anwenden einmal geschlossen.'),
    actions: [jsonSetting('discord.tray', 'Discord', '%APPDATA%\\discord\\settings.json', { START_MINIMIZED: true, MINIMIZE_TO_TRAY: true })],
  },
  {
    id: 'discord.skip-update', category: 'apps', group: 'discord', tier: 'booster', risk: 'medium', requiresRestart: 'none',
    title: L('Discord: skip host update check', 'Discord: Host-Update-Prüfung überspringen'),
    description: L('Discord starts faster because it skips the desktop app update check at launch.', 'Discord startet schneller, weil es die Update-Prüfung der Desktop-App beim Start überspringt.'),
    consequences: L('Desktop app updates are delayed until you revert this or reinstall. Discord closes once to apply.', 'Updates der Desktop-App verzögern sich, bis du es zurücksetzt oder neu installierst. Discord wird einmal geschlossen.'),
    actions: [jsonSetting('discord.skip-update', 'Discord', '%APPDATA%\\discord\\settings.json', { SKIP_HOST_UPDATE: true })],
  },
  autostart('discord.autostart', 'discord', 'Discord', 'Discord'),

  // ===================================================================== APPS · Chrome & Brave (policies)
  ...browserPolicy('background', 'member', 'BackgroundModeEnabled', 0, ['no background mode', 'kein Hintergrundmodus'],
    ['The browser fully quits when you close it instead of running extensions and apps in the background.', 'Der Browser beendet sich beim Schließen vollständig, statt Erweiterungen und Apps im Hintergrund laufen zu lassen.'],
    ['Background notifications from web apps stop while the browser is closed.', 'Hintergrund-Benachrichtigungen von Web-Apps kommen nicht, solange der Browser zu ist.'], true),
  ...browserPolicy('metrics', 'member', 'MetricsReportingEnabled', 0, ['no usage statistics', 'keine Nutzungsstatistiken'],
    ['Stops sending usage statistics and crash reports.', 'Sendet keine Nutzungsstatistiken und Absturzberichte mehr.'], ['None.', 'Keine.'], true),
  ...browserPolicy('url-data', 'member', 'UrlKeyedAnonymizedDataCollectionEnabled', 0, ['no URL data collection', 'keine URL-Datensammlung'],
    ['Stops sending the URLs you visit for "anonymized" data collection.', 'Sendet besuchte URLs nicht mehr zur „anonymisierten“ Datensammlung.'], ['None.', 'Keine.'], true),
  ...browserPolicy('battery-saver', 'booster', 'BatterySaverModeAvailability', 0, ['no battery-saver throttling', 'keine Energiespar-Drosselung'],
    ['The browser no longer lowers frame rates and timers to save energy.', 'Der Browser senkt Bildraten und Timer nicht mehr zum Energiesparen.'], ['More battery use on laptops.', 'Mehr Akkuverbrauch bei Laptops.']),
  ...browserPolicy('hwaccel', 'member', 'HardwareAccelerationModeEnabled', 1, ['force GPU acceleration', 'GPU-Beschleunigung erzwingen'],
    ['Video, scrolling and WebGL always use the GPU.', 'Video, Scrollen und WebGL nutzen immer die GPU.'], ['Turn it off again if pages flicker.', 'Wieder ausschalten, falls Seiten flackern.']),
  {
    id: 'chrome.shopping', category: 'apps', group: 'chrome', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Chrome: no shopping features', 'Chrome: keine Shopping-Funktionen'),
    description: L('Removes price tracking and shopping lists.', 'Entfernt Preisverfolgung und Einkaufslisten.'), consequences: L('None.', 'Keine.'),
    actions: [dw(CHROME, 'ShoppingListEnabled', 0, 'delete')],
  },
  {
    id: 'chrome.gen-ai', category: 'apps', group: 'chrome', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Chrome: no AI features', 'Chrome: keine KI-Funktionen'),
    description: L('Turns off Gemini in Chrome, "Help me write" and other generative AI features.', 'Schaltet Gemini in Chrome, „Schreibhilfe“ und andere KI-Funktionen ab.'), consequences: L('None.', 'Keine.'),
    actions: [dw(CHROME, 'GenAiDefaultSettings', 2, 'delete'), dw(CHROME, 'GeminiSettings', 1, 'delete')],
  },
  ...([
    ['rewards', 'BraveRewardsDisabled', 'no Rewards & ads', 'keine Rewards & Werbung', 'Turns off Brave Rewards and Brave ads.', 'Schaltet Brave Rewards und Brave-Werbung ab.'],
    ['wallet', 'BraveWalletDisabled', 'no crypto wallet', 'keine Krypto-Wallet', 'Removes the built-in crypto wallet.', 'Entfernt die eingebaute Krypto-Wallet.'],
    ['vpn', 'BraveVPNDisabled', 'no VPN upsell', 'keine VPN-Werbung', 'Removes the Brave VPN button and prompts.', 'Entfernt den Brave-VPN-Knopf und Hinweise.'],
    ['ai', 'BraveAIChatEnabled', 'no Leo AI', 'keine Leo-KI', 'Turns off the Leo AI assistant.', 'Schaltet den KI-Assistenten Leo ab.'],
    ['news', 'BraveNewsDisabled', 'no news feed', 'kein Newsfeed', 'Removes Brave News from the new tab page.', 'Entfernt Brave News von der neuen Registerkarte.'],
    ['talk', 'BraveTalkDisabled', 'no Brave Talk', 'kein Brave Talk', 'Removes Brave Talk video calls.', 'Entfernt Brave-Talk-Videoanrufe.'],
    ['stats', 'BraveStatsPingEnabled', 'no usage ping', 'kein Nutzungs-Ping', 'Stops the daily usage ping.', 'Stoppt den täglichen Nutzungs-Ping.'],
    ['p3a', 'BraveP3AEnabled', 'no product analytics', 'keine Produktanalyse', 'Stops privacy-preserving product analytics (P3A).', 'Stoppt die Produktanalyse (P3A).'],
  ] as const).map(([id, name, en, de, dEn, dDe]): Tweak => ({
    id: `brave.${id}`, category: 'apps', group: 'brave', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: id !== 'talk',
    title: L(`Brave: ${en}`, `Brave: ${de}`), description: L(dEn, dDe), consequences: L('None.', 'Keine.'),
    actions: [dw(BRAVE, name, name.endsWith('Enabled') ? 0 : 1, 'delete')],
  })),

  // ===================================================================== APPS · OBS
  {
    id: 'obs.priority', category: 'apps', group: 'obs', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('OBS: above-normal priority', 'OBS: höhere Priorität'),
    description: L('OBS always starts with above-normal CPU priority so encoding keeps up while a game uses the CPU.', 'OBS startet immer mit erhöhter CPU-Priorität, damit das Encoding mithält, während ein Spiel die CPU nutzt.'),
    consequences: L('Games get slightly less CPU time while OBS records.', 'Spiele bekommen etwas weniger CPU-Zeit, während OBS aufnimmt.'),
    actions: [dw(`${IFEO}\\obs64.exe\\PerfOptions`, 'CpuPriorityClass', 6, 'delete')],
  },
  {
    id: 'obs.admin', category: 'apps', group: 'obs', tier: 'vip', risk: 'low', requiresRestart: 'none',
    title: L('OBS: always run as administrator', 'OBS: immer als Administrator starten'),
    description: L('OBS can raise its GPU priority when it runs as admin, which prevents encoding lag and dropped frames when a game maxes out the GPU.', 'Als Admin kann OBS seine GPU-Priorität erhöhen – verhindert Encoding-Lag und verlorene Frames, wenn ein Spiel die GPU auslastet.'),
    consequences: L('Windows asks for permission every time OBS starts (unless UAC is off).', 'Windows fragt bei jedem OBS-Start nach Erlaubnis (außer UAC ist aus).'),
    actions: [ps(false,
      "$p = (Get-ItemProperty 'HKLM:\\SOFTWARE\\OBS Studio' -ErrorAction SilentlyContinue).'(default)'; if (-not $p) { $p = \"$env:ProgramFiles\\obs-studio\" }; $exe = Join-Path $p 'bin\\64bit\\obs64.exe'; if (-not (Test-Path $exe)) { throw 'OBS Studio is not installed' }; $k = 'HKCU:\\Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers'; if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }; Set-ItemProperty $k -Name $exe -Value '~ RUNASADMIN'",
      "$k = 'HKCU:\\Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers'; (Get-ItemProperty $k -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -like '*obs64.exe' } | ForEach-Object { Remove-ItemProperty $k -Name $_.Name }",
      "[bool]((Get-ItemProperty 'HKCU:\\Software\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers' -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -like '*obs64.exe' -and $_.Value -like '*RUNASADMIN*' })")],
  },
  {
    id: 'obs.gpu-pref', category: 'apps', group: 'obs', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('OBS: use the high-performance GPU', 'OBS: Hochleistungs-GPU nutzen'),
    description: L('Windows always runs OBS on the dedicated graphics card, which is required for NVENC and game capture on laptops.', 'Windows startet OBS immer auf der dedizierten Grafikkarte – nötig für NVENC und Spielaufnahme auf Laptops.'),
    consequences: L('None on desktops with one GPU.', 'Keine auf Desktops mit einer GPU.'),
    actions: [ps(false,
      "$p = (Get-ItemProperty 'HKLM:\\SOFTWARE\\OBS Studio' -ErrorAction SilentlyContinue).'(default)'; if (-not $p) { $p = \"$env:ProgramFiles\\obs-studio\" }; $exe = Join-Path $p 'bin\\64bit\\obs64.exe'; if (-not (Test-Path $exe)) { throw 'OBS Studio is not installed' }; $k = 'HKCU:\\Software\\Microsoft\\DirectX\\UserGpuPreferences'; if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }; Set-ItemProperty $k -Name $exe -Value 'GpuPreference=2;'",
      "$k = 'HKCU:\\Software\\Microsoft\\DirectX\\UserGpuPreferences'; (Get-ItemProperty $k -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -like '*obs64.exe' } | ForEach-Object { Remove-ItemProperty $k -Name $_.Name }",
      "[bool]((Get-ItemProperty 'HKCU:\\Software\\Microsoft\\DirectX\\UserGpuPreferences' -ErrorAction SilentlyContinue).PSObject.Properties | Where-Object { $_.Name -like '*obs64.exe' -and $_.Value -like '*GpuPreference=2*' })")],
  },

  // ===================================================================== APPS · launchers
  autostart('launch.steam', 'launchers', 'Steam', 'Steam'),
  autostart('launch.epic', 'launchers', 'Epic Games Launcher', 'EpicGamesLauncher'),
  autostart('launch.spotify', 'launchers', 'Spotify', 'Spotify'),
  autostart('launch.ea', 'launchers', 'EA app', 'EADM'),
  autostart('launch.battlenet', 'launchers', 'Battle.net', 'Battle.net'),
  autostart('launch.ubisoft', 'launchers', 'Ubisoft Connect', 'Ubisoft Game Launcher'),
];

export const netAppPresets: Preset[] = [
  { id: 'preset.net-gaming', category: 'network', tier: 'booster', title: L('Gaming network', 'Gaming-Netzwerk'), description: L('Lowest latency on a wired connection.', 'Niedrigste Latenz bei Kabelverbindung.'),
    tweakIds: ['net.nagle', 'net.adapter-power', 'net.eee', 'net.flow-control', 'net.rsc', 'net.do-limit'] },
  { id: 'preset.net-bufferbloat', category: 'network', tier: 'vip', title: L('Anti-bufferbloat', 'Anti-Bufferbloat'), description: L('Keeps game packets ahead of uploads and background downloads.', 'Hält Spielpakete vor Uploads und Hintergrund-Downloads.'),
    tweakIds: ['net.bbr2', 'net.dscp-games', 'net.do-limit', 'upd.p2p'] },
  { id: 'preset.apps-quiet', category: 'apps', tier: 'member', title: L('Quiet apps', 'Ruhige Apps'), description: L('Discord and launchers stop starting with Windows; browsers stop running in the background.', 'Discord und Launcher starten nicht mehr mit Windows; Browser laufen nicht im Hintergrund.'),
    tweakIds: ['discord.autostart', 'discord.hwaccel', 'launch.steam', 'launch.epic', 'launch.spotify', 'chrome.background', 'brave.background'] },
  { id: 'preset.apps-streamer', category: 'apps', tier: 'booster', title: L('Streamer', 'Streamer'), description: L('OBS gets priority and the right GPU; Discord stops competing for the GPU.', 'OBS bekommt Priorität und die richtige GPU; Discord konkurriert nicht mehr um die GPU.'),
    tweakIds: ['obs.priority', 'obs.gpu-pref', 'discord.hwaccel'] },
];
