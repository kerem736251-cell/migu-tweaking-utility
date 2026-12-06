// Types shared by the Electron main process and the React renderer.

export type Lang = 'en' | 'de';
export type Localized = { en: string; de: string };

/** Membership tiers, ordered from lowest to highest access. */
export const TIERS = ['member', 'customer', 'booster', 'vip', 'developer'] as const;
export type Tier = (typeof TIERS)[number];
export const tierRank = (t: Tier) => TIERS.indexOf(t);
export const hasTier = (user: Tier | undefined, required: Tier) => !!user && tierRank(user) >= tierRank(required);

// ---------------------------------------------------------------- Tweak catalog

export type RegValueType = 'DWord' | 'QWord' | 'String' | 'ExpandString' | 'MultiString' | 'Binary';

export type RegAction = {
  type: 'reg';
  /** Full path with hive, e.g. HKEY_CURRENT_USER\Software\... (HKCU/HKLM short forms are accepted). */
  path: string;
  name: string;
  valueType: RegValueType;
  value?: string | number | number[] | string[];
  /** When true, applying the tweak deletes the value instead of writing it. */
  delete?: boolean;
  /** Fallback state used for revert when no backup exists (e.g. applied outside the app). */
  revertTo?: { delete: true } | { value: string | number | number[] | string[] };
};

export type ServiceAction = {
  type: 'service';
  name: string;
  startup: 'Disabled' | 'Manual' | 'Automatic' | 'AutomaticDelayed';
  stop?: boolean;
  revertTo?: 'Disabled' | 'Manual' | 'Automatic' | 'AutomaticDelayed';
};

export type TaskAction = {
  type: 'task';
  taskPath: string; // e.g. \Microsoft\Windows\Application Experience\
  taskName: string;
  enabled: boolean;
};

/** Custom PowerShell. Only ever delivered inside the signed catalog. */
export type PsAction = {
  type: 'ps';
  admin: boolean;
  apply: string;
  revert: string;
  /** Script that outputs $true when the tweak is applied. */
  detect: string;
};

/** NVIDIA driver profile (DRS) setting on the global Base Profile, applied through NVIDIA Profile Inspector. */
export type NvidiaAction = {
  type: 'nvidia';
  settingId: number;
  value: number;
  /** Driver default, used to revert when the setting was not customized before. */
  defaultValue: number;
};

export type TweakAction = RegAction | ServiceAction | TaskAction | PsAction | NvidiaAction;

export type TweakCategory = 'debloat' | 'windows' | 'gpu' | 'network' | 'apps';

export type Tweak = {
  id: string;
  category: TweakCategory;
  group: string; // group id within the category
  tier: Tier;
  title: Localized;
  description: Localized;
  consequences: Localized;
  risk: 'low' | 'medium' | 'high';
  requiresRestart: 'none' | 'explorer' | 'signout' | 'reboot';
  recommended?: boolean;
  experimental?: boolean;
  /** Minimum Windows build. */
  minBuild?: number;
  /** Only present when the user's tier unlocks this tweak (enforced by the server). */
  actions?: TweakAction[];
};

export type TweakGroup = { id: string; category: TweakCategory; title: Localized; description?: Localized };

export type Preset = {
  id: string;
  category: TweakCategory;
  tier: Tier;
  title: Localized;
  description: Localized;
  tweakIds: string[];
};

export type BiosTweak = {
  id: string;
  /** BIOS page section (see biosGroups). */
  group?: string;
  tier: Tier;
  title: Localized;
  description: Localized;
  consequences: Localized;
  /** Case-insensitive regex tested against SCEWIN "Setup Question" names. */
  questionPattern: string;
  /** Case-insensitive regex for the option label to select. */
  targetOptionPattern: string;
  recommended?: boolean;
};

export type DriverEntry = {
  id: string;
  name: string;
  version: string; // e.g. 566.36
  releaseDate: string; // ISO date
  kind: 'official' | 'custom';
  tier: Tier;
  supportedGpus: string;
  supportedWindows: string;
  description: Localized;
  changelog: Localized;
  url: string;
  sizeBytes?: number;
  sha256?: string;
  /** Required Authenticode signer subject substring, e.g. "NVIDIA Corporation". */
  signer: string;
};

export type Announcement = {
  id: string;
  date: string;
  kind: 'announcement' | 'update' | 'feature' | 'dev';
  title: Localized;
  body: Localized;
};

export type ChangelogEntry = { version: string; date: string; notes: Localized };

export type FeatureGates = {
  bios: Tier;
  biosRawEditor: Tier;
  driverLibrary: Tier;
  devTools: Tier;
};

export type Catalog = {
  version: string;
  issuedAt: number;
  userId: string;
  tier: Tier;
  features: FeatureGates;
  groups: TweakGroup[];
  tweaks: Tweak[];
  presets: Preset[];
  bios: BiosTweak[];
  biosGroups: { id: string; title: Localized }[];
  knownApps: { id: string; name: Localized; recommended: boolean; note?: Localized }[];
  tools: { npi?: { url?: string; sha256?: string; releasesApi: string } };
};

export type Content = {
  announcements: Announcement[];
  changelog: ChangelogEntry[];
};

// ---------------------------------------------------------------- Session

export type DiscordUser = { id: string; username: string; globalName: string | null; avatarUrl: string | null };

export type Session = {
  user: DiscordUser;
  isMember: boolean;
  tier: Tier;
  roles: string[];
  verifiedAt: number;
};

export type AuthState =
  | { status: 'signed_out' }
  | { status: 'pending' }
  | { status: 'not_member'; user: DiscordUser; invite: string }
  | { status: 'error'; code: string; message?: string }
  | { status: 'signed_in'; session: Session };

// ---------------------------------------------------------------- Runtime results

export type TweakStatus = 'applied' | 'not_applied' | 'partial' | 'unavailable' | 'locked' | 'unknown';

export type OpResult = { id: string; ok: boolean; error?: string; restart?: Tweak['requiresRestart'] };

export type SystemInfo = {
  cpu: { name: string; cores: number; threads: number; maxClockMhz: number };
  gpus: { name: string; vendor: 'nvidia' | 'amd' | 'intel' | 'other'; driverVersion: string; vramBytes: number; nvidiaDriver?: string }[];
  ram: { totalBytes: number; speedMhz: number; modules: number };
  os: { caption: string; displayVersion: string; build: number; ubr: number; arch: string };
  board: { manufacturer: string; product: string; biosVendor: string; biosVersion: string };
  drives: { name: string; totalBytes: number; freeBytes: number }[];
  isAdmin: boolean;
};

export type LogLevel = 'info' | 'success' | 'warning' | 'error';
export type LogType =
  | 'tweak_apply' | 'tweak_revert' | 'cleanup' | 'driver_download' | 'driver_install'
  | 'update' | 'auth' | 'bios' | 'gpu' | 'apps' | 'system' | 'error';

export type LogEntry = {
  id: string;
  ts: number;
  level: LogLevel;
  type: LogType;
  /** English text (also used for export). */
  message: string;
  /** Optional translation key + params for the UI. */
  key?: string;
  params?: Record<string, string | number>;
  details?: string;
};

export type Settings = {
  language: Lang;
  animations: boolean;
  confirmActions: boolean;
  createRestorePoint: boolean;
  notifications: { inApp: boolean; native: boolean };
  startup: { launchAtLogin: boolean; startMinimized: boolean };
  updates: { autoCheck: boolean; autoDownload: boolean };
  privacy: { rememberSession: boolean; keepLogsDays: number };
};

export type CleanupCategoryId =
  | 'userTemp' | 'winTemp' | 'wuCache' | 'dxShader' | 'nvShader' | 'amdShader' | 'thumbCache'
  | 'crashDumps' | 'winLogs' | 'browserCache' | 'recycleBin' | 'doCache';

export type CleanupScan = {
  id: CleanupCategoryId;
  bytes: number;
  files: number;
  preview: { path: string; bytes: number }[];
  admin: boolean;
  partial: boolean;
  roots: string[];
};

export type UpdateState =
  | { status: 'idle' | 'checking' | 'not_available' }
  | { status: 'available'; version: string; notes?: string }
  | { status: 'downloading'; version: string; percent: number }
  | { status: 'downloaded'; version: string }
  | { status: 'error'; message: string };
