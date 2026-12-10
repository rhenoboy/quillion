// Saves the bot's public key to key.txt (the Worker uses it to check that requests really come from Discord).
import { writeFileSync } from 'node:fs';
import { api } from './lib.mjs';
const app = await api('GET', '/oauth2/applications/@me');
writeFileSync('key.txt', app.verify_key);
console.log('Public key found.');
