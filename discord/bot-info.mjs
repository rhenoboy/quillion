// Prints the bot's invite link (handy, and nothing secret). The Worker address is never written anywhere public.
import { writeFileSync } from 'node:fs';
import { api } from './lib.mjs';
const app = await api('GET', '/oauth2/applications/@me');
const invite = `https://discord.com/oauth2/authorize?client_id=${app.id}&scope=bot%20applications.commands&permissions=8`;
console.log(`Invite the bot: ${invite}`);
if (process.env.GITHUB_STEP_SUMMARY) writeFileSync(process.env.GITHUB_STEP_SUMMARY, `### Quillion bot\n\n[**Invite the bot to your server**](${invite})\n`, { flag: 'a' });console.log(`::notice title=Bot::${app.name} ${app.id}`); // public: the app needs this number for "Playing Quillion"
