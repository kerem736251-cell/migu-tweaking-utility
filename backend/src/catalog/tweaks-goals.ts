// Fourth batch: power-saving fixes, deeper latency tuning and leftover background services. Same rules as the other
// batches: every change has a real revert, power-plan values are backed up by power(), registry values by the app.
import type { Tweak, TweakGroup, Preset, RegAction, ServiceAction, Localized } from '../types';
import { power } from './tweaks-extra';

const L = (en: string, de: string): Localized => ({ en, de });
const dw = (path: string, name: string, value: number, revertTo?: number | 'delete'): RegAction => ({
  type: 'reg', path, name, valueType: 'DWord', value,
  revertTo: revertTo === undefined ? undefined : revertTo === 'delete' ? { delete: true } : { value: revertTo },
});
const svc = (name: string, startup: ServiceAction['startup'], revertTo: ServiceAction['startup']): ServiceAction => ({ type: 'service', name, startup, stop: true, revertTo });

const IFEO = 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Image File Execution Options';
const USB = '2a737441-1930-4402-8d77-b2bebba308a3';
const WIFI = '19cbb8fa-5279-450e-9fac-8a3d5fedd0c1';

export const goalGroups: TweakGroup[] = [
  { id: 'powersave', category: 'windows', title: L('Power saving', 'Energiesparen'), description: L('Stop power saving from holding your hardware back. Applied to your active power plan.', 'Energiesparen bremst deine Hardware nicht mehr aus. Gilt für deinen aktiven Energieplan.') },
  { id: 'latency', category: 'windows', title: L('Deeper latency', 'Tiefere Latenz'), description: L('Input and scheduling changes for competitive play. Small gains, test them one by one.', 'Eingabe- und Scheduling-Änderungen für kompetitives Spielen. Kleine Gewinne, einzeln testen.') },
];

export const goalTweaks: Tweak[] = [
  // ===================================================================== power saving
  {
    id: 'power.usb3-link', category: 'windows', group: 'powersave', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('USB 3 link power management off', 'USB-3-Link-Energieverwaltung aus'),
    description: L('USB 3 ports stay in full power instead of dropping into low-power link states between packets.', 'USB-3-Ports bleiben voll versorgt, statt zwischen Paketen in Stromsparzustände zu wechseln.'),
    consequences: L('Slightly more power use. Can fix micro-stutters with USB headsets and capture cards.', 'Etwas mehr Stromverbrauch. Kann Mikroruckler bei USB-Headsets und Capture-Karten beheben.'),
    actions: [power('power.usb3-link', USB, 'd4e98f31-5ffe-4ce1-be31-1b38b384c009', 0)],
  },
  {
    id: 'power.wifi-max', category: 'windows', group: 'powersave', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Wi-Fi adapter at maximum performance', 'WLAN-Adapter auf Höchstleistung'),
    description: L('The wireless adapter no longer sleeps between packets, which causes ping spikes on Wi-Fi.', 'Der WLAN-Adapter schläft nicht mehr zwischen Paketen, was auf WLAN Ping-Spitzen verursacht.'),
    consequences: L('More power use on laptops. No effect on wired connections.', 'Mehr Verbrauch bei Laptops. Keine Wirkung bei LAN-Kabel.'),
    actions: [power('power.wifi-max', WIFI, '12bbebe6-58d6-4636-95bb-3217ef867c1a', 0)],
  },
  {
    id: 'power.sleep-never', category: 'windows', group: 'powersave', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Never sleep while plugged in', 'Am Strom nie in den Ruhezustand'),
    description: L('The PC does not go to sleep on its own, so long downloads and shader compiles finish.', 'Der PC geht nicht von selbst schlafen, damit lange Downloads und Shader-Kompilierungen fertig werden.'),
    consequences: L('Higher power use if you leave the PC running. You can still put it to sleep yourself.', 'Höherer Verbrauch, wenn der PC läuft. Manuell schlafen legen geht weiter.'),
    actions: [power('power.sleep-never', 'SUB_SLEEP', 'STANDBYIDLE', 0)],
  },
  {
    id: 'power.epp', category: 'windows', group: 'powersave', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Energy preference: performance', 'Energiepräferenz: Leistung'),
    description: L('Tells modern Intel and AMD CPUs (Speed Shift / CPPC) to favour clocks over power saving.', 'Sagt modernen Intel- und AMD-CPUs (Speed Shift / CPPC), Takt vor Stromsparen zu bevorzugen.'),
    consequences: L('Higher clocks under light load, a bit more heat. Older CPUs ignore it.', 'Höhere Takte bei leichter Last, etwas mehr Wärme. Ältere CPUs ignorieren es.'),
    actions: [power('power.epp', 'SUB_PROCESSOR', 'PERFEPP', 0)],
  },
  {
    id: 'power.perf-increase', category: 'windows', group: 'powersave', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Instant clock ramp-up', 'Sofortiges Hochtakten'),
    description: L('When load appears the CPU jumps straight to the highest performance state (Rocket policy).', 'Bei Last springt die CPU direkt in den höchsten Leistungszustand (Rocket-Richtlinie).'),
    consequences: L('A bit more power use during short bursts of load.', 'Etwas mehr Verbrauch bei kurzen Lastspitzen.'),
    actions: [power('power.perf-increase', 'SUB_PROCESSOR', 'PERFINCPOL', 2)],
  },
  {
    id: 'power.idle-demote', category: 'windows', group: 'powersave', tier: 'vip', risk: 'medium', requiresRestart: 'none',
    title: L('Shallow CPU idle states', 'Flache CPU-Leerlaufzustände'),
    description: L('Raises the idle demote threshold so cores prefer light sleep states and wake up faster.', 'Hebt die Idle-Demote-Schwelle an, damit Kerne leichte Schlafzustände bevorzugen und schneller aufwachen.'),
    consequences: L('Higher idle temperatures and power use. Not for laptops on battery.', 'Höhere Leerlauftemperaturen und mehr Verbrauch. Nicht für Laptops im Akkubetrieb.'),
    actions: [power('power.idle-demote', 'SUB_PROCESSOR', 'IDLEDEMOTE', 100)],
  },

  // ===================================================================== deeper latency
  {
    id: 'lat.mouse-queue', category: 'windows', group: 'latency', tier: 'vip', risk: 'medium', requiresRestart: 'reboot',
    title: L('Smaller mouse input buffer', 'Kleinerer Maus-Eingabepuffer'),
    description: L('Sets the mouse class driver queue to 32 entries instead of 100.', 'Setzt die Warteschlange des Maus-Klassentreibers auf 32 statt 100 Einträge.'),
    consequences: L('The measured gain is small. If your mouse skips at 4000 Hz or more, revert it.', 'Der messbare Gewinn ist klein. Wenn die Maus ab 4000 Hz springt, zurücksetzen.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Services\\mouclass\\Parameters', 'MouseDataQueueSize', 32, 'delete')],
  },
  {
    id: 'lat.kbd-queue', category: 'windows', group: 'latency', tier: 'vip', risk: 'medium', requiresRestart: 'reboot',
    title: L('Smaller keyboard input buffer', 'Kleinerer Tastatur-Eingabepuffer'),
    description: L('Sets the keyboard class driver queue to 32 entries instead of 100.', 'Setzt die Warteschlange des Tastatur-Klassentreibers auf 32 statt 100 Einträge.'),
    consequences: L('The measured gain is small. If keys are dropped during fast macros, revert it.', 'Der messbare Gewinn ist klein. Wenn bei schnellen Makros Tasten fehlen, zurücksetzen.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Services\\kbdclass\\Parameters', 'KeyboardDataQueueSize', 32, 'delete')],
  },
  {
    id: 'lat.csrss', category: 'windows', group: 'latency', tier: 'vip', risk: 'medium', requiresRestart: 'reboot',
    title: L('High priority for the input process', 'Hohe Priorität für den Eingabeprozess'),
    description: L('csrss.exe, which hands mouse and keyboard input to Windows, gets high CPU and I/O priority.', 'csrss.exe, das Maus- und Tastatureingaben an Windows weiterreicht, bekommt hohe CPU- und I/O-Priorität.'),
    consequences: L('Small effect on input timing under heavy CPU load.', 'Kleiner Effekt auf das Eingabe-Timing bei hoher CPU-Last.'),
    actions: [dw(`${IFEO}\\csrss.exe\\PerfOptions`, 'CpuPriorityClass', 4, 'delete'), dw(`${IFEO}\\csrss.exe\\PerfOptions`, 'IoPriority', 3, 'delete')],
  },
  {
    id: 'lat.dwm-priority', category: 'windows', group: 'latency', tier: 'vip', risk: 'low', requiresRestart: 'reboot',
    title: L('High priority for the desktop compositor', 'Hohe Priorität für den Desktop-Compositor'),
    description: L('dwm.exe, which draws every window and borderless game, gets high CPU priority.', 'dwm.exe, das jedes Fenster und randlose Spiele zeichnet, bekommt hohe CPU-Priorität.'),
    consequences: L('Helps borderless and windowed games under load. No effect in exclusive fullscreen.', 'Hilft randlosen und Fenster-Spielen unter Last. Keine Wirkung im exklusiven Vollbild.'),
    actions: [dw(`${IFEO}\\dwm.exe\\PerfOptions`, 'CpuPriorityClass', 3, 'delete')],
  },
  {
    id: 'lat.mouse-hover', category: 'windows', group: 'latency', tier: 'booster', risk: 'low', requiresRestart: 'signout',
    title: L('Instant hover and tooltip delay', 'Sofortige Hover- und Tooltip-Verzögerung'),
    description: L('Hover effects and tooltips appear after 10 ms instead of 400 ms.', 'Hover-Effekte und Tooltips erscheinen nach 10 ms statt 400 ms.'),
    consequences: L('The desktop feels snappier. Purely cosmetic in games.', 'Der Desktop fühlt sich direkter an. In Spielen rein optisch.'),
    actions: [{ type: 'reg', path: 'HKCU\\Control Panel\\Mouse', name: 'MouseHoverTime', valueType: 'String', value: '10', revertTo: { value: '400' } }],
  },
  {
    id: 'lat.bg-apps-priority', category: 'windows', group: 'latency', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Low priority for background helpers', 'Niedrige Priorität für Hintergrundhelfer'),
    description: L('Search indexer, compatibility telemetry and the Store installer run at low CPU and I/O priority.', 'Suchindex, Kompatibilitäts-Telemetrie und der Store-Installer laufen mit niedriger CPU- und I/O-Priorität.'),
    consequences: L('These tasks take longer to finish, but stay out of your games.', 'Diese Aufgaben dauern länger, stören Spiele aber nicht mehr.'),
    actions: ['SearchIndexer.exe', 'CompatTelRunner.exe', 'TiWorker.exe'].flatMap(exe => [
      dw(`${IFEO}\\${exe}\\PerfOptions`, 'CpuPriorityClass', 5, 'delete'), dw(`${IFEO}\\${exe}\\PerfOptions`, 'IoPriority', 0, 'delete'),
    ]),
  },

  // ===================================================================== background services
  ...([
    ['TrkWks', 'Distributed Link Tracking', 'Überwachung verteilter Verknüpfungen', 'member', 'low', 'Shortcuts to files moved on network drives are not repaired automatically.', 'Verknüpfungen zu verschobenen Dateien auf Netzlaufwerken werden nicht mehr automatisch repariert.', 'Automatic', true],
    ['AJRouter', 'AllJoyn Router', 'AllJoyn-Router', 'member', 'low', 'Old IoT devices using AllJoyn cannot talk to this PC.', 'Alte IoT-Geräte mit AllJoyn können nicht mehr mit diesem PC sprechen.', 'Manual', true],
    ['WalletService', 'Wallet Service', 'Wallet-Dienst', 'member', 'low', 'None for most users (used by the old Wallet app).', 'Für die meisten keine (wird von der alten Wallet-App genutzt).', 'Manual', true],
    ['SEMgrSvc', 'Payments and NFC', 'Zahlungen und NFC', 'member', 'low', 'NFC tap-to-pay on this PC stops working.', 'NFC-Bezahlen an diesem PC funktioniert nicht mehr.', 'Manual', false],
    ['WpcMonSvc', 'Parental Controls', 'Jugendschutz', 'member', 'low', 'Microsoft Family limits are no longer enforced on this PC.', 'Microsoft-Family-Einschränkungen werden auf diesem PC nicht mehr durchgesetzt.', 'Manual', false],
  ] as const).map(([name, en, deName, tier, risk, conEn, conDe, def, rec]): Tweak => ({
    id: `svc.${name.toLowerCase()}`, category: 'debloat', group: 'services', tier, risk, requiresRestart: 'none', recommended: rec,
    title: L(`Disable ${en}`, `${deName} deaktivieren`),
    description: L(`Sets the "${name}" service to Disabled and stops it.`, `Setzt den Dienst „${name}“ auf Deaktiviert und stoppt ihn.`),
    consequences: L(conEn, conDe),
    actions: [svc(name, 'Disabled', def)],
  })),
];

export const goalPresets: Preset[] = [
  { id: 'preset.no-powersave', category: 'windows', tier: 'member', title: L('No power saving', 'Kein Energiesparen'), description: L('USB, Wi-Fi, PCIe and CPU stay at full power while plugged in.', 'USB, WLAN, PCIe und CPU bleiben am Strom auf voller Leistung.'),
    tweakIds: ['power.usb3-link', 'power.wifi-max', 'cpu.usb-suspend', 'cpu.pcie-aspm', 'power.epp', 'power.perf-increase', 'resp.power-throttling'] },
  { id: 'preset.input-delay', category: 'windows', tier: 'vip', title: L('Lowest input delay', 'Geringste Eingabeverzögerung'), description: L('Input buffers, process priorities and timers tuned for competitive play.', 'Eingabepuffer, Prozessprioritäten und Timer für kompetitives Spielen.'),
    tweakIds: ['lat.mouse-queue', 'lat.kbd-queue', 'lat.csrss', 'lat.dwm-priority', 'gaming.mouse-accel', 'mem.timer-resolution', 'resp.priority-separation', 'cpu.core-parking'] },
];
