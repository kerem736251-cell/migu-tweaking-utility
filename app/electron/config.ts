// Build-time configuration. Values are replaced for production builds via environment variables
// (see README). The signing public key verifies catalogs and content served by the Migu backend.
export const CONFIG = {
  backendUrl: process.env.MIGU_BACKEND_URL || 'http://127.0.0.1:8787',
  /** Ed25519 public key (SPKI PEM, base64 body only) matching the backend's SIGNING_KEY secret. */
  signingPublicKey: process.env.MIGU_SIGNING_PUBLIC_KEY || '',
  discordInvite: 'https://discord.gg/ZPDD3afJK',
  links: {
    discord: 'https://discord.gg/ZPDD3afJK',
    ownerX: 'https://x.com/migufnr9',
    developerX: 'https://x.com/quantixfnr',
  },
  /** OAuth loopback port range for the Discord sign-in redirect. */
  loopbackPorts: [53682, 53683, 53684],
};
