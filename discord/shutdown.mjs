// Takes the bot offline on Discord's side: no more slash commands, and Discord stops calling the Worker.
import { api } from './lib.mjs';
const app = await api('GET', '/oauth2/applications/@me');
for (const g of await api('GET', '/users/@me/guilds')) {
  await api('PUT', `/applications/${app.id}/guilds/${g.id}/commands`, []);
  console.log(`Slash commands removed in server ${g.id}`);
}
await api('PUT', `/applications/${app.id}/commands`, []);
await api('PATCH', '/applications/@me', { interactions_endpoint_url: '' });
console.log('Interactions endpoint removed - the bot is offline.');
