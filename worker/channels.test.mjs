// a ticket of a member called "staff" is never taken for our own #staff. Run all tests with: node worker/test.mjs
process.env.DISCORD_TOKEN = 'pretend';
globalThis.fetch = async (u) => { const p = String(u).split('/api/v10')[1], r = { '/users/@me': { id: '9' }, '/oauth2/applications/@me': { id: '9' }, '/applications/9/emojis': { items: [] }, '/users/@me/guilds': [{ id: '1' }], '/guilds/1': { id: '1', roles: [] }, '/guilds/1/members/9': { roles: [] },
  '/guilds/1/channels': [{ id: '50', type: 0, name: 'help-staff', topic: 'Help ticket · uid:222222222222222222' }, { id: '51', type: 0, name: 'other-rules', topic: 'Other ticket · uid:222222222222222222' }, { id: '7', type: 0, name: '🔒｜staff' }, { id: '8', type: 0, name: '📜｜rules', topic: null }] }[p];
  return new Response(JSON.stringify(r ?? {}), { status: r ? 200 : 404 }); };
const { pathToFileURL } = await import('node:url'), { join } = await import('node:path');
const { context } = await import(pathToFileURL(join(process.cwd(), 'discord', 'lib.mjs')).href), { ch } = await context();
const good = ch.staff === '7' && ch.rules === '8'; console.log(good ? 'ok' : `FAIL ${JSON.stringify(ch)}`); process.exit(good ? 0 : 1);
