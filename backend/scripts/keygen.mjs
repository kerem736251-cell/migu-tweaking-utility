// Generates the ECDSA P-256 key pair that signs server responses.
// SIGNING_KEY (private) -> `npx wrangler secret put SIGNING_KEY`; public key -> src/Migu.Core/AppConfig.cs
import { generateKeyPairSync } from 'node:crypto';
const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'P-256' });
console.log('SIGNING_KEY (secret, keep private):\n' + privateKey.export({ type: 'pkcs8', format: 'der' }).toString('base64'));
console.log('\nPUBLIC KEY (put in AppConfig.SigningPublicKey):\n' + publicKey.export({ type: 'spki', format: 'der' }).toString('base64'));
