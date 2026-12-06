// Live NVIDIA driver list from NVIDIA's public driver lookup (the one nvidia.com/drivers uses).
// Game Ready DCH drivers are one package for all desktop GeForce cards, so one product query covers them.
// The result is cached in KV; the app still checks NVIDIA's Authenticode signature on every download.
import type { DriverEntry, Localized } from './types';

const LOOKUP = 'https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php'
  + '?func=DriverManualLookup&psid=127&pfid=1066&osID=57&languageCode=1033&isWHQL=1&dch=1&upCRD=0&sort1=0&numberOfResults=25';
const CACHE_KEY = 'nv:drivers:v1';
const TTL = 6 * 3600;
const L = (en: string, de: string): Localized => ({ en, de });
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "Tue Dec 01, 2026" -> "2026-12-01" */
function isoDate(s: string): string {
  const m = /([A-Z][a-z]{2}) (\d{1,2}), (\d{4})/.exec(s);
  if (!m) return '';
  return `${m[3]}-${String(MONTHS.indexOf(m[1]) + 1).padStart(2, '0')}-${m[2].padStart(2, '0')}`;
}

/** "1.04 GB" / "990.85 MB" -> bytes */
function bytes(s: string): number | undefined {
  const m = /([\d.]+)\s*(GB|MB)/i.exec(s);
  return m ? Math.round(parseFloat(m[1]) * (m[2].toUpperCase() === 'GB' ? 1024 ** 3 : 1024 ** 2)) : undefined;
}

function plain(encoded: string): string {
  let s = encoded;
  try { s = decodeURIComponent(encoded); } catch { /* keep raw */ }
  s = s.replace(/<br\s*\/?>/gi, '\n').replace(/<\/(p|li|div)>/gi, '\n').replace(/<[^>]+>/g, '')
    .replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&').replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&lt;/g, '<').replace(/&gt;/g, '>');
  s = s.split('\n').map((l) => l.trim()).filter(Boolean).join('\n');
  return s.length > 700 ? s.slice(0, 700).replace(/\s+\S*$/, '') + ' …' : s;
}

async function fetchLive(): Promise<DriverEntry[]> {
  const r = await fetch(LOOKUP, { headers: { 'User-Agent': 'MiguTweakingUtility' }, cf: { cacheTtl: 3600 } } as RequestInit);
  if (!r.ok) throw new Error(`NVIDIA lookup ${r.status}`);
  const j: any = await r.json();
  const out: DriverEntry[] = [];
  for (const x of j?.IDS ?? []) {
    const d = x?.downloadInfo;
    const v = String(d?.Version ?? '');
    const url = String(d?.DownloadURL ?? '');
    // Only official NVIDIA download host, only the desktop DCH WHQL package.
    if (!/^\d{3}\.\d{2}$/.test(v) || !/^https:\/\/us\.download\.nvidia\.com\/Windows\/[\d.]+\/[\w.-]+\.exe$/.test(url)) continue;
    const notes = plain(String(d?.ReleaseNotes ?? ''));
    out.push({
      id: `nv-gr-${v}`, name: 'NVIDIA Game Ready Driver', version: v, releaseDate: isoDate(String(d?.ReleaseDateTime ?? '')), kind: 'official', tier: 'member',
      supportedGpus: 'GeForce RTX 50/40/30/20, GTX 16 series (desktop)', supportedWindows: 'Windows 10 / 11 64-bit', url, signer: 'NVIDIA Corporation',
      sizeBytes: bytes(String(d?.DownloadURLFileSize ?? '')),
      description: L(`Official Game Ready driver ${v}. Installed as a clean install without NVIDIA App, telemetry and extras.`,
        `Offizieller Game-Ready-Treiber ${v}. Wird als Clean Install ohne NVIDIA App, Telemetrie und Extras installiert.`),
      changelog: L(notes || `See NVIDIA release notes for ${v}.`, notes || `Siehe NVIDIA-Versionshinweise zu ${v}.`),
    });
  }
  return out;
}

/** Live list (cached), merged with the static entries; newest first. Falls back to the static list if NVIDIA is unreachable. */
export async function nvidiaDrivers(kv: KVNamespace, fallback: DriverEntry[]): Promise<DriverEntry[]> {
  let live: DriverEntry[] | null = null;
  try { live = await kv.get<DriverEntry[]>(CACHE_KEY, 'json'); } catch { /* ignore */ }
  if (!live) {
    try {
      live = await fetchLive();
      if (live.length) await kv.put(CACHE_KEY, JSON.stringify(live), { expirationTtl: TTL });
    } catch { live = []; }
  }
  const seen = new Set(live.map((d) => d.version));
  return [...live, ...fallback.filter((d) => !seen.has(d.version))].sort((a, b) => b.releaseDate.localeCompare(a.releaseDate));
}
