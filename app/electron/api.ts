// Client for the Migu backend. Every response that grants access or delivers tweak definitions is
// signed by the backend (Ed25519) and verified here, so a tampered or forged response is rejected.
import crypto from 'node:crypto';
import fs from 'node:fs';
import { app, safeStorage } from 'electron';
import { CONFIG } from './config';
import { paths } from './paths';
import { getSettings } from './store';
import type { Catalog, Content, Session } from '../shared/types';

export class ApiError extends Error {
  constructor(public code: string, message: string, public status = 0) { super(message); }
}

type Signed = { payload: string; sig: string };

function publicKeyPem() {
  const body = CONFIG.signingPublicKey.replace(/-----[^-]+-----|\s/g, '');
  if (!body) return null;
  return `-----BEGIN PUBLIC KEY-----\n${body.match(/.{1,64}/g)!.join('\n')}\n-----END PUBLIC KEY-----\n`;
}

export function verifySigned<T>(s: Signed): T {
  if (!s || typeof s.payload !== 'string' || typeof s.sig !== 'string') throw new ApiError('BAD_RESPONSE', 'Malformed server response');
  const pem = publicKeyPem();
  if (!pem) {
    if (app.isPackaged) throw new ApiError('NO_KEY', 'This build has no signing key configured.');
  } else {
    const ok = crypto.verify(null, Buffer.from(s.payload, 'utf8'), pem, Buffer.from(s.sig, 'base64'));
    if (!ok) throw new ApiError('BAD_SIGNATURE', 'Server response failed signature verification.');
  }
  const data = JSON.parse(s.payload);
  if (data.expiresAt && Date.now() > data.expiresAt + 5 * 60_000) throw new ApiError('EXPIRED', 'Server response has expired.');
  return data as T;
}

// ------------------------------------------------------------------ session token storage (DPAPI)

let token: string | null = null;

export function loadToken() {
  try {
    const raw = fs.readFileSync(paths.session());
    token = safeStorage.isEncryptionAvailable() ? safeStorage.decryptString(raw) : null;
  } catch { token = null; }
  return token;
}
export function saveToken(t: string | null) {
  token = t;
  if (!t || !getSettings().privacy.rememberSession) { fs.rmSync(paths.session(), { force: true }); return; }
  if (safeStorage.isEncryptionAvailable()) fs.writeFileSync(paths.session(), safeStorage.encryptString(t));
}
export const hasToken = () => !!token;

export async function call<T = any>(pathname: string, opts: { method?: string; body?: unknown; auth?: boolean } = {}): Promise<T> {
  const headers: Record<string, string> = { 'User-Agent': `MiguTweakingUtility/${app.getVersion()}` };
  if (opts.body !== undefined) headers['Content-Type'] = 'application/json';
  if (opts.auth !== false && token) headers.Authorization = `Bearer ${token}`;
  let res: Response;
  try {
    res = await fetch(CONFIG.backendUrl + pathname, {
      method: opts.method ?? (opts.body !== undefined ? 'POST' : 'GET'),
      headers,
      body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined,
      signal: AbortSignal.timeout(20_000),
    });
  } catch (e: any) {
    throw new ApiError('NETWORK', `Cannot reach the Migu server (${e?.cause?.code ?? e.message}).`);
  }
  const text = await res.text();
  let json: any = null;
  try { json = text ? JSON.parse(text) : null; } catch { /* non-JSON */ }
  if (!res.ok) throw new ApiError(json?.error ?? 'HTTP_' + res.status, json?.message ?? `Server error ${res.status}`, res.status);
  return json as T;
}

// ------------------------------------------------------------------ session / catalog / content

type MePayload = Session & { userId: string; expiresAt: number };
let currentSession: Session | null = null;
let catalog: Catalog | null = null;
let content: Content | null = null;

export const getSession = () => currentSession;
export const getCatalog = () => catalog;
export const getContentCached = () => content;

export async function fetchMe(): Promise<Session> {
  const me = verifySigned<MePayload>(await call<Signed>('/v1/me'));
  currentSession = { user: me.user, isMember: me.isMember, tier: me.tier, roles: me.roles, verifiedAt: Date.now() };
  return currentSession;
}

export async function fetchCatalog(): Promise<Catalog> {
  const signed = await call<Signed>('/v1/catalog');
  const c = verifySigned<Catalog & { expiresAt: number }>(signed);
  if (currentSession && c.userId !== currentSession.user.id) throw new ApiError('BAD_RESPONSE', 'Catalog was issued for another user.');
  catalog = c;
  fs.writeFileSync(paths.catalogCache(), JSON.stringify(signed));
  return c;
}

/** Uses the last signed catalog when the server is briefly unreachable (verified again, must not be expired). */
export function loadCachedCatalog(): Catalog | null {
  try {
    const c = verifySigned<Catalog>(JSON.parse(fs.readFileSync(paths.catalogCache(), 'utf8')));
    if (currentSession && c.userId !== currentSession.user.id) return null;
    catalog = c;
    return c;
  } catch { return null; }
}

export async function fetchContent(): Promise<Content> {
  try {
    const signed = await call<Signed>('/v1/content', { auth: false });
    content = verifySigned<Content>(signed);
    fs.writeFileSync(paths.contentCache(), JSON.stringify(signed));
  } catch (e) {
    try { content = verifySigned<Content>(JSON.parse(fs.readFileSync(paths.contentCache(), 'utf8'))); } catch { throw e; }
  }
  return content!;
}

export function clearSession() {
  currentSession = null;
  catalog = null;
  fs.rmSync(paths.catalogCache(), { force: true });
  saveToken(null);
}
