// Tells Discord where to send the slash commands (the Worker URL). Discord checks the URL right away;
// a brand-new workers.dev address can take a few minutes to work everywhere, so this tries again for ~10 minutes.
import { api } from './lib.mjs';
const url = process.argv[2];
if (!url || !url.startsWith('https://')) throw new Error('Pass the Worker URL.');
for (let i = 1; ; i++) {
  try {
    await api('PATCH', '/applications/@me', { interactions_endpoint_url: url });
    console.log('Interactions endpoint set.');
    break;
  } catch (e) {
    if (i >= 30 || !String(e.message).includes('INTERACTIONS_ENDPOINT_URL')) throw e;
    console.log(`Discord could not reach the Worker yet (try ${i}) - waiting 20 s...`);
    await new Promise((r) => setTimeout(r, 20000));
  }
}