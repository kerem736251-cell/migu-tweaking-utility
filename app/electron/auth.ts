// Discord sign-in. The browser redirects back to a short-lived loopback server on 127.0.0.1; the code is
// then exchanged by the Migu backend (which holds the client secret) for an app session. Membership and
// roles are checked by the backend with the Discord API on every /v1/me call; nothing is trusted locally.
import http from 'node:http';
import crypto from 'node:crypto';
import { shell } from 'electron';
import { CONFIG } from './config';
import { call, saveToken, fetchMe, fetchCatalog, loadCachedCatalog, clearSession, hasToken, ApiError, getSession } from './api';
import { log } from './logger';
import type { AuthState } from '../shared/types';

let pending: { server: http.Server; cancel: () => void } | null = null;

const page = (title: string, text: string) => `<!doctype html><html><head><meta charset="utf-8"><title>${title}</title>
<style>body{margin:0;height:100vh;display:grid;place-items:center;background:#050505;color:#f2f2f2;font-family:Segoe UI,system-ui,sans-serif}
div{text-align:center}h1{font-weight:600;font-size:22px;margin:0 0 8px}p{color:#8a8a8a;margin:0}</style></head>
<body><div><h1>${title}</h1><p>${text}</p></div></body></html>`;

function listen(): Promise<{ server: http.Server; port: number }> {
  return new Promise((resolve, reject) => {
    const tryPort = (i: number) => {
      if (i >= CONFIG.loopbackPorts.length) return reject(new ApiError('PORT_BUSY', 'No free local port for the sign-in redirect.'));
      const server = http.createServer();
      server.once('error', () => tryPort(i + 1));
      server.listen(CONFIG.loopbackPorts[i], '127.0.0.1', () => resolve({ server, port: CONFIG.loopbackPorts[i] }));
    };
    tryPort(0);
  });
}

export async function signIn(): Promise<AuthState> {
  cancelSignIn();
  const cfg = await call<{ clientId: string; scopes: string[] }>('/v1/auth/config', { auth: false });
  const { server, port } = await listen();
  const state = crypto.randomBytes(24).toString('base64url');
  const redirectUri = `http://127.0.0.1:${port}/callback`;

  const code = await new Promise<string>((resolve, reject) => {
    const timer = setTimeout(() => { server.close(); reject(new ApiError('TIMEOUT', 'Sign-in timed out.')); }, 5 * 60_000);
    pending = { server, cancel: () => { clearTimeout(timer); server.close(); reject(new ApiError('CANCELLED', 'Sign-in cancelled.')); } };
    server.on('request', (req, res) => {
      const url = new URL(req.url ?? '/', redirectUri);
      if (url.pathname !== '/callback') { res.writeHead(404).end(); return; }
      const ok = url.searchParams.get('state') === state && url.searchParams.get('code');
      res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
      res.end(ok
        ? page('Signed in', 'You can close this tab and return to Migu Tweaking Utility. / Du kannst diesen Tab schließen.')
        : page('Sign-in failed', 'Please try again from the app. / Bitte erneut in der App versuchen.'));
      clearTimeout(timer);
      server.close();
      pending = null;
      if (ok) resolve(url.searchParams.get('code')!);
      else reject(new ApiError(url.searchParams.get('error') === 'access_denied' ? 'DENIED' : 'BAD_STATE', 'Discord sign-in was not completed.'));
    });
    const authUrl = new URL('https://discord.com/oauth2/authorize');
    authUrl.searchParams.set('client_id', cfg.clientId);
    authUrl.searchParams.set('response_type', 'code');
    authUrl.searchParams.set('scope', cfg.scopes.join(' '));
    authUrl.searchParams.set('redirect_uri', redirectUri);
    authUrl.searchParams.set('state', state);
    authUrl.searchParams.set('prompt', 'none');
    shell.openExternal(authUrl.toString());
  });

  const r = await call<{ token: string }>('/v1/auth/exchange', { body: { code, redirectUri }, auth: false });
  saveToken(r.token);
  return refreshAuth(true);
}

export function cancelSignIn() {
  if (pending) { pending.cancel(); pending = null; }
}

/** Re-verifies membership and roles with the server, then reloads the catalog for the current tier. */
export async function refreshAuth(fresh = false): Promise<AuthState> {
  if (!hasToken()) return { status: 'signed_out' };
  try {
    const prevTier = getSession()?.tier;
    const s = await fetchMe();
    if (!s.isMember) return { status: 'not_member', user: s.user, invite: CONFIG.discordInvite };
    await fetchCatalog();
    if (fresh) log('success', 'auth', `Signed in as ${s.user.username} (${s.tier})`, { key: 'log.signedIn', params: { user: s.user.username, tier: s.tier } });
    else if (prevTier && prevTier !== s.tier) log('info', 'auth', `Membership changed: ${prevTier} → ${s.tier}`, { key: 'log.tierChanged', params: { from: prevTier, to: s.tier } });
    return { status: 'signed_in', session: s };
  } catch (e: any) {
    if (e instanceof ApiError && (e.status === 401 || e.code === 'INVALID_SESSION')) {
      clearSession();
      return { status: 'signed_out' };
    }
    // Server unreachable: allow a recently verified session to keep working with its signed cached catalog.
    const s = getSession();
    if (s && e.code === 'NETWORK' && Date.now() - s.verifiedAt < 12 * 3600_000 && loadCachedCatalog()) {
      return { status: 'signed_in', session: s };
    }
    log('error', 'auth', `Verification failed: ${e.message}`, { key: 'log.authFailed' });
    return { status: 'error', code: e.code ?? 'UNKNOWN', message: e.message };
  }
}

export async function signOut(): Promise<AuthState> {
  try { await call('/v1/auth/logout', { method: 'POST', body: {} }); } catch { /* token is dropped locally anyway */ }
  clearSession();
  log('info', 'auth', 'Signed out', { key: 'log.signedOut' });
  return { status: 'signed_out' };
}
