// Second batch of the Migu tweak library: network, input, CPU/power, memory, storage, Edge, Windows Update,
// game profiles and more services. Same rules as tweaks.ts: every tweak is fully reversible. Registry values and
// services are backed up by the app; PowerShell tweaks keep their own backup under HKCU\Software\Migu Tweaking Utility.
import type { Tweak, TweakGroup, Preset, RegAction, ServiceAction, PsAction, Localized } from '../types';

const L = (en: string, de: string): Localized => ({ en, de });
const dw = (path: string, name: string, value: number, revertTo?: number | 'delete'): RegAction => ({
  type: 'reg', path, name, valueType: 'DWord', value,
  revertTo: revertTo === undefined ? undefined : revertTo === 'delete' ? { delete: true } : { value: revertTo },
});
const sz = (path: string, name: string, value: string, revertTo?: string | 'delete'): RegAction => ({
  type: 'reg', path, name, valueType: 'String', value,
  revertTo: revertTo === undefined ? undefined : revertTo === 'delete' ? { delete: true } : { value: revertTo },
});
const svc = (name: string, startup: ServiceAction['startup'], revertTo: ServiceAction['startup']): ServiceAction => ({ type: 'service', name, startup, stop: true, revertTo });
const ps = (admin: boolean, apply: string, revert: string, detect: string): PsAction => ({ type: 'ps', admin, apply, revert, detect });

const ADV = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced';
const CDM = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager';
const EDGE = 'HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge';
const WU = 'HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate';
const MM = 'HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management';
const IFEO = 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options';
const BK = "HKCU:\\Software\\Migu Tweaking Utility\\Backup";

/**
 * A power-plan setting on the active plan (AC value). The previous AC value is saved once under BK and restored on
 * revert. powercfg /qh also lists hidden settings; the last two hex values it prints are the AC and DC indexes,
 * which works in every Windows display language.
 */
export function power(key: string, sub: string, setting: string, value: number): PsAction {
  const read = `$q = (powercfg.exe /qh scheme_current ${sub} ${setting}) -join ' '; $m = [regex]::Matches($q, '0x[0-9a-fA-F]{8}'); if ($m.Count -lt 2) { throw 'Power setting not available on this PC' }; $ac = [Convert]::ToInt64($m[$m.Count - 2].Value, 16)`;
  return ps(true,
    `${read}; if (-not (Test-Path '${BK}')) { New-Item '${BK}' -Force | Out-Null }; if ($null -eq (Get-ItemProperty '${BK}' -Name '${key}' -ErrorAction SilentlyContinue)) { New-ItemProperty '${BK}' -Name '${key}' -Value $ac -PropertyType QWord -Force | Out-Null }; powercfg.exe /setacvalueindex scheme_current ${sub} ${setting} ${value}; if ($LASTEXITCODE -ne 0) { throw 'powercfg failed' }; powercfg.exe /setactive scheme_current`,
    `$v = (Get-ItemProperty '${BK}' -Name '${key}' -ErrorAction SilentlyContinue).'${key}'; if ($null -ne $v) { powercfg.exe /setacvalueindex scheme_current ${sub} ${setting} $v; powercfg.exe /setactive scheme_current; Remove-ItemProperty '${BK}' -Name '${key}' -ErrorAction SilentlyContinue }`,
    `${read}; $ac -eq ${value}`);
}

/** CPU and I/O priority for a game executable (Image File Execution Options PerfOptions). */
const gamePriority = (exe: string): RegAction[] => [
  dw(`${IFEO}\\${exe}\\PerfOptions`, 'CpuPriorityClass', 3, 'delete'),
  dw(`${IFEO}\\${exe}\\PerfOptions`, 'IoPriority', 3, 'delete'),
];

export const extraGroups: TweakGroup[] = [
  { id: 'edge', category: 'debloat', title: L('Microsoft Edge', 'Microsoft Edge'), description: L('Quiet Edge down without uninstalling it.', 'Bring Edge zur Ruhe, ohne es zu deinstallieren.') },
  { id: 'updates', category: 'debloat', title: L('Windows Update', 'Windows Update'), description: L('Keep updates, but on your terms.', 'Updates behalten – aber zu deinen Bedingungen.') },

  { id: 'network', category: 'network', title: L('Latency', 'Latenz'), description: L('TCP behaviour tuned for games.', 'TCP-Verhalten für Spiele optimiert.') },
  { id: 'input', category: 'windows', title: L('Mouse & keyboard', 'Maus & Tastatur'), description: L('Faster key repeat and no accidental pop-ups while gaming.', 'Schnellere Tastenwiederholung und keine versehentlichen Pop-ups beim Zocken.') },
  { id: 'cpu', category: 'windows', title: L('CPU & power plan', 'CPU & Energieplan'), description: L('Keep cores awake and boosting. Applied to your active power plan.', 'Kerne wach und im Boost halten. Wird auf deinen aktiven Energieplan angewendet.') },
  { id: 'memory', category: 'windows', title: L('Memory & system', 'Arbeitsspeicher & System'), description: L('Kernel, timer and memory behaviour.', 'Kernel-, Timer- und Speicherverhalten.') },
  { id: 'storage', category: 'windows', title: L('Storage & file system', 'Speicher & Dateisystem'), description: L('Less disk overhead and more free space.', 'Weniger Datenträger-Overhead und mehr freier Speicher.') },
  { id: 'customos', category: 'windows', title: L('CustomOS', 'CustomOS'), description: L('What stripped-down gaming Windows builds change, applied to your existing install and fully reversible.', 'Was abgespeckte Gaming-Windows-Builds ändern – auf deiner bestehenden Installation und vollständig umkehrbar.') },
  { id: 'games', category: 'windows', title: L('Game profiles', 'Spielprofile'), description: L('High CPU and I/O priority for specific games, every time they start.', 'Hohe CPU- und I/O-Priorität für bestimmte Spiele – bei jedem Start.') },
];

export const extraTweaks: Tweak[] = [
  // ===================================================================== DEBLOAT · services







  {
    id: 'svc.search', category: 'debloat', group: 'services', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable search indexing', 'Suchindizierung deaktivieren'),
    description: L('Stops the Windows Search indexer from scanning your files in the background.', 'Der Windows-Suchindex durchsucht deine Dateien nicht mehr im Hintergrund.'),
    consequences: L('Start menu and Explorer search still work but become slower, and Outlook search is affected.', 'Suche in Start und Explorer funktioniert weiter, ist aber langsamer; die Outlook-Suche ist betroffen.'),
    actions: [svc('WSearch', 'Disabled', 'AutomaticDelayed')],
  },

  {
    id: 'svc.phone', category: 'debloat', group: 'services', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable telephony service', 'Telefondienst deaktivieren'),
    description: L('Turns off the Phone service used for cellular and VoIP telephony state.', 'Schaltet den Telefondienst für Mobilfunk- und VoIP-Telefonie ab.'),
    consequences: L('Only relevant for PCs with a SIM card or phone integrations.', 'Nur relevant für PCs mit SIM-Karte oder Telefonintegration.'),
    actions: [svc('PhoneSvc', 'Disabled', 'Manual')],
  },
  {
    id: 'svc.geolocation', category: 'debloat', group: 'services', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable geolocation service', 'Standortdienst deaktivieren'),
    description: L('Stops the service that tracks this PC\'s location.', 'Stoppt den Dienst, der den Standort dieses PCs ermittelt.'),
    consequences: L('Apps and automatic time zone cannot get your location.', 'Apps und die automatische Zeitzone erhalten keinen Standort mehr.'),
    actions: [svc('lfsvc', 'Disabled', 'Manual')],
  },
  {
    id: 'svc.remote-desktop', category: 'debloat', group: 'services', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable Remote Desktop services', 'Remotedesktop-Dienste deaktivieren'),
    description: L('Turns off incoming Remote Desktop connections and their helper services.', 'Schaltet eingehende Remotedesktop-Verbindungen und deren Hilfsdienste ab.'),
    consequences: L('Nobody can connect to this PC via Remote Desktop. Other remote tools (AnyDesk, Parsec) are unaffected.', 'Niemand kann sich per Remotedesktop verbinden. Andere Tools (AnyDesk, Parsec) sind nicht betroffen.'),
    actions: [svc('TermService', 'Disabled', 'Manual'), svc('SessionEnv', 'Disabled', 'Manual'), svc('UmRdpService', 'Disabled', 'Manual')],
  },
  {
    id: 'svc.smartcard', category: 'debloat', group: 'services', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Disable smart card services', 'Smartcard-Dienste deaktivieren'),
    description: L('Turns off smart card reader support.', 'Schaltet die Unterstützung für Smartcard-Leser ab.'),
    consequences: L('Smart cards and some corporate security keys stop working.', 'Smartcards und einige Firmen-Sicherheitsschlüssel funktionieren nicht mehr.'),
    actions: [svc('SCardSvr', 'Disabled', 'Manual'), svc('ScDeviceEnum', 'Disabled', 'Manual'), svc('SCPolicySvc', 'Disabled', 'Manual')],
  },

  // ===================================================================== DEBLOAT · telemetry / ads
  {
    id: 'telemetry.ceip', category: 'debloat', group: 'telemetry', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Customer Experience Program', 'Programm zur Verbesserung der Benutzerfreundlichkeit deaktivieren'),
    description: L('Opts this PC out of the Customer Experience Improvement Program and app inventory collection.', 'Meldet diesen PC vom Verbesserungsprogramm und der App-Inventarisierung ab.'),
    consequences: L('None.', 'Keine.'),
    actions: [
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\SQMClient\\Windows', 'CEIPEnable', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat', 'AITEnable', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat', 'DisableInventory', 1, 'delete'),
    ],
  },
  {
    id: 'telemetry.office', category: 'debloat', group: 'telemetry', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable Office telemetry', 'Office-Telemetrie deaktivieren'),
    description: L('Stops Microsoft 365 / Office apps from sending usage telemetry.', 'Microsoft 365 / Office sendet keine Nutzungstelemetrie mehr.'),
    consequences: L('None. Has no effect if Office is not installed.', 'Keine. Ohne Office ohne Wirkung.'),
    actions: [
      dw('HKCU\\Software\\Policies\\Microsoft\\office\\16.0\\common\\clienttelemetry', 'DisableTelemetry', 1, 'delete'),
      dw('HKCU\\Software\\Policies\\Microsoft\\office\\common\\clienttelemetry', 'SendTelemetry', 3, 'delete'),
    ],
  },
  {
    id: 'ads.settings-suggestions', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Remove suggestions in Settings', 'Vorschläge in den Einstellungen entfernen'),
    description: L('Hides suggested content and promotions inside the Settings app.', 'Blendet vorgeschlagene Inhalte und Werbung in der Einstellungen-App aus.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(CDM, 'SubscribedContent-338393Enabled', 0, 1), dw(CDM, 'SubscribedContent-353694Enabled', 0, 1), dw(CDM, 'SubscribedContent-353696Enabled', 0, 1)],
  },
  {
    id: 'ads.welcome', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('No "finish setting up" nags', 'Keine „Einrichtung abschließen“-Hinweise'),
    description: L('Stops the full-screen "Let\'s finish setting up your device" page and the welcome experience after updates.', 'Stoppt die Vollbildseite „Einrichtung abschließen“ und das Willkommenserlebnis nach Updates.'),
    consequences: L('None.', 'Keine.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement', 'ScoobeSystemSettingEnabled', 0, 1),
      dw(CDM, 'SubscribedContent-310093Enabled', 0, 1),
    ],
  },
  {
    id: 'ads.explorer-sync', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Remove OneDrive ads in Explorer', 'OneDrive-Werbung im Explorer entfernen'),
    description: L('Hides sync provider notifications (OneDrive/Microsoft 365 promos) in File Explorer.', 'Blendet Hinweise von Synchronisierungsanbietern (OneDrive/Microsoft-365-Werbung) im Explorer aus.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(ADV, 'ShowSyncProviderNotifications', 0, 1)],
  },
  {
    id: 'ads.notification-suggestions', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('No suggestion notifications', 'Keine Vorschlags-Benachrichtigungen'),
    description: L('Stops Windows from showing "suggested" pop-up notifications.', 'Windows zeigt keine „vorgeschlagenen“ Pop-up-Benachrichtigungen mehr.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings\\Windows.SystemToast.Suggested', 'Enabled', 0, 'delete')],
  },

  // ===================================================================== DEBLOAT · Edge
  {
    id: 'edge.sidebar', category: 'debloat', group: 'edge', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Remove Edge sidebar', 'Edge-Seitenleiste entfernen'),
    description: L('Removes the sidebar (and the Copilot button in it) from Microsoft Edge.', 'Entfernt die Seitenleiste (inklusive Copilot-Knopf) aus Microsoft Edge.'),
    consequences: L('Edge sidebar apps are no longer available.', 'Seitenleisten-Apps in Edge sind nicht mehr verfügbar.'),
    actions: [dw(EDGE, 'HubsSidebarEnabled', 0, 'delete')],
  },
  {
    id: 'edge.shopping', category: 'debloat', group: 'edge', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Edge shopping & recommendations', 'Edge-Shopping & Empfehlungen deaktivieren'),
    description: L('Turns off coupon pop-ups, shopping features and in-browser recommendations.', 'Schaltet Gutschein-Pop-ups, Shopping-Funktionen und Empfehlungen im Browser ab.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(EDGE, 'EdgeShoppingAssistantEnabled', 0, 'delete'), dw(EDGE, 'ShowRecommendationsEnabled', 0, 'delete'), dw(EDGE, 'EdgeCollectionsEnabled', 0, 'delete')],
  },
  {
    id: 'edge.telemetry', category: 'debloat', group: 'edge', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Edge data collection', 'Edge-Datensammlung deaktivieren'),
    description: L('Stops Edge from sending diagnostic data and browsing activity for personalization.', 'Edge sendet keine Diagnosedaten und keinen Browserverlauf zur Personalisierung mehr.'),
    consequences: L('News and ads in Edge become less personalized.', 'Nachrichten und Werbung in Edge werden weniger personalisiert.'),
    actions: [dw(EDGE, 'DiagnosticData', 0, 'delete'), dw(EDGE, 'PersonalizationReportingEnabled', 0, 'delete')],
  },
  {
    id: 'edge.newtab', category: 'debloat', group: 'edge', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Clean Edge new tab page', 'Saubere Edge-Startseite'),
    description: L('Removes the news feed and sponsored content from Edge\'s new tab page.', 'Entfernt den Newsfeed und gesponserte Inhalte von Edges neuer Registerkarte.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(EDGE, 'NewTabPageContentEnabled', 0, 'delete'), dw(EDGE, 'NewTabPageHideDefaultTopSites', 1, 'delete')],
  },

  // ===================================================================== DEBLOAT · Windows Update
  {
    id: 'upd.drivers', category: 'debloat', group: 'updates', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Don\'t install drivers via Windows Update', 'Keine Treiber über Windows Update'),
    description: L('Stops Windows Update from replacing your GPU and chipset drivers with older generic versions.', 'Windows Update ersetzt deine GPU- und Chipsatztreiber nicht mehr durch ältere Standardversionen.'),
    consequences: L('You install driver updates yourself (for example from the Driver Library).', 'Treiberupdates installierst du selbst (z. B. über die Treiberbibliothek).'),
    actions: [dw(WU, 'ExcludeWUDriversInQualityUpdate', 1, 'delete')],
  },
  {
    id: 'upd.no-auto-restart', category: 'debloat', group: 'updates', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('No forced restarts while signed in', 'Kein Zwangsneustart bei Anmeldung'),
    description: L('Windows Update will not restart the PC on its own while someone is signed in.', 'Windows Update startet den PC nicht selbstständig neu, solange jemand angemeldet ist.'),
    consequences: L('You need to restart yourself to finish installing updates.', 'Du musst selbst neu starten, um Updates abzuschließen.'),
    actions: [dw(WU + '\\AU', 'NoAutoRebootWithLoggedOnUsers', 1, 'delete')],
  },
  {
    id: 'upd.p2p', category: 'debloat', group: 'updates', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable update sharing (P2P)', 'Update-Freigabe (P2P) deaktivieren'),
    description: L('Stops Delivery Optimization from uploading updates to other PCs, which can eat upload bandwidth while gaming.', 'Übermittlungsoptimierung lädt keine Updates mehr zu anderen PCs hoch – das kann beim Zocken Upload-Bandbreite fressen.'),
    consequences: L('Updates still download normally from Microsoft.', 'Updates werden weiter normal von Microsoft heruntergeladen.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization', 'DODownloadMode', 0, 'delete')],
  },
  {
    id: 'upd.defer-features', category: 'debloat', group: 'updates', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Delay feature updates by a year', 'Funktionsupdates um ein Jahr verzögern'),
    description: L('Big yearly Windows upgrades wait 365 days. Security updates still install normally.', 'Große jährliche Windows-Upgrades warten 365 Tage. Sicherheitsupdates werden weiter normal installiert.'),
    consequences: L('You get new Windows features later. Only works on Pro, Education and Enterprise editions.', 'Neue Windows-Funktionen kommen später. Wirkt nur bei Pro, Education und Enterprise.'),
    actions: [dw(WU, 'DeferFeatureUpdates', 1, 'delete'), dw(WU, 'DeferFeatureUpdatesPeriodInDays', 365, 'delete')],
  },

  // ===================================================================== WINDOWS · network
  {
    id: 'net.nagle', category: 'network', group: 'network', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Disable Nagle\'s algorithm', 'Nagle-Algorithmus deaktivieren'),
    description: L('Sends small TCP packets immediately instead of bundling them, on every active network adapter.', 'Sendet kleine TCP-Pakete sofort statt gebündelt – auf jedem aktiven Netzwerkadapter.'),
    consequences: L('Can reduce latency in TCP-based games. Slightly more packets on the network.', 'Kann die Latenz in TCP-basierten Spielen senken. Etwas mehr Pakete im Netzwerk.'),
    actions: [ps(true,
      "$n = 0; Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces' | ForEach-Object { $p = Get-ItemProperty $_.PSPath; if ($p.DhcpIPAddress -or ($p.IPAddress -and $p.IPAddress[0] -ne '0.0.0.0')) { Set-ItemProperty $_.PSPath TcpAckFrequency 1 -Type DWord; Set-ItemProperty $_.PSPath TCPNoDelay 1 -Type DWord; $n++ } }; if ($n -eq 0) { throw 'No active network adapter found' }",
      "Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces' | ForEach-Object { Remove-ItemProperty $_.PSPath -Name TcpAckFrequency, TCPNoDelay -ErrorAction SilentlyContinue }",
      "[bool](Get-ChildItem 'HKLM:\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces' | Where-Object { (Get-ItemProperty $_.PSPath).TCPNoDelay -eq 1 })")],
  },
  {
    id: 'net.adapter-power', category: 'network', group: 'network', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Keep network adapters awake', 'Netzwerkadapter wach halten'),
    description: L('Stops Windows from turning off your Ethernet/Wi-Fi adapter to save power.', 'Windows schaltet deinen Ethernet-/WLAN-Adapter nicht mehr zum Stromsparen ab.'),
    consequences: L('Fixes random disconnects and lag spikes after idle. Slightly more power use on laptops.', 'Behebt zufällige Verbindungsabbrüche und Lags nach Leerlauf. Etwas mehr Stromverbrauch bei Laptops.'),
    actions: [ps(true,
      "Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | ForEach-Object { Disable-NetAdapterPowerManagement -Name $_.Name -NoRestart -ErrorAction SilentlyContinue }",
      "Get-NetAdapter -Physical | ForEach-Object { Enable-NetAdapterPowerManagement -Name $_.Name -NoRestart -ErrorAction SilentlyContinue }",
      "$a = Get-NetAdapter -Physical | Where-Object Status -eq 'Up' | Get-NetAdapterPowerManagement -ErrorAction SilentlyContinue; [bool]$a -and -not ($a | Where-Object { $_.AllowComputerToTurnOffDevice -eq 'Enabled' })")],
  },
  {
    id: 'net.lso', category: 'network', group: 'network', tier: 'vip', risk: 'low', requiresRestart: 'none',
    title: L('Disable Large Send Offload', 'Large Send Offload deaktivieren'),
    description: L('The CPU segments outgoing packets itself instead of the network card, which avoids buffering delays on some adapters.', 'Die CPU teilt ausgehende Pakete selbst auf statt der Netzwerkkarte – vermeidet Pufferverzögerungen bei manchen Adaptern.'),
    consequences: L('Slightly higher CPU use during large uploads. The adapter reconnects for a second.', 'Etwas mehr CPU-Last bei großen Uploads. Der Adapter verbindet sich kurz neu.'),
    actions: [ps(true,
      "Get-NetAdapterLso -ErrorAction SilentlyContinue | Where-Object { $_.IPv4Enabled -or $_.IPv6Enabled } | ForEach-Object { Disable-NetAdapterLso -Name $_.Name -ErrorAction SilentlyContinue }",
      "Get-NetAdapterLso -ErrorAction SilentlyContinue | ForEach-Object { Enable-NetAdapterLso -Name $_.Name -ErrorAction SilentlyContinue }",
      "$l = Get-NetAdapterLso -ErrorAction SilentlyContinue; [bool]$l -and -not ($l | Where-Object { $_.IPv4Enabled -or $_.IPv6Enabled })")],
  },
  {
    id: 'net.teredo', category: 'network', group: 'network', tier: 'booster', risk: 'medium', requiresRestart: 'none',
    title: L('Disable Teredo tunneling', 'Teredo-Tunneling deaktivieren'),
    description: L('Turns off the Teredo IPv6-over-IPv4 tunnel adapter.', 'Schaltet den Teredo-Tunneladapter (IPv6 über IPv4) ab.'),
    consequences: L('Xbox app party chat and some Xbox Live multiplayer may report "Teredo unable to qualify".', 'Partychat in der Xbox-App und manches Xbox-Live-Multiplayer melden evtl. „Teredo kann sich nicht qualifizieren“.'),
    actions: [ps(true, "netsh.exe interface teredo set state disabled | Out-Null", "netsh.exe interface teredo set state default | Out-Null",
      "(Get-NetTeredoConfiguration -ErrorAction SilentlyContinue).Type -eq 'Disabled'")],
  },

  // ===================================================================== WINDOWS · input
  {
    id: 'input.key-repeat', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Fastest key repeat', 'Schnellste Tastenwiederholung'),
    description: L('Shortest delay before a held key repeats, at the fastest repeat rate.', 'Kürzeste Verzögerung, bevor eine gehaltene Taste wiederholt wird, mit höchster Wiederholrate.'),
    consequences: L('Holding a key repeats it almost immediately.', 'Gehaltene Tasten wiederholen sich fast sofort.'),
    actions: [sz('HKCU\\Control Panel\\Keyboard', 'KeyboardDelay', '0', '1'), sz('HKCU\\Control Panel\\Keyboard', 'KeyboardSpeed', '31', '31')],
  },
  {
    id: 'input.filter-keys', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Filter & Toggle Keys shortcuts', 'Filter- & Umschalttasten-Kurzbefehle deaktivieren'),
    description: L('Holding Right Shift or pressing Num Lock for 5 seconds no longer opens accessibility pop-ups mid-game.', 'Rechte Umschalttaste halten oder Num-Taste 5 Sekunden drücken öffnet mitten im Spiel keine Bedienungshilfen-Pop-ups mehr.'),
    consequences: L('The accessibility features themselves can still be enabled in Settings.', 'Die Bedienungshilfen selbst lassen sich weiter in den Einstellungen aktivieren.'),
    actions: [sz('HKCU\\Control Panel\\Accessibility\\Keyboard Response', 'Flags', '122', '126'), sz('HKCU\\Control Panel\\Accessibility\\ToggleKeys', 'Flags', '58', '62')],
  },
  {
    id: 'input.language-hotkey', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'signout',
    title: L('Disable Alt+Shift layout switching', 'Alt+Umschalt-Layoutwechsel deaktivieren'),
    description: L('Stops Alt+Shift and Ctrl+Shift from switching your keyboard layout by accident while gaming.', 'Alt+Umschalt und Strg+Umschalt wechseln beim Zocken nicht mehr versehentlich das Tastaturlayout.'),
    consequences: L('Switch layouts with Win+Space instead.', 'Layout stattdessen mit Win+Leertaste wechseln.'),
    actions: [sz('HKCU\\Keyboard Layout\\Toggle', 'Hotkey', '3', '1'), sz('HKCU\\Keyboard Layout\\Toggle', 'Language Hotkey', '3', '1'), sz('HKCU\\Keyboard Layout\\Toggle', 'Layout Hotkey', '3', '2')],
  },
  {
    id: 'input.gamebar-button', category: 'windows', group: 'input', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Controller Xbox button won\'t open Game Bar', 'Xbox-Taste öffnet keine Game Bar'),
    description: L('Pressing the Xbox/Guide button on a controller no longer opens Game Bar over your game.', 'Die Xbox-/Guide-Taste am Controller öffnet die Game Bar nicht mehr über dem Spiel.'),
    consequences: L('Open Game Bar with Win+G instead.', 'Game Bar stattdessen mit Win+G öffnen.'),
    actions: [dw('HKCU\\Software\\Microsoft\\GameBar', 'UseNexusForGameBarEnabled', 0, 1), dw('HKCU\\Software\\Microsoft\\GameBar', 'ShowStartupPanel', 0, 'delete')],
  },

  // ===================================================================== WINDOWS · CPU & power plan
  {
    id: 'cpu.core-parking', category: 'windows', group: 'cpu', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable CPU core parking', 'CPU-Core-Parking deaktivieren'),
    description: L('Keeps all CPU cores unparked so games never wait for a sleeping core to wake up.', 'Hält alle CPU-Kerne aktiv, damit Spiele nie auf einen schlafenden Kern warten.'),
    consequences: L('Higher idle power use and temperatures. Applies to the active power plan.', 'Höherer Leerlaufverbrauch und höhere Temperaturen. Gilt für den aktiven Energieplan.'),
    actions: [power('cpu.core-parking', 'SUB_PROCESSOR', 'CPMINCORES', 100)],
  },
  {
    id: 'cpu.min-state', category: 'windows', group: 'cpu', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Minimum CPU state 100%', 'Minimaler CPU-Zustand 100 %'),
    description: L('The CPU never clocks down below its base speed, removing ramp-up delay.', 'Die CPU taktet nie unter ihren Basistakt – keine Verzögerung beim Hochtakten.'),
    consequences: L('Noticeably higher idle power use and temperatures. Not recommended for laptops on battery.', 'Deutlich höherer Leerlaufverbrauch und höhere Temperaturen. Nicht für Laptops im Akkubetrieb.'),
    actions: [power('cpu.min-state', 'SUB_PROCESSOR', 'PROCTHROTTLEMIN', 100)],
  },
  {
    id: 'cpu.boost-aggressive', category: 'windows', group: 'cpu', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Aggressive CPU boost', 'Aggressiver CPU-Boost'),
    description: L('Tells the CPU to boost to its highest clocks as soon as load appears.', 'Die CPU boostet sofort auf ihre höchsten Takte, sobald Last entsteht.'),
    consequences: L('Slightly higher power use and temperatures under light load.', 'Etwas mehr Verbrauch und Temperatur bei leichter Last.'),
    actions: [power('cpu.boost-aggressive', 'SUB_PROCESSOR', 'PERFBOOSTMODE', 2)],
  },
  {
    id: 'cpu.usb-suspend', category: 'windows', group: 'cpu', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable USB selective suspend', 'Selektives USB-Energiesparen deaktivieren'),
    description: L('Windows no longer puts idle USB devices (mouse, keyboard, headset, DAC) to sleep.', 'Windows schickt ungenutzte USB-Geräte (Maus, Tastatur, Headset, DAC) nicht mehr schlafen.'),
    consequences: L('Fixes USB devices that briefly freeze or disconnect. Slightly more power use.', 'Behebt kurz einfrierende oder trennende USB-Geräte. Etwas mehr Stromverbrauch.'),
    actions: [power('cpu.usb-suspend', '2a737441-1930-4402-8d77-b2bebba308a3', '48e6b7a6-50f5-4782-a5d4-53bb8f07e226', 0)],
  },
  {
    id: 'cpu.pcie-aspm', category: 'windows', group: 'cpu', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Disable PCIe link power saving', 'PCIe-Link-Energiesparen deaktivieren'),
    description: L('Keeps the PCIe link to your GPU and NVMe drives at full power instead of entering low-power states.', 'Hält die PCIe-Verbindung zu GPU und NVMe-Laufwerken auf voller Leistung statt Stromsparzuständen.'),
    consequences: L('Removes wake-up latency. Slightly more idle power use.', 'Entfernt Aufwachlatenzen. Etwas mehr Leerlaufverbrauch.'),
    actions: [power('cpu.pcie-aspm', 'SUB_PCIEXPRESS', 'ASPM', 0)],
  },
  {
    id: 'cpu.disk-idle', category: 'windows', group: 'cpu', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Never turn off drives', 'Laufwerke nie abschalten'),
    description: L('Hard drives no longer spin down when idle, so there is no delay when a game loads from them.', 'Festplatten fahren im Leerlauf nicht mehr herunter – keine Verzögerung, wenn ein Spiel davon lädt.'),
    consequences: L('HDDs keep spinning. No effect on SSDs.', 'HDDs drehen weiter. Kein Effekt bei SSDs.'),
    actions: [power('cpu.disk-idle', 'SUB_DISK', 'DISKIDLE', 0)],
  },
  {
    id: 'exp.idle-disable', category: 'windows', group: 'experimental', tier: 'developer', risk: 'high', requiresRestart: 'none', experimental: true,
    title: L('Disable CPU idle states', 'CPU-Leerlaufzustände deaktivieren'),
    description: L('The CPU never enters idle (C-states) on the active power plan, for the lowest possible wake-up latency.', 'Die CPU geht im aktiven Energieplan nie in den Leerlauf (C-States) – für minimale Aufwachlatenz.'),
    consequences: L('CPU runs at 100% usage and very high temperatures permanently. Only for short benchmark sessions with strong cooling.', 'Die CPU läuft dauerhaft auf 100 % Auslastung und sehr hohen Temperaturen. Nur für kurze Benchmarks mit starker Kühlung.'),
    actions: [power('exp.idle-disable', 'SUB_PROCESSOR', 'IDLEDISABLE', 1)],
  },
  {
    id: 'exp.tsc-sync', category: 'windows', group: 'experimental', tier: 'developer', risk: 'medium', requiresRestart: 'reboot', experimental: true,
    title: L('Enhanced TSC sync policy', 'Erweiterte TSC-Synchronisierung'),
    description: L('Sets the boot option tscsyncpolicy to enhanced for tighter timestamp counter synchronization across cores.', 'Setzt die Boot-Option tscsyncpolicy auf enhanced für genauere Zeitstempel-Synchronisierung zwischen Kernen.'),
    consequences: L('Effect varies by CPU and is often not measurable.', 'Wirkung hängt von der CPU ab und ist oft nicht messbar.'),
    actions: [ps(true, "bcdedit.exe /set tscsyncpolicy enhanced | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'bcdedit failed' }", "bcdedit.exe /deletevalue tscsyncpolicy | Out-Null",
      "[bool]((bcdedit.exe /enum '{current}') -match 'tscsyncpolicy\\s+Enhanced')")],
  },

  // ===================================================================== WINDOWS · memory & system
  {
    id: 'mem.timer-resolution', category: 'windows', group: 'memory', tier: 'booster', risk: 'low', requiresRestart: 'reboot', minBuild: 22621,
    title: L('Global timer resolution', 'Globale Timer-Auflösung'),
    description: L('Restores the pre-Windows 11 behaviour where a game\'s high timer resolution applies system-wide, even when it is in the background.', 'Stellt das Verhalten vor Windows 11 wieder her: Die hohe Timer-Auflösung eines Spiels gilt systemweit, auch im Hintergrund.'),
    consequences: L('More consistent frame pacing in some games. Slightly higher power use while games run.', 'Gleichmäßigere Frametimes in manchen Spielen. Etwas mehr Verbrauch, während Spiele laufen.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel', 'GlobalTimerResolutionRequests', 1, 'delete')],
  },
  {
    id: 'mem.paging-executive', category: 'windows', group: 'memory', tier: 'vip', risk: 'low', requiresRestart: 'reboot',
    title: L('Keep kernel in RAM', 'Kernel im RAM halten'),
    description: L('Drivers and kernel code are never paged out to disk.', 'Treiber und Kernel-Code werden nie auf den Datenträger ausgelagert.'),
    consequences: L('Uses a little more RAM. Recommended only with 16 GB or more.', 'Belegt etwas mehr RAM. Nur ab 16 GB empfohlen.'),
    actions: [dw(MM, 'DisablePagingExecutive', 1, 0)],
  },
  {
    id: 'mem.svchost-split', category: 'windows', group: 'memory', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Group svchost processes', 'svchost-Prozesse bündeln'),
    description: L('Windows groups its services into far fewer svchost.exe processes, based on your installed RAM.', 'Windows bündelt seine Dienste in deutlich weniger svchost.exe-Prozesse, passend zu deinem RAM.'),
    consequences: L('Fewer processes and slightly less overhead. A crashing service can take its group down with it.', 'Weniger Prozesse und etwas weniger Overhead. Ein abstürzender Dienst kann seine Gruppe mitreißen.'),
    actions: [ps(true,
      "$kb = [int64]((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1KB) + 1024; Set-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control' SvcHostSplitThresholdInKB $kb -Type DWord",
      "Set-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control' SvcHostSplitThresholdInKB 3670016 -Type DWord",
      "(Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control').SvcHostSplitThresholdInKB -ge [int64]((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1KB)")],
  },
  {
    id: 'mem.startup-delay', category: 'windows', group: 'memory', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Remove startup app delay', 'Autostart-Verzögerung entfernen'),
    description: L('Windows starts your startup apps right after sign-in instead of waiting ~10 seconds.', 'Windows startet Autostart-Apps direkt nach der Anmeldung statt ~10 Sekunden zu warten.'),
    consequences: L('The desktop may feel busier for a moment after sign-in.', 'Der Desktop kann direkt nach der Anmeldung kurz ausgelasteter wirken.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Serialize', 'StartupDelayInMSec', 0, 'delete')],
  },
  {
    id: 'mem.fth', category: 'windows', group: 'memory', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Disable Fault Tolerant Heap', 'Fehlertoleranten Heap deaktivieren'),
    description: L('Windows no longer silently applies slower "safe" memory handling to apps that crashed before.', 'Windows wendet bei zuvor abgestürzten Apps nicht mehr still langsameres „sicheres“ Speicherhandling an.'),
    consequences: L('Apps that crash often may crash more instead of being patched around.', 'Häufig abstürzende Apps stürzen evtl. öfter ab, statt umgangen zu werden.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\FTH', 'Enabled', 0, 1)],
  },
  {
    id: 'mem.auto-maintenance', category: 'windows', group: 'memory', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable automatic maintenance', 'Automatische Wartung deaktivieren'),
    description: L('Stops Windows from running maintenance jobs (scans, indexing, diagnostics) when you step away.', 'Windows führt keine Wartungsjobs (Scans, Indizierung, Diagnose) mehr aus, wenn du weg bist.'),
    consequences: L('Run "Optimize Drives" (TRIM) yourself now and then. Windows Update is not affected.', 'Führe „Laufwerke optimieren“ (TRIM) ab und zu selbst aus. Windows Update ist nicht betroffen.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\Maintenance', 'MaintenanceDisabled', 1, 'delete')],
  },

  // ===================================================================== WINDOWS · storage
  {
    id: 'fs.last-access', category: 'windows', group: 'storage', tier: 'member', risk: 'low', requiresRestart: 'reboot', recommended: true,
    title: L('Disable last-access timestamps', 'Zeitstempel für letzten Zugriff deaktivieren'),
    description: L('NTFS stops writing a timestamp every time a file is read.', 'NTFS schreibt nicht mehr bei jedem Lesen einer Datei einen Zeitstempel.'),
    consequences: L('Fewer disk writes. Tools that sort by "last accessed" lose that information.', 'Weniger Schreibzugriffe. Tools, die nach „Letzter Zugriff“ sortieren, verlieren diese Info.'),
    actions: [ps(true, "fsutil.exe behavior set disablelastaccess 1 | Out-Null", "fsutil.exe behavior set disablelastaccess 2 | Out-Null",
      "((Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\FileSystem').NtfsDisableLastAccessUpdate -band 3) -eq 1")],
  },
  {
    id: 'fs.8dot3', category: 'windows', group: 'storage', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Disable 8.3 short names', '8.3-Kurznamen deaktivieren'),
    description: L('NTFS stops creating legacy DOS-style short names (like PROGRA~1) for new files.', 'NTFS erzeugt für neue Dateien keine alten DOS-Kurznamen (wie PROGRA~1) mehr.'),
    consequences: L('Faster file creation in big folders. Very old 16-bit software may not find files.', 'Schnelleres Anlegen von Dateien in großen Ordnern. Sehr alte 16-Bit-Software findet evtl. Dateien nicht.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\FileSystem', 'NtfsDisable8dot3NameCreation', 1, 2)],
  },
  {
    id: 'fs.reserved-storage', category: 'windows', group: 'storage', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Free reserved storage (~7 GB)', 'Reservierten Speicher freigeben (~7 GB)'),
    description: L('Releases the space Windows reserves for updates and temporary files.', 'Gibt den Platz frei, den Windows für Updates und temporäre Dateien reserviert.'),
    consequences: L('On a nearly full drive, updates may fail until you free space. Fails while an update is pending.', 'Auf fast vollen Laufwerken können Updates fehlschlagen. Schlägt fehl, solange ein Update aussteht.'),
    actions: [ps(true, "Set-WindowsReservedStorageState -State Disabled -ErrorAction Stop | Out-Null", "Set-WindowsReservedStorageState -State Enabled -ErrorAction Stop | Out-Null",
      "(Get-WindowsReservedStorageState).ReservedStorageState -eq 'Disabled'")],
  },
  {
    id: 'fs.folder-discovery', category: 'windows', group: 'storage', tier: 'booster', risk: 'low', requiresRestart: 'explorer',
    title: L('Disable folder type discovery', 'Ordnertyp-Erkennung deaktivieren'),
    description: L('Explorer stops scanning folder contents to guess a layout (Pictures, Music…), which makes large folders open faster.', 'Der Explorer analysiert Ordnerinhalte nicht mehr für ein Layout (Bilder, Musik …) – große Ordner öffnen schneller.'),
    consequences: L('All folders use the general layout.', 'Alle Ordner nutzen das allgemeine Layout.'),
    actions: [sz('HKCU\\Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\Shell\\Bags\\AllFolders\\Shell', 'FolderType', 'NotSpecified', 'delete')],
  },

  // ===================================================================== WINDOWS · CustomOS
  {
    id: 'os.vbs', category: 'windows', group: 'customos', tier: 'vip', risk: 'high', requiresRestart: 'reboot',
    title: L('Disable Memory Integrity & VBS', 'Speicher-Integrität & VBS deaktivieren'),
    description: L('Turns off virtualization-based security and Memory Integrity (HVCI). Microsoft itself names this as an option to gain gaming performance, often 5–10% on older CPUs.', 'Schaltet virtualisierungsbasierte Sicherheit und Speicher-Integrität (HVCI) ab. Microsoft selbst nennt das als Option für mehr Spieleleistung, oft 5–10 % auf älteren CPUs.'),
    consequences: L('Less protection against kernel-level malware. A few anti-cheats or corporate policies require it on.', 'Weniger Schutz vor Kernel-Malware. Einige Anti-Cheats oder Firmenrichtlinien verlangen es eingeschaltet.'),
    actions: [
      dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity', 'Enabled', 0, 1),
      dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard', 'EnableVirtualizationBasedSecurity', 0, 'delete'),
    ],
  },
  {
    id: 'os.smartscreen', category: 'windows', group: 'customos', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Disable SmartScreen for apps', 'SmartScreen für Apps deaktivieren'),
    description: L('Windows no longer checks every downloaded program with Microsoft before it runs.', 'Windows prüft heruntergeladene Programme vor dem Start nicht mehr bei Microsoft.'),
    consequences: L('No warning before running unknown downloads. Only run software you trust.', 'Keine Warnung mehr vor unbekannten Downloads. Starte nur Software, der du vertraust.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'EnableSmartScreen', 0, 'delete')],
  },
  {
    id: 'os.lockscreen', category: 'windows', group: 'customos', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Skip the lock screen', 'Sperrbildschirm überspringen'),
    description: L('Goes straight to the sign-in box at start and when waking the PC.', 'Geht beim Start und Aufwecken direkt zur Anmeldung.'),
    consequences: L('No clock and widgets before sign-in.', 'Keine Uhr und Widgets vor der Anmeldung.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Personalization', 'NoLockScreen', 1, 'delete')],
  },
  {
    id: 'os.uac-quiet', category: 'windows', group: 'customos', tier: 'developer', risk: 'high', requiresRestart: 'none',
    title: L('No admin prompts (UAC silent)', 'Keine Admin-Abfragen (UAC still)'),
    description: L('Administrators are no longer asked for confirmation; UAC itself stays on, so Store apps keep working.', 'Administratoren werden nicht mehr gefragt; UAC selbst bleibt an, damit Store-Apps weiter funktionieren.'),
    consequences: L('Any program you start can make system changes without asking. Not recommended for shared PCs.', 'Jedes gestartete Programm kann ohne Nachfrage Systemänderungen machen. Nicht für gemeinsam genutzte PCs.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System', 'ConsentPromptBehaviorAdmin', 0, 5)],
  },
  {
    id: 'os.notifications', category: 'windows', group: 'customos', tier: 'booster', risk: 'low', requiresRestart: 'signout',
    title: L('Turn off all notifications', 'Alle Benachrichtigungen ausschalten'),
    description: L('No toast pop-ups from any app, ever. Nothing slides over your game.', 'Keine Pop-ups von irgendeiner App. Nichts schiebt sich über dein Spiel.'),
    consequences: L('You also miss notifications you might want (Discord, mail).', 'Du verpasst auch gewünschte Benachrichtigungen (Discord, Mail).'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications', 'ToastEnabled', 0, 1)],
  },
  {
    id: 'os.storage-sense', category: 'windows', group: 'customos', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable Storage Sense', 'Speicheroptimierung deaktivieren'),
    description: L('Windows stops deleting files in the background on its own; you clean with Migu instead.', 'Windows löscht nicht mehr selbst im Hintergrund Dateien; du räumst mit Migu auf.'),
    consequences: L('Downloads and Recycle Bin are no longer cleaned automatically.', 'Downloads und Papierkorb werden nicht mehr automatisch geleert.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy', '01', 0, 1)],
  },
  {
    id: 'os.app-archiving', category: 'windows', group: 'customos', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22000,
    title: L('Disable automatic app archiving', 'Automatisches App-Archivieren deaktivieren'),
    description: L('Windows stops removing files of rarely used Store apps.', 'Windows entfernt keine Dateien selten genutzter Store-Apps mehr.'),
    consequences: L('Unused Store apps keep using their disk space.', 'Ungenutzte Store-Apps behalten ihren Speicherplatz.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Appx', 'AllowAutomaticAppArchiving', 0, 'delete')],
  },
  {
    id: 'os.aero-shake', category: 'windows', group: 'customos', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Disable shake to minimize', 'Schütteln zum Minimieren deaktivieren'),
    description: L('Shaking a window while dragging no longer minimizes all others.', 'Schütteln eines Fensters beim Ziehen minimiert nicht mehr alle anderen.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(ADV, 'DisallowShaking', 1, 'delete')],
  },
  {
    id: 'os.spotlight', category: 'windows', group: 'customos', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable Windows Spotlight', 'Windows-Blickpunkt deaktivieren'),
    description: L('No more downloaded pictures, "Learn about this picture" icons and promos on the desktop and lock screen.', 'Keine heruntergeladenen Bilder, „Mehr über dieses Bild“-Symbole und Werbung auf Desktop und Sperrbildschirm.'),
    consequences: L('Use your own wallpaper instead.', 'Nutze stattdessen dein eigenes Hintergrundbild.'),
    actions: [dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\CloudContent', 'DisableWindowsSpotlightFeatures', 1, 'delete'), dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\CloudContent', 'DisableSpotlightCollectionOnDesktop', 1, 'delete')],
  },
  {
    id: 'os.sign-in-animation', category: 'windows', group: 'customos', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Skip first sign-in animation', 'Animation bei der ersten Anmeldung überspringen'),
    description: L('New accounts go straight to the desktop instead of the "Hi / We\'re getting things ready" screens.', 'Neue Konten gehen direkt zum Desktop statt zu „Hallo / Wir bereiten alles vor“.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System', 'EnableFirstLogonAnimation', 0, 'delete')],
  },
  {
    id: 'os.mitigations-sehop', category: 'windows', group: 'customos', tier: 'developer', risk: 'high', requiresRestart: 'reboot', experimental: true,
    title: L('Disable SEHOP', 'SEHOP deaktivieren'),
    description: L('Turns off Structured Exception Handler Overwrite Protection, as some gaming OS builds do.', 'Schaltet den SEHOP-Schutz ab, wie es manche Gaming-OS-Builds tun.'),
    consequences: L('Weaker protection against a class of exploits; no measurable FPS gain on modern CPUs.', 'Schwächerer Schutz gegen eine Klasse von Exploits; kein messbarer FPS-Gewinn auf modernen CPUs.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\kernel', 'DisableExceptionChainValidation', 1, 'delete')],
  },
  {
    id: 'os.edge-uninstall-allow', category: 'windows', group: 'customos', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Allow uninstalling Edge (EU)', 'Edge-Deinstallation erlauben (EU)'),
    description: L('Unlocks the Uninstall button for Microsoft Edge in Settings > Apps, as allowed in the EEA.', 'Schaltet den Deinstallieren-Knopf für Microsoft Edge in Einstellungen > Apps frei, wie im EWR erlaubt.'),
    consequences: L('Some Windows widgets open links in another browser afterwards.', 'Einige Windows-Widgets öffnen Links danach in einem anderen Browser.'),
    actions: [{ type: 'reg', path: 'HKLM\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Microsoft Edge', name: 'NoRemove', valueType: 'DWord', value: 0, revertTo: { value: 1 } }],
  },

  // ===================================================================== WINDOWS · games
  {
    id: 'games.fortnite', category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Fortnite: high priority', 'Fortnite: hohe Priorität'),
    description: L('Fortnite always starts with high CPU and I/O priority.', 'Fortnite startet immer mit hoher CPU- und I/O-Priorität.'),
    consequences: L('Background apps (Discord, browser) get less CPU time while Fortnite runs.', 'Hintergrund-Apps (Discord, Browser) bekommen weniger CPU-Zeit, während Fortnite läuft.'),
    actions: gamePriority('FortniteClient-Win64-Shipping.exe'),
  },
  {
    id: 'games.cs2', category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Counter-Strike 2: high priority', 'Counter-Strike 2: hohe Priorität'),
    description: L('CS2 always starts with high CPU and I/O priority.', 'CS2 startet immer mit hoher CPU- und I/O-Priorität.'),
    consequences: L('Background apps get less CPU time while CS2 runs.', 'Hintergrund-Apps bekommen weniger CPU-Zeit, während CS2 läuft.'),
    actions: gamePriority('cs2.exe'),
  },
  {
    id: 'games.valorant', category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('VALORANT: high priority', 'VALORANT: hohe Priorität'),
    description: L('VALORANT always starts with high CPU and I/O priority.', 'VALORANT startet immer mit hoher CPU- und I/O-Priorität.'),
    consequences: L('Background apps get less CPU time while VALORANT runs.', 'Hintergrund-Apps bekommen weniger CPU-Zeit, während VALORANT läuft.'),
    actions: gamePriority('VALORANT-Win64-Shipping.exe'),
  },
  {
    id: 'games.apex', category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Apex Legends: high priority', 'Apex Legends: hohe Priorität'),
    description: L('Apex Legends always starts with high CPU and I/O priority.', 'Apex Legends startet immer mit hoher CPU- und I/O-Priorität.'),
    consequences: L('Background apps get less CPU time while Apex runs.', 'Hintergrund-Apps bekommen weniger CPU-Zeit, während Apex läuft.'),
    actions: gamePriority('r5apex.exe'),
  },
  {
    id: 'games.minecraft', category: 'windows', group: 'games', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Minecraft (Java): high priority', 'Minecraft (Java): hohe Priorität'),
    description: L('javaw.exe always starts with high CPU and I/O priority.', 'javaw.exe startet immer mit hoher CPU- und I/O-Priorität.'),
    consequences: L('Applies to every Java GUI app on this PC, not only Minecraft.', 'Gilt für jede Java-Oberflächen-App auf diesem PC, nicht nur Minecraft.'),
    actions: gamePriority('javaw.exe'),
  },

  // ===================================================================== WINDOWS · taskbar / start / explorer / visuals
  {
    id: 'taskbar.copilot', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'explorer', minBuild: 22000,
    title: L('Hide Copilot button', 'Copilot-Knopf ausblenden'),
    description: L('Removes the Copilot button from the taskbar.', 'Entfernt den Copilot-Knopf aus der Taskleiste.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw(ADV, 'ShowCopilotButton', 0, 1)],
  },
  {
    id: 'taskbar.chat', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'explorer', minBuild: 22000,
    title: L('Hide Chat (Teams) icon', 'Chat-Symbol (Teams) ausblenden'),
    description: L('Removes the Teams Chat icon from the Windows 11 taskbar.', 'Entfernt das Teams-Chat-Symbol aus der Windows-11-Taskleiste.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw(ADV, 'TaskbarMn', 0, 1)],
  },
  {
    id: 'start.recently-added', category: 'windows', group: 'start', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Hide "Recently added" apps', '„Zuletzt hinzugefügt“ ausblenden'),
    description: L('Removes the recently installed apps list from Start.', 'Entfernt die Liste zuletzt installierter Apps aus Start.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\Explorer', 'HideRecentlyAddedApps', 1, 'delete')],
  },
  {
    id: 'explorer.full-path', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Full path in title bar', 'Vollständiger Pfad in der Titelleiste'),
    description: L('Explorer windows show the complete folder path.', 'Explorer-Fenster zeigen den vollständigen Ordnerpfad.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CabinetState', 'FullPath', 1, 0)],
  },
  {
    id: 'explorer.snap-flyout', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22000,
    title: L('No snap layouts on hover', 'Keine Andock-Layouts beim Hovern'),
    description: L('Hovering the maximize button no longer pops up snap layouts.', 'Beim Hovern über „Maximieren“ erscheinen keine Andock-Layouts mehr.'),
    consequences: L('Snapping with Win+arrow keys still works.', 'Andocken mit Win+Pfeiltasten funktioniert weiter.'),
    actions: [dw(ADV, 'EnableSnapAssistFlyout', 0, 1)],
  },
  {
    id: 'visual.wallpaper-quality', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Full-quality wallpaper', 'Hintergrundbild in voller Qualität'),
    description: L('Windows stops recompressing your wallpaper to 85% JPEG quality.', 'Windows komprimiert dein Hintergrundbild nicht mehr auf 85 % JPEG-Qualität.'),
    consequences: L('Sharper wallpaper. Set the wallpaper again to see the effect.', 'Schärferes Hintergrundbild. Setze es neu, um den Effekt zu sehen.'),
    actions: [dw('HKCU\\Control Panel\\Desktop', 'JPEGImportQuality', 100, 'delete')],
  },
  {
    id: 'visual.logon-blur', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('No blur on sign-in screen', 'Keine Unschärfe beim Anmeldebildschirm'),
    description: L('Shows the sign-in background sharp instead of blurred.', 'Zeigt den Hintergrund der Anmeldung scharf statt verschwommen.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'DisableAcrylicBackgroundOnLogon', 1, 'delete')],
  },
  {
    id: 'visual.verbose-status', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Detailed startup & shutdown messages', 'Ausführliche Start- & Herunterfahr-Meldungen'),
    description: L('Shows what Windows is doing during boot, sign-in and shutdown instead of "Please wait".', 'Zeigt, was Windows beim Start, Anmelden und Herunterfahren tut, statt „Bitte warten“.'),
    consequences: L('Helpful to spot what slows down startup.', 'Hilft zu erkennen, was den Start verlangsamt.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System', 'VerboseStatus', 1, 'delete')],
  },

  // ===================================================================== GPU · Windows graphics
  {
    id: 'gpu.msi-mode', category: 'gpu', group: 'wingfx', tier: 'vip', risk: 'medium', requiresRestart: 'reboot',
    title: L('GPU interrupts: MSI mode', 'GPU-Interrupts: MSI-Modus'),
    description: L('Switches your graphics card to Message Signaled Interrupts, which lowers interrupt latency (DPC).', 'Stellt deine Grafikkarte auf Message Signaled Interrupts um – senkt die Interrupt-Latenz (DPC).'),
    consequences: L('Supported by all modern GPUs. Reapply after a clean driver install. Reverting restores the previous mode.', 'Von allen modernen GPUs unterstützt. Nach einer sauberen Treiberinstallation erneut anwenden. Zurücksetzen stellt den vorherigen Modus her.'),
    actions: [ps(true,
      `$n = 0; Get-PnpDevice -Class Display -PresentOnly | Where-Object InstanceId -like 'PCI*' | ForEach-Object { $k = "HKLM:\\SYSTEM\\CurrentControlSet\\Enum\\$($_.InstanceId)\\Device Parameters\\Interrupt Management\\MessageSignaledInterruptProperties"; $old = (Get-ItemProperty $k -Name MSISupported -ErrorAction SilentlyContinue).MSISupported; if (-not (Test-Path '${BK}\\MSI')) { New-Item '${BK}\\MSI' -Force | Out-Null }; $id = $_.InstanceId -replace '\\\\', '#'; if ($null -eq (Get-ItemProperty '${BK}\\MSI' -Name $id -ErrorAction SilentlyContinue)) { Set-ItemProperty '${BK}\\MSI' -Name $id -Value ([string]$(if ($null -eq $old) { 'none' } else { $old })) }; if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }; Set-ItemProperty $k MSISupported 1 -Type DWord; $n++ }; if ($n -eq 0) { throw 'No PCI graphics card found' }`,
      `$b = Get-ItemProperty '${BK}\\MSI' -ErrorAction SilentlyContinue; if ($b) { $b.PSObject.Properties | Where-Object Name -like 'PCI#*' | ForEach-Object { $k = "HKLM:\\SYSTEM\\CurrentControlSet\\Enum\\$($_.Name -replace '#', '\\')\\Device Parameters\\Interrupt Management\\MessageSignaledInterruptProperties"; if ($_.Value -eq 'none') { Remove-ItemProperty $k -Name MSISupported -ErrorAction SilentlyContinue } else { Set-ItemProperty $k MSISupported ([int]$_.Value) -Type DWord } }; Remove-Item '${BK}\\MSI' -Force }`,
      `$d = Get-PnpDevice -Class Display -PresentOnly | Where-Object InstanceId -like 'PCI*'; [bool]$d -and -not ($d | Where-Object { (Get-ItemProperty "HKLM:\\SYSTEM\\CurrentControlSet\\Enum\\$($_.InstanceId)\\Device Parameters\\Interrupt Management\\MessageSignaledInterruptProperties" -Name MSISupported -ErrorAction SilentlyContinue).MSISupported -ne 1 })`)],
  },
];

export const extraPresets: Preset[] = [
  { id: 'preset.network', category: 'windows', tier: 'booster', title: L('Low-latency network', 'Netzwerk mit niedriger Latenz'), description: L('Nagle off, adapters always awake, no P2P update uploads.', 'Nagle aus, Adapter immer wach, keine P2P-Update-Uploads.'),
    tweakIds: ['net.nagle', 'net.adapter-power', 'upd.p2p', 'cpu.usb-suspend'] },
  { id: 'preset.fps', category: 'windows', tier: 'booster', title: L('Max FPS', 'Maximale FPS'), description: L('Cores unparked, aggressive boost, global timer resolution and kernel in RAM.', 'Kerne aktiv, aggressiver Boost, globale Timer-Auflösung und Kernel im RAM.'),
    tweakIds: ['cpu.core-parking', 'cpu.boost-aggressive', 'cpu.pcie-aspm', 'cpu.usb-suspend', 'mem.timer-resolution', 'mem.paging-executive', 'mem.fth', 'resp.power-throttling', 'gaming.gamemode', 'gaming.dvr'] },
  { id: 'preset.no-nags', category: 'debloat', tier: 'member', title: L('No nags', 'Keine Nervereien'), description: L('Removes ads, suggestions, setup reminders and forced restarts.', 'Entfernt Werbung, Vorschläge, Einrichtungs-Erinnerungen und Zwangsneustarts.'),
    tweakIds: ['ads.start-suggestions', 'ads.tips', 'ads.settings-suggestions', 'ads.welcome', 'ads.explorer-sync', 'ads.notification-suggestions', 'edge.shopping', 'edge.newtab', 'upd.no-auto-restart', 'upd.drivers'] },
];
