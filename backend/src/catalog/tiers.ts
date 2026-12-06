// Role policy, applied on top of the tier written in each catalog entry.
//   member    free: privacy, ads, Windows UI and a few safe gaming basics
//   customer  paid: every other standard tweak, BIOS tuning and the presets built from them
//   booster   customer + the tweaks marked booster
//   vip       basically everything except experimental
//   developer everything including experimental (the owner role counts as developer)
import type { Tier, Tweak, Preset, BiosTweak } from '../types';

/** Groups that stay free for members. */
const FREE_GROUPS = new Set(['privacy', 'telemetry', 'ads', 'taskbar', 'start', 'explorer', 'visuals', 'winprivacy', 'edge', 'chrome', 'brave', 'launchers']);
/** Single tweaks outside those groups that stay free. */
const FREE_IDS = new Set(['gaming.gamemode', 'gaming.dvr', 'gaming.mouse-accel', 'gpu.hags', 'discord.hwaccel', 'discord.autostart', 'upd.no-auto-restart']);
/** Developer-only (experimental). Every other developer tweak is opened to VIP. */
const EXPERIMENTAL_GROUPS = new Set(['experimental']);
const EXPERIMENTAL_IDS = new Set(['os.mitigations-sehop']);

export function tweakTier(t: Pick<Tweak, 'id' | 'group' | 'tier'>): Tier {
  if (t.tier === 'member') return FREE_GROUPS.has(t.group) || FREE_IDS.has(t.id) ? 'member' : 'customer';
  if (t.tier === 'developer') return EXPERIMENTAL_GROUPS.has(t.group) || EXPERIMENTAL_IDS.has(t.id) ? 'developer' : 'vip';
  return t.tier;
}

export const retierTweaks = <T extends Tweak>(list: T[]): T[] => list.map((t) => ({ ...t, tier: tweakTier(t) }));

/** A member preset that applies any paid tweak needs Customer. Higher presets keep their role (they apply only what the user unlocked). */
export function retierPresets<P extends Preset>(list: P[], tweaks: Tweak[]): P[] {
  const by = new Map(tweaks.map((t) => [t.id, t.tier]));
  return list.map((p) => (p.tier === 'member' && p.tweakIds.some((id) => (by.get(id) ?? 'member') !== 'member') ? { ...p, tier: 'customer' } : p));
}

/** BIOS tuning is a paid feature: member entries need Customer. */
export const retierBios = <B extends BiosTweak>(list: B[]): B[] => list.map((b) => (b.tier === 'member' ? { ...b, tier: 'customer' } : b));
