// Migu backend (Cloudflare Worker). Handles Discord sign-in, verifies guild membership and roles with the
// Discord API on every request, and serves the tweak library signed with Ed25519. Locked tweaks are sent
// without their actions, so a client cannot apply what the user's role does not include.
import { groups as baseGroups, tweaks as baseTweaks, presets as basePresets } from './catalog/tweaks';
import { extraGroups, extraTweaks, extraPresets } from './catalog/tweaks-extra';
import { netAppGroups, netAppTweaks, netAppPresets } from './catalog/tweaks-net-apps';
import { goalGroups, goalTweaks, goalPresets } from './catalog/tweaks-goals';
import { fpsTweaks, fpsPresets } from './catalog/tweaks-fps';
import { retierTweaks, retierPresets, retierBios } from './catalog/tiers';

const groups = [...baseGroups, ...extraGroups, ...netAppGroups, ...goalGroups];
const tweaks = retierTweaks([...baseTweaks, ...extraTweaks, ...netAppTweaks, ...goalTweaks, ...fpsTweaks]);
const presets = retierPresets([...basePresets, ...extraPresets, ...netAppPresets, ...goalPresets, ...fpsPresets], tweaks);
import { knownApps, drivers, announcements, changelog, appRelease } from './catalog/other';
import { bios as baseBios, biosGroups } from './catalog/bios';
import { nvidiaDrivers } from './nvidia';
import type { Catalog, Tier, FeatureGates, DiscordUser } from './types';
import { TIERS } from './types';
const bios = retierBios(baseBios);

export interface Env {
  SESSIONS: KVNamespace;
  DISCORD_CLIENT_ID: string;
  DISCORD_CLIENT_SECRET: string;
  DISCORD_BOT_TOKEN: string;
  GUILD_ID: string;
  ROLE_OWNER?: string;
  ROLE_DEVELOPER: string;
  ROLE_VIP: string;
  ROLE_CUSTOMER: string;
  ROLE_BOOSTER: string;
  /** Tier granted by the Customer role (default: customer). */
  CUSTOMER_TIER?: string;
  /** ECDSA P-256 private key, PKCS#8 DER base64 (generate with `npm run keygen`). */
  SIGNING_KEY: string;
  /** R2 bucket with the installers (optional; without it no update download is offered). */
  RELEASES?: R2Bucket;
}

const CATALOG_VERSION = '2026.12.06-1';
const FEATURES: FeatureGates = { bios: 'customer', biosRawEditor: 'developer', driverLibrary: 'member', devTools: 'developer' };
const RANK: Tier[] = [...TIERS];
const SESSION_TTL = 30 * 86400;
const REDIRECT_RE = /^http:\/\/127\.0\.0\.1:(53682|53683|53684)\/callback$/;

const json = (data: unknown, status = 200) =>
  new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-store' } });
const fail = (status: number, error: string, message: string) => json({ error, message }, status);

const b64 = (buf: ArrayBuffer) => btoa(String.fromCharCode(...new Uint8Array(buf)));
const unb64 = (s: string) => Uint8Array.from(atob(s), (c) => c.charCodeAt(0));
async function sha256(s: string) { return b64(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(s))); }

let keyCache: CryptoKey | null = null;
async function sign(env: Env, data: object) {
  keyCache ??= await crypto.subtle.importKey('pkcs8', unb64(env.SIGNING_KEY), { name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign']);
  const payload = JSON.stringify(data);
  // WebCrypto returns the raw r||s (IEEE P1363) form, which .NET verifies with DSASignatureFormat.IeeeP1363FixedFieldConcatenation.
  const sig = await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keyCache, new TextEncoder().encode(payload));
  return json({ payload, sig: b64(sig) });
}

// ------------------------------------------------------------------ Discord

// Discord rejects bot requests without a DiscordBot user agent (and blocks browser-like ones with 403 code 40333).
const UA = 'DiscordBot (https://migu-backend.kerem736251.workers.dev, 1.0)';

async function discord(path: string, init: RequestInit) {
  const headers = new Headers(init.headers);
  headers.set('User-Agent', UA);
  const r = await fetch('https://discord.com/api/v10' + path, { ...init, headers });
  if (r.status === 429) throw Object.assign(new Error('Discord rate limit, try again shortly.'), { status: 503 });
  return r;
}

type Member = { roles: string[]; premium_since: string | null } | null;

/** Looks up the member with the bot token. Cached for 60 s per user in the edge cache. */
async function getMember(env: Env, userId: string): Promise<Member> {
  const cacheKey = new Request(`https://cache.migu/member/${env.GUILD_ID}/${userId}`);
  const cache = (caches as any).default as Cache;
  const hit = await cache.match(cacheKey);
  if (hit) return hit.json();
  const r = await discord(`/guilds/${env.GUILD_ID}/members/${userId}`, { headers: { Authorization: `Bot ${env.DISCORD_BOT_TOKEN.trim().replace(/^Bot\s+/i, '')}` } });
  let member: Member;
  if (r.status === 404) member = null;
  else if (!r.ok) {
    const body: any = await r.json().catch(() => ({}));
    // 401 = bad bot token, 403 = bot is not in the server, 400 with code 10004/50035 = wrong GUILD_ID.
    const reason = `${r.status}${body.code !== undefined ? ' code ' + body.code : ''}${body.message ? ': ' + body.message : ''}`;
    console.log('member lookup failed:', reason);
    throw Object.assign(new Error(`Discord member lookup failed (${reason})`), { status: 502 });
  }
  else { const m: any = await r.json(); member = { roles: m.roles ?? [], premium_since: m.premium_since ?? null }; }
  await cache.put(cacheKey, new Response(JSON.stringify(member), { headers: { 'Cache-Control': 'max-age=60' } }));
  return member;
}

/** The owner gets every right of a Developer; the separate flag only changes how the role is shown. */
const isOwner = (env: Env, m: Member) => !!m && !!env.ROLE_OWNER && m.roles.includes(env.ROLE_OWNER);

function tierOf(env: Env, m: NonNullable<Member>): Tier {
  const has = (id?: string) => !!id && m.roles.includes(id);
  if (has(env.ROLE_OWNER) || has(env.ROLE_DEVELOPER)) return 'developer';
  if (has(env.ROLE_VIP)) return 'vip';
  if (has(env.ROLE_CUSTOMER)) return (RANK.includes(env.CUSTOMER_TIER as Tier) ? env.CUSTOMER_TIER : 'customer') as Tier;
  if (has(env.ROLE_BOOSTER) || m.premium_since) return 'booster';
  return 'member';
}

type SessionRec = { user: DiscordUser; createdAt: number };

async function session(env: Env, req: Request): Promise<SessionRec | null> {
  const auth = req.headers.get('Authorization') ?? '';
  if (!auth.startsWith('Bearer ')) return null;
  return env.SESSIONS.get<SessionRec>('s:' + (await sha256(auth.slice(7))), 'json');
}

async function requireMember(env: Env, req: Request) {
  const s = await session(env, req);
  if (!s) throw Object.assign(new Error('Session expired. Please sign in again.'), { status: 401, code: 'INVALID_SESSION' });
  const m = await getMember(env, s.user.id);
  if (!m) throw Object.assign(new Error('Not a member of the Migu Discord server.'), { status: 403, code: 'NOT_MEMBER' });
  return { s, m, tier: tierOf(env, m) };
}

// ------------------------------------------------------------------ routes

async function route(req: Request, env: Env): Promise<Response> {
  const url = new URL(req.url);
  const p = url.pathname;

  if (p === '/healthz') return json({ ok: true, catalog: CATALOG_VERSION });

  if (p === '/v1/auth/config') return json({ clientId: env.DISCORD_CLIENT_ID, scopes: ['identify'] });

  if (p === '/v1/auth/exchange' && req.method === 'POST') {
    const body: any = await req.json().catch(() => ({}));
    if (typeof body.code !== 'string' || !REDIRECT_RE.test(body.redirectUri ?? '')) return fail(400, 'BAD_REQUEST', 'Invalid sign-in request.');
    const tok = await fetch('https://discord.com/api/v10/oauth2/token', {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded', 'User-Agent': UA },
      body: new URLSearchParams({
        grant_type: 'authorization_code', code: body.code, redirect_uri: body.redirectUri,
        client_id: env.DISCORD_CLIENT_ID, client_secret: env.DISCORD_CLIENT_SECRET,
      }),
    });
    if (!tok.ok) {
      // Discord's reason (e.g. invalid_client = wrong client secret, invalid_grant = code/redirect mismatch) helps diagnose setup problems.
      const reason = ((await tok.json<any>().catch(() => ({}))) as any).error ?? `HTTP ${tok.status}`;
      console.log('oauth token exchange failed:', reason);
      return fail(401, 'OAUTH_FAILED', `Discord rejected the sign-in (${reason}). Please try again.`);
    }
    const { access_token } = await tok.json<any>();
    const me = await discord('/users/@me', { headers: { Authorization: `Bearer ${access_token}` } });
    if (!me.ok) return fail(401, 'OAUTH_FAILED', 'Could not read your Discord profile.');
    const u: any = await me.json();
    const user: DiscordUser = {
      id: u.id, username: u.username, globalName: u.global_name ?? null,
      avatarUrl: u.avatar ? `https://cdn.discordapp.com/avatars/${u.id}/${u.avatar}.png?size=128` : null,
    };
    const raw = new Uint8Array(32);
    crypto.getRandomValues(raw);
    const token = b64(raw.buffer).replace(/[+/=]/g, (c) => ({ '+': '-', '/': '_', '=': '' })[c]!);
    await env.SESSIONS.put('s:' + (await sha256(token)), JSON.stringify({ user, createdAt: Date.now() } satisfies SessionRec), { expirationTtl: SESSION_TTL });
    return json({ token });
  }

  if (p === '/v1/auth/logout' && req.method === 'POST') {
    const auth = req.headers.get('Authorization') ?? '';
    if (auth.startsWith('Bearer ')) await env.SESSIONS.delete('s:' + (await sha256(auth.slice(7))));
    return json({ ok: true });
  }

  if (p === '/v1/me') {
    const s = await session(env, req);
    if (!s) return fail(401, 'INVALID_SESSION', 'Session expired. Please sign in again.');
    const m = await getMember(env, s.user.id);
    const tier = m ? tierOf(env, m) : 'member';
    return sign(env, { userId: s.user.id, user: s.user, isMember: !!m, tier, owner: isOwner(env, m), roles: m ? [isOwner(env, m) ? 'owner' : tier] : [], expiresAt: Date.now() + 15 * 60_000 });
  }

  if (p === '/v1/catalog') {
    const { s, tier } = await requireMember(env, req);
    const allowed = (t: Tier) => RANK.indexOf(tier) >= RANK.indexOf(t);
    const catalog: Catalog & { expiresAt: number } = {
      version: CATALOG_VERSION, issuedAt: Date.now(), expiresAt: Date.now() + 24 * 3600_000, userId: s.user.id, tier, features: FEATURES,
      groups, presets,
      tweaks: tweaks.map((t) => (allowed(t.tier) ? t : { ...t, actions: undefined })),
      bios: bios.map((b) => (allowed(b.tier) ? b : { ...b, questionPattern: '$^', targetOptionPattern: '$^' })),
      biosGroups,
      knownApps,
      tools: { npi: { releasesApi: 'https://api.github.com/repos/Orbmu2k/nvidiaProfileInspector/releases/latest' } },
    };
    return sign(env, catalog);
  }

  if (p === '/v1/drivers') {
    const { s, tier } = await requireMember(env, req);
    if (RANK.indexOf(tier) < RANK.indexOf(FEATURES.driverLibrary)) return fail(403, 'LOCKED', 'Your role does not include the driver library.');
    const list = (await nvidiaDrivers(env.SESSIONS, drivers)).filter((d) => RANK.indexOf(tier) >= RANK.indexOf(d.tier));
    return sign(env, { userId: s.user.id, drivers: list, expiresAt: Date.now() + 3600_000 });
  }

  if (p === '/v1/app/latest') {
    // The current release is stored in KV by scripts/release.ps1, so shipping a new version needs no Worker deploy.
    const stored = await env.SESSIONS.get<{ version: string; url?: string; file?: string; sha256: string; releaseDate: string; notes?: { en: string; de: string } }>('release:latest', 'json');
    // A release points either at a public download (GitHub Releases) or at an installer in the optional R2 bucket.
    const dlUrl = stored?.url?.startsWith('https://') ? stored.url : stored?.file && env.RELEASES ? `${url.origin}/v1/app/download/${stored.file}` : null;
    const rel = stored && dlUrl
      ? { version: stored.version, url: dlUrl, sha256: stored.sha256, releaseDate: stored.releaseDate, notes: stored.notes ?? appRelease.notes }
      : appRelease;
    return sign(env, { ...rel, expiresAt: Date.now() + 3600_000 });
  }

  const dl = /^\/v1\/app\/download\/(MiguTweakingUtility-Setup-\d+\.\d+\.\d+(?:\.\d+)?\.exe)$/.exec(p);
  if (dl) {
    const obj = env.RELEASES ? await env.RELEASES.get(dl[1]) : null;
    if (!obj) return fail(404, 'NOT_FOUND', 'Installer not found.');
    return new Response(obj.body, { headers: { 'Content-Type': 'application/octet-stream', 'Content-Length': String(obj.size), 'Content-Disposition': `attachment; filename="${dl[1]}"`, 'Cache-Control': 'public, max-age=86400' } });
  }

  if (p === '/v1/content') return sign(env, { announcements, changelog, expiresAt: Date.now() + 7 * 86400_000 });

  return fail(404, 'NOT_FOUND', 'Not found');
}

export default {
  async fetch(req: Request, env: Env): Promise<Response> {
    try { return await route(req, env); }
    catch (e: any) { return fail(e.status ?? 500, e.code ?? 'SERVER_ERROR', e.message ?? 'Server error'); }
  },
};
