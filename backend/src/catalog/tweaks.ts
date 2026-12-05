// The Migu tweak library. Edit this file to add or change tweaks; deployed changes reach every app
// without an app update. Every tweak must be fully reversible through its actions (the app backs up
// the previous value of each registry value, service and task before changing it).
import type { Tweak, TweakGroup, Preset, RegAction, ServiceAction, TaskAction, NvidiaAction, PsAction, Localized } from '../types';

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
const task = (taskPath: string, taskName: string): TaskAction => ({ type: 'task', taskPath, taskName, enabled: false });
const nv = (settingId: number, value: number, defaultValue: number): NvidiaAction => ({ type: 'nvidia', settingId, value, defaultValue });
const ps = (admin: boolean, apply: string, revert: string, detect: string): PsAction => ({ type: 'ps', admin, apply, revert, detect });

const ADV = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced';
const CDM = 'HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager';
const DC_POL = 'HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection';
const MMCSS = 'HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile';
const DESKTOP = 'HKCU\\Control Panel\\Desktop';

export const groups: TweakGroup[] = [
  { id: 'privacy', category: 'debloat', title: L('Privacy', 'Datenschutz'), description: L('Limit what Windows collects and shares about you.', 'Begrenze, was Windows über dich sammelt und teilt.') },
  { id: 'telemetry', category: 'debloat', title: L('Telemetry', 'Telemetrie'), description: L('Diagnostic data, tracking services and scheduled data collection.', 'Diagnosedaten, Tracking-Dienste und geplante Datensammlung.') },
  { id: 'ads', category: 'debloat', title: L('Ads & suggestions', 'Werbung & Vorschläge'), description: L('Remove promoted apps, tips and ads built into Windows.', 'Entferne beworbene Apps, Tipps und Werbung in Windows.') },
  { id: 'background', category: 'debloat', title: L('Background activity', 'Hintergrundaktivität'), description: L('Stop apps from running when you are not using them.', 'Verhindere, dass Apps laufen, wenn du sie nicht nutzt.') },
  { id: 'services', category: 'debloat', title: L('Unnecessary services', 'Unnötige Dienste'), description: L('Services most gaming PCs do not need. Each can be turned back on here.', 'Dienste, die die meisten Gaming-PCs nicht brauchen. Jeder lässt sich hier wieder einschalten.') },

  { id: 'taskbar', category: 'windows', title: L('Taskbar', 'Taskleiste') },
  { id: 'start', category: 'windows', title: L('Start menu', 'Startmenü') },
  { id: 'explorer', category: 'windows', title: L('File Explorer', 'Datei-Explorer') },
  { id: 'visuals', category: 'windows', title: L('Appearance & visual effects', 'Darstellung & visuelle Effekte') },
  { id: 'responsiveness', category: 'windows', title: L('Responsiveness & power', 'Reaktionsschnelligkeit & Energie') },
  { id: 'gaming', category: 'windows', title: L('Gaming', 'Gaming') },
  { id: 'winprivacy', category: 'windows', title: L('Privacy configuration', 'Datenschutzkonfiguration') },
  { id: 'experimental', category: 'windows', title: L('Experimental', 'Experimentell'), description: L('Developer-only tweaks with real trade-offs. Read the consequences.', 'Nur für Entwickler – mit echten Nachteilen. Lies die Folgen.') },

  { id: 'wingfx', category: 'gpu', title: L('Windows graphics', 'Windows-Grafik') },
  { id: 'nvdriver', category: 'gpu', title: L('NVIDIA driver settings', 'NVIDIA-Treibereinstellungen'), description: L('Global driver profile settings, written through NVIDIA Profile Inspector.', 'Globale Treiberprofil-Einstellungen, geschrieben über NVIDIA Profile Inspector.') },
  { id: 'nvsystem', category: 'gpu', title: L('NVIDIA system', 'NVIDIA-System') },
];

export const tweaks: Tweak[] = [
  // ===================================================================== DEBLOAT · privacy
  {
    id: 'privacy.advertising-id', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable advertising ID', 'Werbe-ID deaktivieren'),
    description: L('Stops apps from using your advertising ID to show personalized ads.', 'Verhindert, dass Apps deine Werbe-ID für personalisierte Werbung nutzen.'),
    consequences: L('Ads in apps become less personalized. No functional impact.', 'Werbung in Apps wird weniger personalisiert. Keine funktionalen Auswirkungen.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo', 'Enabled', 0, 1)],
  },
  {
    id: 'privacy.tailored', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable tailored experiences', 'Maßgeschneiderte Erfahrungen deaktivieren'),
    description: L('Microsoft stops using your diagnostic data for personalized tips and recommendations.', 'Microsoft nutzt deine Diagnosedaten nicht mehr für personalisierte Tipps und Empfehlungen.'),
    consequences: L('Tips and offers are no longer personalized.', 'Tipps und Angebote werden nicht mehr personalisiert.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Privacy', 'TailoredExperiencesWithDiagnosticDataEnabled', 0, 1)],
  },
  {
    id: 'privacy.activity-history', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Disable activity history', 'Aktivitätsverlauf deaktivieren'),
    description: L('Windows stops collecting and uploading the apps, files and sites you use.', 'Windows sammelt und lädt keine Infos mehr über genutzte Apps, Dateien und Websites hoch.'),
    consequences: L('"Continue where you left off" across devices stops working.', '„Dort weitermachen, wo du aufgehört hast“ über Geräte hinweg funktioniert nicht mehr.'),
    actions: [
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'EnableActivityFeed', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'PublishUserActivities', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'UploadUserActivities', 0, 'delete'),
    ],
  },
  {
    id: 'privacy.location', category: 'debloat', group: 'privacy', tier: 'member', risk: 'medium', requiresRestart: 'none',
    title: L('Turn off location access', 'Standortzugriff ausschalten'),
    description: L('Denies location access for all apps and Windows services on this PC.', 'Verweigert allen Apps und Windows-Diensten auf diesem PC den Standortzugriff.'),
    consequences: L('Maps, weather, "Find my device" and automatic time zone stop using your location.', 'Karten, Wetter, „Mein Gerät suchen“ und die automatische Zeitzone nutzen deinen Standort nicht mehr.'),
    actions: [sz('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\location', 'Value', 'Deny', 'Allow')],
  },
  {
    id: 'privacy.speech-inking', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable inking, typing & online speech data', 'Freihand-, Eingabe- & Online-Sprachdaten deaktivieren'),
    description: L('Stops Windows from collecting your typing, handwriting and voice to "improve" recognition.', 'Windows sammelt keine Eingaben, Handschrift und Sprache mehr zur „Verbesserung“ der Erkennung.'),
    consequences: L('Online speech recognition (e.g. voice typing) and personalized suggestions stop working.', 'Online-Spracherkennung (z. B. Diktieren) und personalisierte Vorschläge funktionieren nicht mehr.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\InputPersonalization', 'RestrictImplicitInkCollection', 1, 0),
      dw('HKCU\\Software\\Microsoft\\InputPersonalization', 'RestrictImplicitTextCollection', 1, 0),
      dw('HKCU\\Software\\Microsoft\\InputPersonalization\\TrainedDataStore', 'HarvestContacts', 0, 1),
      dw('HKCU\\Software\\Microsoft\\Personalization\\Settings', 'AcceptedPrivacyPolicy', 0, 1),
      dw('HKCU\\Software\\Microsoft\\Speech_OneCore\\Settings\\OnlineSpeechPrivacy', 'HasAccepted', 0, 1),
    ],
  },
  {
    id: 'privacy.feedback', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Stop feedback requests', 'Feedback-Anfragen stoppen'),
    description: L('Windows stops asking you for feedback.', 'Windows fragt nicht mehr nach Feedback.'),
    consequences: L('None for normal use.', 'Keine für die normale Nutzung.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\Siuf\\Rules', 'NumberOfSIUFInPeriod', 0, 'delete'),
      dw(DC_POL, 'DoNotShowFeedbackNotifications', 1, 'delete'),
    ],
  },
  {
    id: 'privacy.copilot', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Turn off Windows Copilot', 'Windows Copilot ausschalten'),
    description: L('Applies the Windows policy that disables the built-in Copilot sidebar and hides its taskbar button.', 'Setzt die Windows-Richtlinie, die die integrierte Copilot-Seitenleiste deaktiviert und die Taskleistenschaltfläche ausblendet.'),
    consequences: L('The separate Copilot app from the Store is not removed; remove it under Preinstalled apps.', 'Die separate Copilot-App aus dem Store wird nicht entfernt; entferne sie unter „Vorinstallierte Apps“.'),
    actions: [
      dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\WindowsCopilot', 'TurnOffWindowsCopilot', 1, 'delete'),
      dw(ADV, 'ShowCopilotButton', 0, 1),
    ],
  },
  {
    id: 'privacy.recall', category: 'debloat', group: 'privacy', tier: 'member', risk: 'low', requiresRestart: 'signout', minBuild: 26100,
    title: L('Disable Recall snapshots', 'Recall-Schnappschüsse deaktivieren'),
    description: L('Prevents Windows Recall from saving screenshots of your activity (Copilot+ PCs).', 'Verhindert, dass Windows Recall Screenshots deiner Aktivität speichert (Copilot+-PCs).'),
    consequences: L('You cannot search your activity timeline with Recall.', 'Du kannst deinen Aktivitätsverlauf nicht mit Recall durchsuchen.'),
    actions: [dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\WindowsAI', 'DisableAIDataAnalysis', 1, 'delete')],
  },

  // ===================================================================== DEBLOAT · telemetry
  {
    id: 'telemetry.diagtrack', category: 'debloat', group: 'telemetry', tier: 'member', risk: 'low', requiresRestart: 'reboot', recommended: true,
    title: L('Minimize diagnostic data', 'Diagnosedaten minimieren'),
    description: L('Sets the telemetry policy to the lowest level your edition allows and disables the Connected User Experiences and Telemetry service.', 'Setzt die Telemetrie-Richtlinie auf die niedrigste Stufe deiner Edition und deaktiviert den Dienst „Benutzererfahrung und Telemetrie im verbundenen Modus“.'),
    consequences: L('Windows Home/Pro still sends required diagnostic data. Windows Insider builds may require full telemetry.', 'Windows Home/Pro sendet weiterhin erforderliche Diagnosedaten. Insider-Builds benötigen eventuell vollständige Telemetrie.'),
    actions: [
      dw(DC_POL, 'AllowTelemetry', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection', 'AllowTelemetry', 0, 'delete'),
      svc('DiagTrack', 'Disabled', 'Automatic'),
      svc('dmwappushservice', 'Disabled', 'Manual'),
    ],
  },
  {
    id: 'telemetry.tasks', category: 'debloat', group: 'telemetry', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable telemetry scheduled tasks', 'Telemetrie-Aufgaben deaktivieren'),
    description: L('Disables the Compatibility Appraiser, Customer Experience Improvement Program and disk diagnostic data collectors.', 'Deaktiviert Kompatibilitätsbewertung, Programm zur Verbesserung der Benutzerfreundlichkeit und Datensammler der Datenträgerdiagnose.'),
    consequences: L('Windows upgrade compatibility checks run only when you start an upgrade.', 'Kompatibilitätsprüfungen für Windows-Upgrades laufen erst, wenn du ein Upgrade startest.'),
    actions: [
      task('\\Microsoft\\Windows\\Application Experience\\', 'Microsoft Compatibility Appraiser'),
      task('\\Microsoft\\Windows\\Application Experience\\', 'ProgramDataUpdater'),
      task('\\Microsoft\\Windows\\Customer Experience Improvement Program\\', 'Consolidator'),
      task('\\Microsoft\\Windows\\Customer Experience Improvement Program\\', 'UsbCeip'),
      task('\\Microsoft\\Windows\\Autochk\\', 'Proxy'),
      task('\\Microsoft\\Windows\\DiskDiagnostic\\', 'Microsoft-Windows-DiskDiagnosticDataCollector'),
    ],
  },
  {
    id: 'telemetry.wer', category: 'debloat', group: 'telemetry', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable Windows Error Reporting', 'Windows-Fehlerberichterstattung deaktivieren'),
    description: L('Crash reports are no longer collected and sent to Microsoft.', 'Absturzberichte werden nicht mehr gesammelt und an Microsoft gesendet.'),
    consequences: L('Microsoft cannot suggest fixes for crashes on your PC.', 'Microsoft kann keine Lösungen für Abstürze auf deinem PC vorschlagen.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting', 'Disabled', 1, 'delete'), svc('WerSvc', 'Disabled', 'Manual')],
  },

  // ===================================================================== DEBLOAT · ads
  {
    id: 'ads.start-suggestions', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Remove suggestions & auto-installed apps', 'Vorschläge & automatisch installierte Apps entfernen'),
    description: L('Stops Windows from showing app suggestions and silently installing promoted apps.', 'Windows zeigt keine App-Vorschläge mehr und installiert keine beworbenen Apps im Hintergrund.'),
    consequences: L('None. Apps you install yourself are not affected.', 'Keine. Selbst installierte Apps sind nicht betroffen.'),
    actions: [
      dw(CDM, 'SilentInstalledAppsEnabled', 0, 1), dw(CDM, 'SystemPaneSuggestionsEnabled', 0, 1),
      dw(CDM, 'SubscribedContent-338388Enabled', 0, 1), dw(CDM, 'PreInstalledAppsEnabled', 0, 1),
      dw(CDM, 'OemPreInstalledAppsEnabled', 0, 1),
    ],
  },
  {
    id: 'ads.tips', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable tips, tricks & "finish setup" prompts', 'Tipps, Tricks & „Einrichtung abschließen“ deaktivieren'),
    description: L('Hides Windows tips, welcome experiences and the recurring "finish setting up your device" screen.', 'Blendet Windows-Tipps, Willkommensbildschirme und den wiederkehrenden „Gerät fertig einrichten“-Bildschirm aus.'),
    consequences: L('You no longer see feature tips after updates.', 'Nach Updates werden keine Funktionstipps mehr angezeigt.'),
    actions: [
      dw(CDM, 'SubscribedContent-338389Enabled', 0, 1), dw(CDM, 'SubscribedContent-310093Enabled', 0, 1),
      dw(CDM, 'SoftLandingEnabled', 0, 1),
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement', 'ScoobeSystemSettingEnabled', 0, 'delete'),
    ],
  },
  {
    id: 'ads.lockscreen', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Remove lock screen fun facts & ads', 'Fakten & Werbung auf dem Sperrbildschirm entfernen'),
    description: L('Removes tips, fun facts and promotions from the lock screen.', 'Entfernt Tipps, Fakten und Werbung vom Sperrbildschirm.'),
    consequences: L('Windows Spotlight pictures still work, without the overlay text.', 'Windows-Blickpunkt-Bilder funktionieren weiter, ohne Text-Overlay.'),
    actions: [dw(CDM, 'RotatingLockScreenOverlayEnabled', 0, 1), dw(CDM, 'SubscribedContent-338387Enabled', 0, 1)],
  },
  {
    id: 'ads.bing-search', category: 'debloat', group: 'ads', tier: 'member', risk: 'low', requiresRestart: 'explorer', recommended: true,
    title: L('Remove Bing web results from Start search', 'Bing-Webergebnisse aus der Startsuche entfernen'),
    description: L('Start and taskbar search only show local results, which is faster and keeps searches private.', 'Start- und Taskleistensuche zeigen nur lokale Ergebnisse – schneller und privater.'),
    consequences: L('Web results and search highlights no longer appear in Start.', 'Webergebnisse und Suchhighlights erscheinen nicht mehr im Start.'),
    actions: [dw('HKCU\\Software\\Policies\\Microsoft\\Windows\\Explorer', 'DisableSearchBoxSuggestions', 1, 'delete')],
  },
  {
    id: 'ads.consumer-features', category: 'debloat', group: 'ads', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('Block Microsoft consumer experiences', 'Microsoft-Verbrauchererlebnisse blockieren'),
    description: L('Policy that blocks promoted third-party apps (games, social apps) from being added to Start for new accounts.', 'Richtlinie, die beworbene Dritt-Apps (Spiele, Social Apps) für neue Konten blockiert.'),
    consequences: L('Fully honored on Enterprise/Education; partially on Pro/Home.', 'Vollständig wirksam bei Enterprise/Education; teilweise bei Pro/Home.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent', 'DisableWindowsConsumerFeatures', 1, 'delete')],
  },

  // ===================================================================== DEBLOAT · background
  {
    id: 'bg.global', category: 'debloat', group: 'background', tier: 'member', risk: 'medium', requiresRestart: 'none',
    title: L('Stop Store apps running in the background', 'Store-Apps im Hintergrund stoppen'),
    description: L('Store (UWP) apps can no longer run in the background when closed.', 'Store-Apps (UWP) laufen nach dem Schließen nicht mehr im Hintergrund.'),
    consequences: L('Some apps (Mail, Phone Link, Teams) stop syncing or notifying until you open them.', 'Einige Apps (Mail, Smartphone-Link, Teams) synchronisieren oder benachrichtigen erst, wenn du sie öffnest.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications', 'GlobalUserDisabled', 1, 0),
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search', 'BackgroundAppGlobalToggle', 0, 1),
    ],
  },
  {
    id: 'bg.policy', category: 'debloat', group: 'background', tier: 'booster', risk: 'medium', requiresRestart: 'reboot',
    title: L('Force-deny background apps (all users)', 'Hintergrund-Apps für alle Benutzer verbieten'),
    description: L('System policy that prevents every Store app from running in the background, for all accounts.', 'Systemrichtlinie, die allen Store-Apps auf allen Konten die Ausführung im Hintergrund verbietet.'),
    consequences: L('Background notifications from Store apps stop entirely.', 'Hintergrundbenachrichtigungen von Store-Apps hören komplett auf.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy', 'LetAppsRunInBackground', 2, 'delete')],
  },
  {
    id: 'bg.edge', category: 'debloat', group: 'background', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Stop Microsoft Edge running in the background', 'Microsoft Edge im Hintergrund stoppen'),
    description: L('Disables Edge Startup Boost and background mode, so Edge does not stay loaded when closed.', 'Deaktiviert Edge-Startverstärkung und Hintergrundmodus, damit Edge nach dem Schließen nicht geladen bleibt.'),
    consequences: L('Edge opens slightly slower the first time.', 'Edge öffnet beim ersten Mal etwas langsamer.'),
    actions: [
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge', 'StartupBoostEnabled', 0, 'delete'),
      dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge', 'BackgroundModeEnabled', 0, 'delete'),
    ],
  },

  // ===================================================================== DEBLOAT · services
  ...([
    ['Fax', 'Fax', 'Fax', 'member', 'low', 'Faxing from this PC stops working.', 'Faxen von diesem PC funktioniert nicht mehr.', 'Manual', true],
    ['RetailDemo', 'Retail Demo', 'Einzelhandelsdemo', 'member', 'low', 'None (only used for store display PCs).', 'Keine (nur für Ausstellungs-PCs).', 'Manual', true],
    ['MapsBroker', 'Downloaded Maps Manager', 'Manager für heruntergeladene Karten', 'member', 'low', 'Offline maps no longer update automatically.', 'Offline-Karten werden nicht mehr automatisch aktualisiert.', 'AutomaticDelayed', true],
    ['wisvc', 'Windows Insider Service', 'Windows-Insider-Dienst', 'member', 'low', 'You cannot join or use the Windows Insider Program.', 'Du kannst das Windows-Insider-Programm nicht nutzen.', 'Manual', true],
    ['WMPNetworkSvc', 'Windows Media Player Network Sharing', 'Netzwerkfreigabe von Windows Media Player', 'member', 'low', 'Media sharing to other devices via WMP stops.', 'Medienfreigabe über WMP an andere Geräte endet.', 'Manual', false],
    ['lfsvc', 'Geolocation Service', 'Geolocation-Dienst', 'member', 'medium', 'Location-based features and "Find my device" stop working.', 'Standortfunktionen und „Mein Gerät suchen“ funktionieren nicht mehr.', 'Manual', false],
    ['Spooler', 'Print Spooler', 'Druckwarteschlange', 'member', 'medium', 'You cannot print until it is turned back on.', 'Drucken ist erst wieder möglich, wenn der Dienst eingeschaltet wird.', 'Automatic', false],
    ['SysMain', 'SysMain (Superfetch)', 'SysMain (Superfetch)', 'booster', 'medium', 'Apps may launch slightly slower on HDDs; fewer background disk writes.', 'Apps starten auf HDDs evtl. etwas langsamer; weniger Hintergrund-Schreibzugriffe.', 'Automatic', false],
    ['WSearch', 'Windows Search indexing', 'Windows-Suchindizierung', 'booster', 'medium', 'Searching files and Outlook mail becomes much slower.', 'Die Suche nach Dateien und Outlook-Mails wird deutlich langsamer.', 'AutomaticDelayed', false],
    ['PcaSvc', 'Program Compatibility Assistant', 'Programmkompatibilitäts-Assistent', 'booster', 'low', 'Windows no longer offers compatibility fixes for old programs.', 'Windows bietet keine Kompatibilitätskorrekturen für alte Programme mehr an.', 'Automatic', false],
    ['DiagSvc', 'Diagnostic Execution Service', 'Diagnoseausführungsdienst', 'vip', 'low', 'Some built-in troubleshooters may not run.', 'Einige integrierte Problembehandlungen laufen evtl. nicht.', 'Manual', false],
  ] as const).map(([name, en, deName, tier, risk, conEn, conDe, def, rec]): Tweak => ({
    id: `svc.${name.toLowerCase()}`, category: 'debloat', group: 'services', tier, risk, requiresRestart: 'none', recommended: rec,
    title: L(`Disable ${en}`, `${deName} deaktivieren`),
    description: L(`Sets the "${name}" service to Disabled and stops it.`, `Setzt den Dienst „${name}“ auf Deaktiviert und stoppt ihn.`),
    consequences: L(conEn, conDe),
    actions: [svc(name, 'Disabled', def)],
  })),
  {
    id: 'svc.xbox', category: 'debloat', group: 'services', tier: 'booster', risk: 'medium', requiresRestart: 'none',
    title: L('Disable Xbox services', 'Xbox-Dienste deaktivieren'),
    description: L('Disables Xbox Live Auth Manager, Game Save, Networking and Accessory services.', 'Deaktiviert Xbox Live-Authentifizierung, Spielstände, Netzwerk und Zubehör-Dienste.'),
    consequences: L('Xbox app, Game Pass PC games, cloud saves and Xbox controller firmware updates stop working.', 'Xbox-App, Game-Pass-PC-Spiele, Cloud-Spielstände und Firmware-Updates für Xbox-Controller funktionieren nicht mehr.'),
    actions: [svc('XblAuthManager', 'Disabled', 'Manual'), svc('XblGameSave', 'Disabled', 'Manual'), svc('XboxNetApiSvc', 'Disabled', 'Manual'), svc('XboxGipSvc', 'Disabled', 'Manual')],
  },

  // ===================================================================== WINDOWS · taskbar
  {
    id: 'taskbar.left', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22000,
    title: L('Align taskbar to the left', 'Taskleiste links ausrichten'),
    description: L('Moves Start and the taskbar icons to the left, like Windows 10.', 'Verschiebt Start und Taskleistensymbole nach links, wie bei Windows 10.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw(ADV, 'TaskbarAl', 0, 1)],
  },
  {
    id: 'taskbar.search', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Hide the taskbar search box', 'Suchfeld der Taskleiste ausblenden'),
    description: L('Removes the search box/icon from the taskbar. Press Win and type to search.', 'Entfernt Suchfeld/-symbol aus der Taskleiste. Win drücken und tippen zum Suchen.'),
    consequences: L('Search is still available from Start.', 'Die Suche ist weiter über Start verfügbar.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search', 'SearchboxTaskbarMode', 0, 1)],
  },
  {
    id: 'taskbar.taskview', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Hide the Task View button', 'Taskansicht-Schaltfläche ausblenden'),
    description: L('Removes the Task View button. Win+Tab still works.', 'Entfernt die Taskansicht-Schaltfläche. Win+Tab funktioniert weiterhin.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw(ADV, 'ShowTaskViewButton', 0, 1)],
  },
  {
    id: 'taskbar.widgets', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Disable Widgets & news feed', 'Widgets & Newsfeed deaktivieren'),
    description: L('Policy that removes the Widgets board and its weather/news button, and stops it loading in the background.', 'Richtlinie, die das Widgets-Board samt Wetter-/News-Schaltfläche entfernt und das Laden im Hintergrund stoppt.'),
    consequences: L('The Widgets board is unavailable.', 'Das Widgets-Board ist nicht verfügbar.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh', 'AllowNewsAndInterests', 0, 'delete')],
  },
  {
    id: 'taskbar.seconds', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'explorer', minBuild: 22621,
    title: L('Show seconds in the clock', 'Sekunden in der Uhr anzeigen'),
    description: L('Shows seconds in the taskbar clock.', 'Zeigt Sekunden in der Taskleistenuhr an.'),
    consequences: L('Very slightly more CPU wake-ups.', 'Minimal mehr CPU-Aufweckvorgänge.'),
    actions: [dw(ADV, 'ShowSecondsInSystemClock', 1, 0)],
  },
  {
    id: 'taskbar.endtask', category: 'windows', group: 'taskbar', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22631,
    title: L('Add "End task" to taskbar right-click', '„Task beenden“ zum Taskleisten-Kontextmenü hinzufügen'),
    description: L('Right-click any taskbar app to force-close it without Task Manager.', 'Rechtsklick auf eine Taskleisten-App beendet sie ohne Task-Manager.'),
    consequences: L('Unsaved work in a force-closed app is lost.', 'Ungespeicherte Arbeit einer beendeten App geht verloren.'),
    actions: [dw(ADV + '\\TaskbarDeveloperSettings', 'TaskbarEndTask', 1, 0)],
  },
  {
    id: 'taskbar.combine', category: 'windows', group: 'taskbar', tier: 'booster', risk: 'low', requiresRestart: 'explorer', minBuild: 22631,
    title: L('Never combine taskbar buttons', 'Taskleistenschaltflächen nie gruppieren'),
    description: L('Shows every window as its own labeled taskbar button.', 'Zeigt jedes Fenster als eigene beschriftete Taskleistenschaltfläche.'),
    consequences: L('The taskbar fills up faster with many windows.', 'Die Taskleiste füllt sich bei vielen Fenstern schneller.'),
    actions: [dw(ADV, 'TaskbarGlomLevel', 2, 0)],
  },

  // ===================================================================== WINDOWS · start
  {
    id: 'start.morepins', category: 'windows', group: 'start', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22621,
    title: L('Start layout: more pins', 'Startlayout: mehr Pins'),
    description: L('Shows more pinned apps and fewer recommendations in Start.', 'Zeigt mehr angeheftete Apps und weniger Empfehlungen im Start.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [dw(ADV, 'Start_Layout', 1, 0)],
  },
  {
    id: 'start.iris', category: 'windows', group: 'start', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22621, recommended: true,
    title: L('Remove Start recommendations for tips & apps', 'Start-Empfehlungen für Tipps & Apps entfernen'),
    description: L('Hides promoted tips, shortcuts and new apps in the Start "Recommended" section.', 'Blendet beworbene Tipps, Verknüpfungen und neue Apps im Bereich „Empfohlen“ aus.'),
    consequences: L('None.', 'Keine.'),
    actions: [dw(ADV, 'Start_IrisRecommendations', 0, 1)],
  },

  // ===================================================================== WINDOWS · explorer
  {
    id: 'explorer.extensions', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'explorer', recommended: true,
    title: L('Show file extensions', 'Dateierweiterungen anzeigen'),
    description: L('Always show extensions like .exe or .pdf — safer, because disguised files become visible.', 'Zeigt immer Erweiterungen wie .exe oder .pdf – sicherer, weil getarnte Dateien sichtbar werden.'),
    consequences: L('Renaming a file can accidentally change its extension.', 'Beim Umbenennen kann versehentlich die Erweiterung geändert werden.'),
    actions: [dw(ADV, 'HideFileExt', 0, 1)],
  },
  {
    id: 'explorer.hidden', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Show hidden files', 'Versteckte Dateien anzeigen'),
    description: L('Shows hidden files and folders (system files stay hidden).', 'Zeigt versteckte Dateien und Ordner (Systemdateien bleiben verborgen).'),
    consequences: L('More files are visible, e.g. AppData.', 'Mehr Dateien sind sichtbar, z. B. AppData.'),
    actions: [dw(ADV, 'Hidden', 1, 2)],
  },
  {
    id: 'explorer.thispc', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Open Explorer to "This PC"', 'Explorer mit „Dieser PC“ öffnen'),
    description: L('File Explorer opens to your drives instead of Home.', 'Der Explorer öffnet deine Laufwerke statt „Start“.'),
    consequences: L('Purely a convenience change.', 'Reine Komfortänderung.'),
    actions: [dw(ADV, 'LaunchTo', 1, 'delete')],
  },
  {
    id: 'explorer.classic-menu', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'explorer', minBuild: 22000,
    title: L('Classic right-click menu', 'Klassisches Kontextmenü'),
    description: L('Restores the full Windows 10 context menu without "Show more options".', 'Stellt das vollständige Windows-10-Kontextmenü ohne „Weitere Optionen anzeigen“ wieder her.'),
    consequences: L('The compact Windows 11 menu is no longer shown.', 'Das kompakte Windows-11-Menü wird nicht mehr angezeigt.'),
    actions: [ps(false,
      "New-Item -Path 'HKCU:\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32' -Force -Value '' | Out-Null",
      "Remove-Item -Path 'HKCU:\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}' -Recurse -Force -ErrorAction SilentlyContinue",
      "Test-Path 'HKCU:\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32'")],
  },
  {
    id: 'explorer.compact', category: 'windows', group: 'explorer', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Compact view', 'Kompakte Ansicht'),
    description: L('Reduces spacing between items in File Explorer.', 'Verringert den Abstand zwischen Elementen im Explorer.'),
    consequences: L('Harder to use with touch.', 'Schwieriger mit Touch zu bedienen.'),
    actions: [dw(ADV, 'UseCompactMode', 1, 0)],
  },
  {
    id: 'explorer.gallery', category: 'windows', group: 'explorer', tier: 'booster', risk: 'low', requiresRestart: 'explorer', minBuild: 22621,
    title: L('Remove Gallery from the navigation pane', 'Galerie aus dem Navigationsbereich entfernen'),
    description: L('Hides the Gallery entry in the File Explorer sidebar.', 'Blendet den Eintrag „Galerie“ in der Explorer-Seitenleiste aus.'),
    consequences: L('Gallery is still reachable via the address bar.', 'Die Galerie ist weiter über die Adressleiste erreichbar.'),
    actions: [dw('HKCU\\Software\\Classes\\CLSID\\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}', 'System.IsPinnedToNameSpaceTree', 0, 'delete')],
  },

  // ===================================================================== WINDOWS · visuals
  {
    id: 'visual.dark', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Dark mode for Windows and apps', 'Dunkelmodus für Windows und Apps'),
    description: L('Switches Windows and apps to the dark theme.', 'Schaltet Windows und Apps auf das dunkle Design.'),
    consequences: L('Purely visual.', 'Rein optisch.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize', 'AppsUseLightTheme', 0, 1),
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize', 'SystemUsesLightTheme', 0, 1),
    ],
  },
  {
    id: 'visual.transparency', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable transparency effects', 'Transparenzeffekte deaktivieren'),
    description: L('Turns off acrylic/mica transparency, saving a little GPU work.', 'Schaltet Acryl-/Mica-Transparenz aus und spart etwas GPU-Arbeit.'),
    consequences: L('Taskbar and Start look flat.', 'Taskleiste und Start wirken flach.'),
    actions: [dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize', 'EnableTransparency', 0, 1)],
  },
  {
    id: 'visual.animations', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'signout',
    title: L('Disable window & taskbar animations', 'Fenster- & Taskleistenanimationen deaktivieren'),
    description: L('Windows open, minimize and maximize instantly.', 'Fenster öffnen, minimieren und maximieren sofort.'),
    consequences: L('Windows feels snappier but less smooth.', 'Windows wirkt direkter, aber weniger flüssig.'),
    actions: [sz(DESKTOP + '\\WindowMetrics', 'MinAnimate', '0', '1'), dw(ADV, 'TaskbarAnimations', 0, 1)],
  },
  {
    id: 'visual.menudelay', category: 'windows', group: 'visuals', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Instant menus', 'Sofortige Menüs'),
    description: L('Removes the 400 ms delay before submenus open.', 'Entfernt die 400-ms-Verzögerung vor dem Öffnen von Untermenüs.'),
    consequences: L('Submenus open as soon as you hover.', 'Untermenüs öffnen sofort beim Darüberfahren.'),
    actions: [sz(DESKTOP, 'MenuShowDelay', '0', '400')],
  },
  {
    id: 'visual.performance', category: 'windows', group: 'visuals', tier: 'booster', risk: 'low', requiresRestart: 'signout',
    title: L('Visual effects: best performance (keep smooth fonts)', 'Visuelle Effekte: beste Leistung (Schriftglättung bleibt)'),
    description: L('Equivalent to "Adjust for best performance" while keeping font smoothing and thumbnails.', 'Entspricht „Für optimale Leistung anpassen“, behält aber Schriftglättung und Miniaturansichten.'),
    consequences: L('Fades, shadows and window contents while dragging are disabled.', 'Überblendungen, Schatten und Fensterinhalte beim Ziehen sind deaktiviert.'),
    actions: [
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\VisualEffects', 'VisualFXSetting', 3, 0),
      { type: 'reg', path: DESKTOP, name: 'UserPreferencesMask', valueType: 'Binary', value: [0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00], revertTo: { value: [0x9e, 0x1e, 0x07, 0x80, 0x12, 0x00, 0x00, 0x00] } },
      sz(DESKTOP, 'DragFullWindows', '0', '1'), sz(DESKTOP, 'FontSmoothing', '2', '2'),
      dw(ADV, 'ListviewShadow', 0, 1), dw(ADV, 'ListviewAlphaSelect', 0, 1),
    ],
  },

  // ===================================================================== WINDOWS · responsiveness
  {
    id: 'resp.fast-startup', category: 'windows', group: 'responsiveness', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Fast Startup', 'Schnellstart deaktivieren'),
    description: L('Shut down performs a real shutdown, so drivers and the kernel start fresh every boot.', 'Herunterfahren fährt wirklich herunter – Treiber und Kernel starten bei jedem Boot frisch.'),
    consequences: L('Booting from shutdown can take a few seconds longer.', 'Der Start nach dem Herunterfahren kann einige Sekunden länger dauern.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power', 'HiberbootEnabled', 0, 1)],
  },
  {
    id: 'resp.hibernate', category: 'windows', group: 'responsiveness', tier: 'member', risk: 'medium', requiresRestart: 'none',
    title: L('Disable hibernation', 'Ruhezustand deaktivieren'),
    description: L('Deletes hiberfil.sys (often several GB) and turns off hibernate.', 'Löscht hiberfil.sys (oft mehrere GB) und schaltet den Ruhezustand ab.'),
    consequences: L('Hibernate and Fast Startup become unavailable. Laptops cannot hibernate on low battery.', 'Ruhezustand und Schnellstart sind nicht mehr verfügbar. Laptops können bei leerem Akku nicht in den Ruhezustand.'),
    actions: [ps(true, 'powercfg.exe /hibernate off', 'powercfg.exe /hibernate on',
      "(Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power' -Name HibernateEnabled -ErrorAction SilentlyContinue).HibernateEnabled -eq 0")],
  },
  {
    id: 'resp.power-throttling', category: 'windows', group: 'responsiveness', tier: 'member', risk: 'low', requiresRestart: 'reboot',
    title: L('Disable power throttling', 'Energiedrosselung deaktivieren'),
    description: L('Background processes are no longer forced onto efficiency mode.', 'Hintergrundprozesse werden nicht mehr in den Effizienzmodus gezwungen.'),
    consequences: L('Higher power use on laptops; shorter battery life.', 'Höherer Stromverbrauch bei Laptops; kürzere Akkulaufzeit.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling', 'PowerThrottlingOff', 1, 'delete')],
  },
  {
    id: 'resp.app-timeouts', category: 'windows', group: 'responsiveness', tier: 'booster', risk: 'low', requiresRestart: 'signout',
    title: L('Faster hung-app and shutdown timeouts', 'Schnellere Timeouts für hängende Apps & Herunterfahren'),
    description: L('Windows waits 2 s instead of 5 s before treating an app as hung or closing it at shutdown.', 'Windows wartet 2 statt 5 Sekunden, bevor eine App als hängend gilt oder beim Herunterfahren geschlossen wird.'),
    consequences: L('Apps that save slowly at shutdown may be closed before they finish.', 'Apps, die beim Herunterfahren langsam speichern, werden evtl. vorher geschlossen.'),
    actions: [sz(DESKTOP, 'HungAppTimeout', '2000', 'delete'), sz(DESKTOP, 'WaitToKillAppTimeout', '2000', 'delete')],
  },
  {
    id: 'resp.mmcss', category: 'windows', group: 'responsiveness', tier: 'member', risk: 'low', requiresRestart: 'reboot',
    title: L('Prioritize foreground multimedia (MMCSS)', 'Vordergrund-Multimedia priorisieren (MMCSS)'),
    description: L('Reserves less CPU for background tasks (10 % instead of 20 %) and removes the network throttling limit for multimedia.', 'Reserviert weniger CPU für Hintergrundaufgaben (10 % statt 20 %) und entfernt die Netzwerkdrosselung für Multimedia.'),
    consequences: L('Background tasks get slightly less CPU while games or media run.', 'Hintergrundaufgaben erhalten etwas weniger CPU, während Spiele oder Medien laufen.'),
    actions: [dw(MMCSS, 'SystemResponsiveness', 10, 20), dw(MMCSS, 'NetworkThrottlingIndex', 0xffffffff, 10)],
  },
  {
    id: 'resp.games-priority', category: 'windows', group: 'responsiveness', tier: 'booster', risk: 'low', requiresRestart: 'reboot',
    title: L('High scheduling priority for games', 'Hohe Scheduling-Priorität für Spiele'),
    description: L('Raises the MMCSS "Games" task priority so games registered with MMCSS get CPU and I/O first.', 'Erhöht die MMCSS-Priorität „Games“, damit registrierte Spiele zuerst CPU und I/O erhalten.'),
    consequences: L('Other multimedia tasks may get slightly less priority while gaming.', 'Andere Multimedia-Aufgaben erhalten beim Spielen evtl. etwas weniger Priorität.'),
    actions: [
      dw(MMCSS + '\\Tasks\\Games', 'GPU Priority', 8, 8), dw(MMCSS + '\\Tasks\\Games', 'Priority', 6, 2),
      sz(MMCSS + '\\Tasks\\Games', 'Scheduling Category', 'High', 'Medium'), sz(MMCSS + '\\Tasks\\Games', 'SFIO Priority', 'High', 'Normal'),
    ],
  },
  {
    id: 'resp.priority-separation', category: 'windows', group: 'responsiveness', tier: 'vip', risk: 'low', requiresRestart: 'none',
    title: L('Foreground CPU boost (short, variable quanta)', 'CPU-Boost für den Vordergrund (kurze, variable Quanten)'),
    description: L('Sets Win32PrioritySeparation to 0x26: short, variable time slices with a 3× boost for the active window.', 'Setzt Win32PrioritySeparation auf 0x26: kurze, variable Zeitscheiben mit 3-fachem Boost für das aktive Fenster.'),
    consequences: L('Background work (renders, compiles) runs a little slower while you use another app.', 'Hintergrundarbeit (Rendern, Kompilieren) läuft etwas langsamer, während du eine andere App nutzt.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl', 'Win32PrioritySeparation', 0x26, 2)],
  },
  {
    id: 'resp.ultimate-plan', category: 'windows', group: 'responsiveness', tier: 'booster', risk: 'medium', requiresRestart: 'none',
    title: L('Ultimate Performance power plan', 'Energiesparplan „Ultimative Leistung“'),
    description: L('Adds and activates the hidden Ultimate Performance plan, which removes power-saving latency.', 'Fügt den versteckten Plan „Ultimative Leistung“ hinzu und aktiviert ihn – ohne Energiespar-Latenzen.'),
    consequences: L('Noticeably higher idle power use and temperatures. Reverting switches back to Balanced.', 'Deutlich höherer Leerlaufverbrauch und höhere Temperaturen. Zurücksetzen wechselt auf „Ausbalanciert“.'),
    actions: [ps(true,
      "$g='77777777-7777-4777-8777-777777777777'; if (-not ((powercfg.exe /list) -match $g)) { powercfg.exe /duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61 $g | Out-Null }; powercfg.exe /setactive $g; if ($LASTEXITCODE -ne 0) { throw 'powercfg failed' }",
      "powercfg.exe /setactive 381b4222-f694-41f0-9685-ff5bb260df2e; powercfg.exe /delete 77777777-7777-4777-8777-777777777777 | Out-Null",
      "(powercfg.exe /getactivescheme) -match '77777777-7777-4777-8777-777777777777'")],
  },

  // ===================================================================== WINDOWS · gaming
  {
    id: 'gaming.gamemode', category: 'windows', group: 'gaming', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Enable Game Mode', 'Spielmodus aktivieren'),
    description: L('Windows prioritizes the game and pauses Windows Update installs and notifications while playing.', 'Windows priorisiert das Spiel und pausiert Update-Installationen und Benachrichtigungen beim Spielen.'),
    consequences: L('None for most systems.', 'Für die meisten Systeme keine.'),
    actions: [dw('HKCU\\Software\\Microsoft\\GameBar', 'AutoGameModeEnabled', 1, 0), dw('HKCU\\Software\\Microsoft\\GameBar', 'AllowAutoGameMode', 1, 0)],
  },
  {
    id: 'gaming.dvr', category: 'windows', group: 'gaming', tier: 'member', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Disable Game DVR background recording', 'Game-DVR-Hintergrundaufnahme deaktivieren'),
    description: L('Stops Xbox Game Bar from constantly recording gameplay in the background.', 'Verhindert, dass die Xbox Game Bar ständig im Hintergrund aufzeichnet.'),
    consequences: L('"Record what happened" clips are unavailable. Use ShadowPlay/OBS instead.', 'Clips mit „Aufzeichnen, was passiert ist“ sind nicht verfügbar. Nutze stattdessen ShadowPlay/OBS.'),
    actions: [
      dw('HKCU\\System\\GameConfigStore', 'GameDVR_Enabled', 0, 1),
      dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR', 'AppCaptureEnabled', 0, 1),
    ],
  },
  {
    id: 'gaming.mouse-accel', category: 'windows', group: 'gaming', tier: 'member', risk: 'low', requiresRestart: 'signout', recommended: true,
    title: L('Disable mouse acceleration', 'Mausbeschleunigung deaktivieren'),
    description: L('Turns off "Enhance pointer precision" for 1:1 raw mouse movement.', 'Schaltet „Zeigerpräzision verbessern“ aus – für 1:1-Mausbewegung.'),
    consequences: L('The cursor may feel slower on the desktop; adjust your DPI if needed.', 'Der Cursor wirkt auf dem Desktop evtl. langsamer; passe ggf. die DPI an.'),
    actions: [sz('HKCU\\Control Panel\\Mouse', 'MouseSpeed', '0', '1'), sz('HKCU\\Control Panel\\Mouse', 'MouseThreshold1', '0', '6'), sz('HKCU\\Control Panel\\Mouse', 'MouseThreshold2', '0', '10')],
  },
  {
    id: 'gaming.sticky-keys', category: 'windows', group: 'gaming', tier: 'member', risk: 'low', requiresRestart: 'signout',
    title: L('Disable the Sticky Keys shortcut', 'Einrastfunktion-Tastenkürzel deaktivieren'),
    description: L('Pressing Shift five times no longer opens the Sticky Keys prompt mid-game.', 'Fünfmal Umschalt öffnet im Spiel nicht mehr die Einrastfunktion-Abfrage.'),
    consequences: L('Sticky Keys can still be enabled in Accessibility settings.', 'Die Einrastfunktion lässt sich weiter in den Barrierefreiheitseinstellungen aktivieren.'),
    actions: [sz('HKCU\\Control Panel\\Accessibility\\StickyKeys', 'Flags', '506', '510')],
  },
  {
    id: 'gaming.fso', category: 'windows', group: 'gaming', tier: 'booster', risk: 'medium', requiresRestart: 'signout',
    title: L('Disable fullscreen optimizations globally', 'Vollbildoptimierungen global deaktivieren'),
    description: L('Games in exclusive fullscreen run in true exclusive mode instead of borderless-flip.', 'Spiele im exklusiven Vollbild laufen echt exklusiv statt als randloses Flip-Fenster.'),
    consequences: L('Alt-Tab is slower and overlays may not appear. Auto HDR may not work in some games.', 'Alt-Tab ist langsamer und Overlays erscheinen evtl. nicht. Auto-HDR funktioniert in einigen Spielen evtl. nicht.'),
    actions: [
      dw('HKCU\\System\\GameConfigStore', 'GameDVR_FSEBehaviorMode', 2, 'delete'), dw('HKCU\\System\\GameConfigStore', 'GameDVR_FSEBehavior', 2, 'delete'),
      dw('HKCU\\System\\GameConfigStore', 'GameDVR_HonorUserFSEBehaviorMode', 1, 0), dw('HKCU\\System\\GameConfigStore', 'GameDVR_DXGIHonorFSEWindowsCompatible', 1, 0),
    ],
  },

  // ===================================================================== WINDOWS · privacy configuration
  {
    id: 'winprivacy.recent-files', category: 'windows', group: 'winprivacy', tier: 'member', risk: 'low', requiresRestart: 'explorer',
    title: L('Hide recent files in Start, Explorer & jump lists', 'Zuletzt verwendete Dateien ausblenden'),
    description: L('Windows stops listing recently opened files in Start, Quick access and jump lists.', 'Windows zeigt keine zuletzt geöffneten Dateien mehr in Start, Schnellzugriff und Sprunglisten.'),
    consequences: L('You cannot reopen files from the recent lists.', 'Dateien lassen sich nicht mehr aus den Verlaufslisten öffnen.'),
    actions: [dw(ADV, 'Start_TrackDocs', 0, 1), dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer', 'ShowRecent', 0, 1), dw('HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer', 'ShowFrequent', 0, 1)],
  },
  {
    id: 'winprivacy.app-tracking', category: 'windows', group: 'winprivacy', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Stop tracking app launches', 'App-Starts nicht mehr erfassen'),
    description: L('Windows stops recording which apps you open to build "Most used" lists.', 'Windows erfasst nicht mehr, welche Apps du öffnest, um „Meistverwendet“-Listen zu erstellen.'),
    consequences: L('"Most used" apps no longer appear in Start.', '„Meistverwendete“ Apps erscheinen nicht mehr im Start.'),
    actions: [dw(ADV, 'Start_TrackProgs', 0, 1)],
  },
  {
    id: 'winprivacy.clipboard-cloud', category: 'windows', group: 'winprivacy', tier: 'member', risk: 'low', requiresRestart: 'signout',
    title: L('Block clipboard sync across devices', 'Zwischenablage-Synchronisierung blockieren'),
    description: L('Clipboard contents are never uploaded to sync with your other devices.', 'Inhalte der Zwischenablage werden nie zur Synchronisierung hochgeladen.'),
    consequences: L('Local clipboard history (Win+V) keeps working.', 'Der lokale Zwischenablageverlauf (Win+V) funktioniert weiter.'),
    actions: [dw('HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\System', 'AllowCrossDeviceClipboard', 0, 'delete')],
  },

  // ===================================================================== WINDOWS · experimental (developer)
  {
    id: 'exp.dynamic-tick', category: 'windows', group: 'experimental', tier: 'developer', risk: 'medium', requiresRestart: 'reboot', experimental: true,
    title: L('Disable dynamic tick', 'Dynamischen Tick deaktivieren'),
    description: L('Keeps the system timer ticking at a constant rate (bcdedit disabledynamictick).', 'Hält den Systemtimer auf konstanter Rate (bcdedit disabledynamictick).'),
    consequences: L('Higher idle power use. Benefit for input latency is debated and system-dependent.', 'Höherer Leerlaufverbrauch. Der Nutzen für die Eingabelatenz ist umstritten und systemabhängig.'),
    actions: [ps(true, "bcdedit.exe /set disabledynamictick yes | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'bcdedit failed' }", "bcdedit.exe /deletevalue disabledynamictick | Out-Null",
      "[bool]((bcdedit.exe /enum '{current}') -match 'disabledynamictick\\s+Yes')")],
  },
  {
    id: 'exp.spectre', category: 'windows', group: 'experimental', tier: 'developer', risk: 'high', requiresRestart: 'reboot', experimental: true,
    title: L('Disable Spectre/Meltdown mitigations', 'Spectre/Meltdown-Schutz deaktivieren'),
    description: L('Turns off CPU speculative-execution mitigations, which can regain performance on older CPUs.', 'Schaltet die CPU-Schutzmaßnahmen gegen spekulative Ausführung ab – kann auf älteren CPUs Leistung zurückbringen.'),
    consequences: L('Serious security risk: malicious code (including in a browser) may read memory of other processes. Not recommended for daily-use PCs.', 'Ernsthaftes Sicherheitsrisiko: Schadcode (auch im Browser) kann Speicher anderer Prozesse lesen. Nicht für Alltags-PCs empfohlen.'),
    actions: [
      dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management', 'FeatureSettingsOverride', 3, 'delete'),
      dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management', 'FeatureSettingsOverrideMask', 3, 'delete'),
    ],
  },

  // ===================================================================== GPU · Windows graphics
  {
    id: 'gpu.hags', category: 'gpu', group: 'wingfx', tier: 'member', risk: 'low', requiresRestart: 'reboot', recommended: true,
    title: L('Hardware-accelerated GPU scheduling', 'Hardwarebeschleunigte GPU-Planung'),
    description: L('Lets the GPU manage its own memory scheduling. Required for DLSS Frame Generation.', 'Die GPU verwaltet ihre Speicherplanung selbst. Voraussetzung für DLSS Frame Generation.'),
    consequences: L('On some older GPUs or with certain capture tools it can cause stutter — revert if so.', 'Auf manchen älteren GPUs oder mit bestimmten Aufnahmetools kann es ruckeln – dann zurücksetzen.'),
    actions: [dw('HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers', 'HwSchMode', 2, 1)],
  },
  {
    id: 'gpu.windowed-opt', category: 'gpu', group: 'wingfx', tier: 'member', risk: 'low', requiresRestart: 'none', minBuild: 22000, recommended: true,
    title: L('Optimizations for windowed games', 'Optimierungen für Spiele im Fenstermodus'),
    description: L('Upgrades older DirectX windowed/borderless games to the flip model for lower latency and VRR support.', 'Stellt ältere DirectX-Fenster-/Randlos-Spiele auf das Flip-Modell um – geringere Latenz und VRR-Unterstützung.'),
    consequences: L('Rarely, an old game shows issues; it can be excluded per app in Windows graphics settings.', 'Selten zeigt ein altes Spiel Probleme; es kann pro App in den Windows-Grafikeinstellungen ausgenommen werden.'),
    actions: [sz('HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences', 'DirectXUserGlobalSettings', 'SwapEffectUpgradeEnable=1;', 'delete')],
  },
  {
    id: 'gpu.mpo', category: 'gpu', group: 'wingfx', tier: 'booster', risk: 'medium', requiresRestart: 'reboot',
    title: L('Disable multiplane overlay (MPO)', 'Multiplane Overlay (MPO) deaktivieren'),
    description: L('NVIDIA\'s documented fix for flicker and stutter on multi-monitor or mixed-refresh setups.', 'Von NVIDIA dokumentierte Lösung gegen Flackern und Ruckeln bei Multi-Monitor- oder gemischten Bildwiederholraten.'),
    consequences: L('Slightly higher GPU power use during video playback. Only apply if you see flicker or stutter.', 'Etwas höherer GPU-Verbrauch bei Videowiedergabe. Nur anwenden, wenn du Flackern oder Ruckeln siehst.'),
    actions: [dw('HKLM\\SOFTWARE\\Microsoft\\Windows\\Dwm', 'OverlayTestMode', 5, 'delete')],
  },

  // ===================================================================== GPU · NVIDIA driver profile (NVAPI setting IDs)
  {
    id: 'nv.power-max', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Power management: prefer maximum performance', 'Energieverwaltung: maximale Leistung bevorzugen'),
    description: L('Keeps the GPU at full clocks under 3D load instead of downclocking between frames.', 'Hält die GPU unter 3D-Last auf vollem Takt, statt zwischen Frames herunterzutakten.'),
    consequences: L('Higher power use and temperatures while a 3D app is open.', 'Höherer Stromverbrauch und höhere Temperaturen, solange eine 3D-App läuft.'),
    actions: [nv(0x1057eb71, 1, 5)],
  },
  {
    id: 'nv.low-latency', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none', recommended: true,
    title: L('Low Latency Mode: On', 'Modus für niedrige Latenz: Ein'),
    description: L('Limits the render queue to 1 frame (Maximum pre-rendered frames = 1) to reduce input lag in CPU-bound games.', 'Begrenzt die Render-Warteschlange auf 1 Frame (max. vorgerenderte Frames = 1) für weniger Eingabeverzögerung in CPU-limitierten Spielen.'),
    consequences: L('Can lower average FPS slightly. Games with NVIDIA Reflex ignore this setting.', 'Kann die durchschnittlichen FPS leicht senken. Spiele mit NVIDIA Reflex ignorieren diese Einstellung.'),
    actions: [nv(0x007ba09e, 1, 0)],
  },
  {
    id: 'nv.texture-perf', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Texture filtering: high performance', 'Texturfilterung: hohe Leistung'),
    description: L('Uses the fastest texture filtering optimizations.', 'Nutzt die schnellsten Optimierungen für die Texturfilterung.'),
    consequences: L('Slightly lower texture quality at sharp angles.', 'Leicht geringere Texturqualität bei steilen Blickwinkeln.'),
    actions: [nv(0x00ce2691, 0x14, 0)],
  },
  {
    id: 'nv.shader-cache', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Shader cache size: unlimited', 'Shader-Cache-Größe: unbegrenzt'),
    description: L('Stops the driver from evicting compiled shaders, reducing shader-compile stutter in large games.', 'Der Treiber verwirft kompilierte Shader nicht mehr – weniger Shader-Ruckler in großen Spielen.'),
    consequences: L('The shader cache can grow to several GB (clean it in CleanUP).', 'Der Shader-Cache kann mehrere GB groß werden (in CleanUP bereinigen).'),
    actions: [nv(0x00ac8497, 0xffffffff, 0x4000)],
  },
  {
    id: 'nv.vsync-off', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Vertical sync: force off', 'Vertikale Synchronisierung: erzwungen aus'),
    description: L('Disables V-Sync globally for the lowest latency.', 'Deaktiviert V-Sync global für die geringste Latenz.'),
    consequences: L('Screen tearing on displays without G-SYNC/FreeSync. With G-SYNC, many prefer V-Sync On in the driver.', 'Bildrisse auf Displays ohne G-SYNC/FreeSync. Mit G-SYNC bevorzugen viele V-Sync „Ein“ im Treiber.'),
    actions: [nv(0x00a879cf, 0x08416747, 0x60925292)],
  },
  {
    id: 'nv.threaded-opt', category: 'gpu', group: 'nvdriver', tier: 'booster', risk: 'low', requiresRestart: 'none',
    title: L('Threaded optimization: On', 'Threaded-Optimierung: Ein'),
    description: L('Forces multi-threaded driver optimization for OpenGL games instead of "Auto".', 'Erzwingt Multi-Thread-Treiberoptimierung für OpenGL-Spiele statt „Automatisch“.'),
    consequences: L('A few older OpenGL games may perform worse.', 'Einige ältere OpenGL-Spiele laufen evtl. schlechter.'),
    actions: [nv(0x20c1221e, 1, 0)],
  },

  // ===================================================================== GPU · NVIDIA system
  {
    id: 'nv.telemetry', category: 'gpu', group: 'nvsystem', tier: 'member', risk: 'low', requiresRestart: 'none',
    title: L('Disable NVIDIA telemetry container', 'NVIDIA-Telemetriecontainer deaktivieren'),
    description: L('Disables the NVIDIA Telemetry Container service on drivers that still include it.', 'Deaktiviert den Dienst „NVIDIA Telemetry Container“ bei Treibern, die ihn noch enthalten.'),
    consequences: L('None for gaming. Shows "Not available" on newer drivers that no longer ship it.', 'Keine fürs Gaming. Zeigt „Nicht verfügbar“ bei neueren Treibern ohne diesen Dienst.'),
    actions: [svc('NvTelemetryContainer', 'Disabled', 'Automatic')],
  },
];

export const presets: Preset[] = [
  { id: 'preset.privacy', category: 'debloat', tier: 'member', title: L('Privacy essentials', 'Datenschutz-Grundlagen'), description: L('All recommended privacy and telemetry settings.', 'Alle empfohlenen Datenschutz- und Telemetrie-Einstellungen.'),
    tweakIds: ['privacy.advertising-id', 'privacy.tailored', 'privacy.activity-history', 'privacy.speech-inking', 'privacy.feedback', 'telemetry.diagtrack', 'telemetry.tasks', 'ads.start-suggestions', 'ads.tips', 'ads.bing-search'] },
  { id: 'preset.lean', category: 'debloat', tier: 'booster', title: L('Lean background', 'Schlanker Hintergrund'), description: L('Cuts background apps and unneeded services for gaming PCs.', 'Reduziert Hintergrund-Apps und unnötige Dienste für Gaming-PCs.'),
    tweakIds: ['bg.global', 'bg.edge', 'svc.fax', 'svc.retaildemo', 'svc.mapsbroker', 'svc.wisvc', 'svc.pcasvc', 'telemetry.wer'] },
  { id: 'preset.max-debloat', category: 'debloat', tier: 'vip', title: L('Maximum debloat', 'Maximales Debloat'), description: L('Everything in Privacy + Lean, plus policies for all users.', 'Alles aus Datenschutz + Schlank, plus Richtlinien für alle Benutzer.'),
    tweakIds: ['privacy.advertising-id', 'privacy.tailored', 'privacy.activity-history', 'privacy.speech-inking', 'privacy.feedback', 'privacy.copilot', 'telemetry.diagtrack', 'telemetry.tasks', 'telemetry.wer', 'ads.start-suggestions', 'ads.tips', 'ads.lockscreen', 'ads.bing-search', 'ads.consumer-features', 'bg.global', 'bg.policy', 'bg.edge', 'svc.fax', 'svc.retaildemo', 'svc.mapsbroker', 'svc.wisvc', 'svc.pcasvc', 'svc.diagsvc'] },
  { id: 'preset.clean-desktop', category: 'windows', tier: 'member', title: L('Clean desktop', 'Aufgeräumter Desktop'), description: L('Tidy taskbar, Start and Explorer.', 'Aufgeräumte Taskleiste, Start und Explorer.'),
    tweakIds: ['taskbar.search', 'taskbar.taskview', 'taskbar.widgets', 'start.iris', 'explorer.extensions', 'explorer.thispc'] },
  { id: 'preset.gaming', category: 'windows', tier: 'member', title: L('Gaming basics', 'Gaming-Grundlagen'), description: L('Game Mode, no background recording, raw mouse input.', 'Spielmodus, keine Hintergrundaufnahme, direkte Mauseingabe.'),
    tweakIds: ['gaming.gamemode', 'gaming.dvr', 'gaming.mouse-accel', 'gaming.sticky-keys', 'visual.menudelay', 'resp.fast-startup'] },
  { id: 'preset.competitive', category: 'windows', tier: 'vip', title: L('Competitive', 'Kompetitiv'), description: L('Responsiveness and scheduling tuned for competitive play.', 'Reaktionsschnelligkeit und Scheduling für kompetitives Spielen.'),
    tweakIds: ['gaming.gamemode', 'gaming.dvr', 'gaming.mouse-accel', 'resp.power-throttling', 'resp.mmcss', 'resp.games-priority', 'resp.priority-separation', 'resp.ultimate-plan'] },
  { id: 'preset.nv-esports', category: 'gpu', tier: 'vip', title: L('NVIDIA esports', 'NVIDIA E-Sport'), description: L('Lowest-latency NVIDIA driver profile plus Windows graphics settings.', 'NVIDIA-Treiberprofil mit niedrigster Latenz plus Windows-Grafikeinstellungen.'),
    tweakIds: ['gpu.hags', 'gpu.windowed-opt', 'nv.power-max', 'nv.low-latency', 'nv.texture-perf', 'nv.shader-cache'] },
  { id: 'preset.nv-balanced', category: 'gpu', tier: 'booster', title: L('NVIDIA balanced', 'NVIDIA ausgewogen'), description: L('Smooth performance without extreme settings.', 'Flüssige Leistung ohne extreme Einstellungen.'),
    tweakIds: ['gpu.hags', 'gpu.windowed-opt', 'nv.power-max'] },
];
