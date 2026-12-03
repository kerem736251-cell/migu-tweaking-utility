import type { BiosTweak, DriverEntry, Announcement, ChangelogEntry, Catalog, Localized } from '../types';
const L = (en: string, de: string): Localized => ({ en, de });

// BIOS optimizations, matched against SCEWIN "Setup Question" names (AMI Aptio). Names differ by vendor,
// so patterns cover the common ASUS / MSI / Gigabyte / ASRock spellings. Unmatched tweaks show "Not available".
export const bios: BiosTweak[] = [
  { id: 'bios.rebar', tier: 'vip', recommended: true, questionPattern: '^(Re-?Size BAR Support|Resizable BAR|Re-Size BAR)$', targetOptionPattern: '^(Enabled|Auto)$',
    title: L('Enable Resizable BAR', 'Resizable BAR aktivieren'),
    description: L('Lets the CPU access all GPU memory at once. Improves FPS in many modern games on RTX 30/40/50 GPUs.', 'Die CPU kann auf den gesamten GPU-Speicher zugreifen. Mehr FPS in vielen modernen Spielen mit RTX 30/40/50.'),
    consequences: L('Requires UEFI boot (CSM off) and Above 4G Decoding. A few older games run slightly slower.', 'Erfordert UEFI-Boot (CSM aus) und Above 4G Decoding. Einige ältere Spiele laufen etwas langsamer.') },
  { id: 'bios.above4g', tier: 'vip', recommended: true, questionPattern: '^Above 4G (Decoding|memory/Crypto Currency mining)$', targetOptionPattern: '^Enabled$',
    title: L('Enable Above 4G Decoding', 'Above 4G Decoding aktivieren'),
    description: L('Allows 64-bit PCIe address space. Required for Resizable BAR.', 'Erlaubt 64-Bit-PCIe-Adressraum. Voraussetzung für Resizable BAR.'),
    consequences: L('Only works with UEFI boot.', 'Funktioniert nur mit UEFI-Boot.') },
  { id: 'bios.xmp', tier: 'vip', recommended: true, questionPattern: '^(Ai Overclock Tuner|Extreme Memory Profile\\(X\\.M\\.P\\)|Extreme Memory Profile \\(X\\.M\\.P\\.\\)|XMP|DRAM Profile Setting|Memory Profile|EXPO)$', targetOptionPattern: '^(XMP ?I?|XMP Profile ?1|Profile ?1|EXPO ?I?|Enabled|DOCP)$',
    title: L('Enable XMP / EXPO memory profile', 'XMP/EXPO-Speicherprofil aktivieren'),
    description: L('Runs your RAM at its rated speed instead of the slow JEDEC default.', 'Betreibt deinen RAM mit seiner Nenngeschwindigkeit statt mit dem langsamen JEDEC-Standard.'),
    consequences: L('Rarely unstable on weak memory controllers. If the PC does not boot, clear CMOS.', 'Selten instabil bei schwachen Speichercontrollern. Startet der PC nicht, CMOS zurücksetzen.') },
  { id: 'bios.cstates', tier: 'vip', questionPattern: '^(Global C-state Control|CPU C-states|C-States|C State Support|Intel\\(R\\) C-State|Package C State Limit)$', targetOptionPattern: '^(Disabled|C0/C1)$',
    title: L('Disable CPU C-states', 'CPU-C-States deaktivieren'),
    description: L('Keeps cores out of deep sleep states, reducing wake-up latency.', 'Hält Kerne aus tiefen Schlafzuständen fern und verringert die Aufwachlatenz.'),
    consequences: L('Noticeably higher idle power use and temperatures; may lower boost clocks on some CPUs.', 'Deutlich höherer Leerlaufverbrauch und höhere Temperaturen; kann auf manchen CPUs den Boost senken.') },
  { id: 'bios.spread-spectrum', tier: 'vip', questionPattern: '^(CPU Spread Spectrum|Spread Spectrum|BCLK Spread Spectrum|PCIe Spread Spectrum)$', targetOptionPattern: '^Disabled$',
    title: L('Disable spread spectrum', 'Spread Spectrum deaktivieren'),
    description: L('Keeps the base clock exactly constant instead of modulating it to reduce EMI.', 'Hält den Basistakt exakt konstant, statt ihn zur EMV-Reduzierung zu modulieren.'),
    consequences: L('Slightly higher electromagnetic emissions. No downside for most users.', 'Etwas höhere elektromagnetische Abstrahlung. Für die meisten ohne Nachteil.') },
  { id: 'bios.aspm', tier: 'vip', questionPattern: '^(Native ASPM|ASPM|PCI Express Native Power Management|PEG - ASPM|PCH PCIe ASPM)$', targetOptionPattern: '^Disabled$',
    title: L('Disable PCIe link power saving (ASPM)', 'PCIe-Energiesparen (ASPM) deaktivieren'),
    description: L('PCIe devices stay in full-power link state, avoiding wake-up latency.', 'PCIe-Geräte bleiben im vollen Energiezustand und vermeiden Aufwachlatenzen.'),
    consequences: L('Slightly higher idle power use.', 'Etwas höherer Leerlaufverbrauch.') },
  { id: 'bios.sata-lpm', tier: 'vip', questionPattern: '^(Aggressive LPM Support|SATA Aggressive Link Power Management)$', targetOptionPattern: '^Disabled$',
    title: L('Disable SATA link power management', 'SATA-Link-Energieverwaltung deaktivieren'),
    description: L('SATA drives stay ready instead of entering low-power link states.', 'SATA-Laufwerke bleiben bereit, statt in Energiespar-Zustände zu wechseln.'),
    consequences: L('Slightly higher idle power use.', 'Etwas höherer Leerlaufverbrauch.') },
  { id: 'bios.hpet', tier: 'developer', questionPattern: '^(High Precision Timer|HPET|High Precision Event Timer)$', targetOptionPattern: '^Disabled$',
    title: L('Disable HPET (experimental)', 'HPET deaktivieren (experimentell)'),
    description: L('Disables the High Precision Event Timer in firmware. Effects are system-dependent.', 'Deaktiviert den High Precision Event Timer in der Firmware. Auswirkungen sind systemabhängig.'),
    consequences: L('Some software (audio, older games, anti-cheat) may misbehave. Benchmark before and after.', 'Manche Software (Audio, ältere Spiele, Anti-Cheat) kann sich falsch verhalten. Vorher und nachher testen.') },
];

// Appx package names with friendly names. "recommended" = safe for most users to remove.
export const knownApps: Catalog['knownApps'] = [
  ['Microsoft.BingNews', 'Microsoft News', 'Microsoft News', true], ['Microsoft.BingWeather', 'Weather', 'Wetter', true],
  ['Microsoft.BingSearch', 'Bing Search', 'Bing-Suche', true], ['Microsoft.GetHelp', 'Get Help', 'Hilfe anfordern', true],
  ['Microsoft.Getstarted', 'Tips', 'Tipps', true], ['Microsoft.MicrosoftSolitaireCollection', 'Solitaire Collection', 'Solitaire Collection', true],
  ['Microsoft.MicrosoftOfficeHub', 'Microsoft 365 (Office) hub', 'Microsoft 365 (Office)-Hub', true], ['Microsoft.People', 'People', 'Kontakte', true],
  ['Microsoft.PowerAutomateDesktop', 'Power Automate', 'Power Automate', true], ['Microsoft.Todos', 'Microsoft To Do', 'Microsoft To Do', true],
  ['Microsoft.WindowsFeedbackHub', 'Feedback Hub', 'Feedback-Hub', true], ['Microsoft.WindowsMaps', 'Maps', 'Karten', true],
  ['Microsoft.ZuneVideo', 'Movies & TV', 'Filme & TV', true], ['Clipchamp.Clipchamp', 'Clipchamp', 'Clipchamp', true],
  ['Microsoft.549981C3F5F10', 'Cortana', 'Cortana', true], ['Microsoft.SkypeApp', 'Skype', 'Skype', true],
  ['MicrosoftTeams', 'Microsoft Teams (personal)', 'Microsoft Teams (privat)', true], ['MSTeams', 'Microsoft Teams', 'Microsoft Teams', false],
  ['Microsoft.OutlookForWindows', 'Outlook (new)', 'Outlook (neu)', false], ['Microsoft.Windows.DevHome', 'Dev Home', 'Dev Home', true],
  ['Microsoft.Copilot', 'Copilot', 'Copilot', true], ['Microsoft.MicrosoftJournal', 'Journal', 'Journal', true],
  ['Microsoft.YourPhone', 'Phone Link', 'Smartphone-Link', false], ['Microsoft.WindowsAlarms', 'Clock', 'Uhr', false],
  ['Microsoft.WindowsSoundRecorder', 'Sound Recorder', 'Audiorekorder', false], ['Microsoft.ZuneMusic', 'Media Player', 'Medienwiedergabe', false],
  ['Microsoft.MicrosoftStickyNotes', 'Sticky Notes', 'Kurznotizen', false], ['Microsoft.WindowsCamera', 'Camera', 'Kamera', false],
  ['MicrosoftCorporationII.QuickAssist', 'Quick Assist', 'Remotehilfe', false], ['Microsoft.GamingApp', 'Xbox', 'Xbox', false],
  ['Microsoft.XboxGamingOverlay', 'Xbox Game Bar', 'Xbox Game Bar', false], ['Microsoft.Xbox.TCUI', 'Xbox TCUI', 'Xbox TCUI', false],
  ['Microsoft.XboxSpeechToTextOverlay', 'Xbox speech-to-text', 'Xbox-Sprache-zu-Text', true], ['Microsoft.XboxIdentityProvider', 'Xbox Identity Provider', 'Xbox-Identitätsanbieter', false],
  ['Microsoft.MixedReality.Portal', 'Mixed Reality Portal', 'Mixed Reality-Portal', true], ['Microsoft.Microsoft3DViewer', '3D Viewer', '3D-Viewer', true],
  ['SpotifyAB.SpotifyMusic', 'Spotify', 'Spotify', false], ['Disney.37853FC22B2CE', 'Disney+', 'Disney+', true],
  ['king.com.CandyCrushSaga', 'Candy Crush Saga', 'Candy Crush Saga', true], ['king.com.CandyCrushSodaSaga', 'Candy Crush Soda Saga', 'Candy Crush Soda Saga', true],
  ['Facebook.Facebook', 'Facebook', 'Facebook', true], ['BytedancePte.Ltd.TikTok', 'TikTok', 'TikTok', true],
  ['AmazonVideo.PrimeVideo', 'Prime Video', 'Prime Video', true], ['Microsoft.windowscommunicationsapps', 'Mail and Calendar', 'Mail und Kalender', false],
].map(([id, en, de, recommended]) => ({ id: id as string, name: L(en as string, de as string), recommended: recommended as boolean }));

// Official NVIDIA drivers, downloaded directly from NVIDIA's servers. The app verifies the Authenticode
// signature (signer must be NVIDIA Corporation) and, when set, the SHA-256 hash below. Add entries as
// NVIDIA publishes them; set "kind: 'custom'" only for packages you are licensed to distribute.
const nvUrl = (v: string) => `https://us.download.nvidia.com/Windows/${v}/${v}-desktop-win10-win11-64bit-international-dch-whql.exe`;
export const drivers: DriverEntry[] = [
  { id: 'nv-gr-566.36', name: 'NVIDIA Game Ready Driver', version: '566.36', releaseDate: '2024-12-05', kind: 'official', tier: 'member',
    supportedGpus: 'GeForce RTX 40/30/20, GTX 16 series (desktop)', supportedWindows: 'Windows 10 / 11 64-bit', url: nvUrl('566.36'), signer: 'NVIDIA Corporation',
    description: L('Widely used stable Game Ready driver from late 2024.', 'Weit verbreiteter, stabiler Game-Ready-Treiber von Ende 2024.'),
    changelog: L('See NVIDIA release notes for 566.36: Game Ready support for Indiana Jones and the Great Circle; bug fixes.', 'Siehe NVIDIA-Versionshinweise zu 566.36: Game-Ready-Unterstützung für Indiana Jones und der Große Kreis; Fehlerbehebungen.') },
  { id: 'nv-gr-572.16', name: 'NVIDIA Game Ready Driver', version: '572.16', releaseDate: '2025-01-30', kind: 'official', tier: 'member',
    supportedGpus: 'GeForce RTX 50/40/30/20, GTX 16 series (desktop)', supportedWindows: 'Windows 10 / 11 64-bit', url: nvUrl('572.16'), signer: 'NVIDIA Corporation',
    description: L('First driver with GeForce RTX 50 series and DLSS 4 support.', 'Erster Treiber mit Unterstützung für GeForce RTX 50 und DLSS 4.'),
    changelog: L('See NVIDIA release notes for 572.16: RTX 5090/5080 support, DLSS 4 Multi Frame Generation; bug fixes.', 'Siehe NVIDIA-Versionshinweise zu 572.16: Unterstützung für RTX 5090/5080, DLSS 4 Multi Frame Generation; Fehlerbehebungen.') },
];

export const announcements: Announcement[] = [
  { id: 'launch', date: '2026-12-03', kind: 'announcement', title: L('Migu Tweaking Utility is here', 'Migu Tweaking Utility ist da'),
    body: L('Welcome to the official Migu Tweaking Utility. Join the Discord for support and new releases.', 'Willkommen beim offiziellen Migu Tweaking Utility. Tritt dem Discord bei für Support und neue Versionen.') },
];

export const changelog: ChangelogEntry[] = [
  { version: '1.0.0', date: '2026-12-03', notes: L('First release: Debloat, Windows/UI, GPU, CleanUP, BIOS (SCEWIN), logs, Discord sign-in and automatic updates.', 'Erste Version: Debloat, Windows/UI, GPU, CleanUP, BIOS (SCEWIN), Protokoll, Discord-Anmeldung und automatische Updates.') },
];

// Latest desktop app build. Upload the installer (e.g. to a public Cloudflare R2 bucket or a public GitHub
// release), then set version, url and sha256 here and deploy. The app verifies the SHA-256 and the
// Authenticode signature (when code-signed) before running it.
export const appRelease: { version: string; url: string | null; sha256: string | null; releaseDate: string; notes: Localized } = {
  version: '1.0.0', url: null, sha256: null, releaseDate: '2026-12-03',
  notes: L('First release.', 'Erste Version.'),
};
