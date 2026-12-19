// Older panels of the bot (discord/refresh.mjs): nothing is edited for nothing, and a panel with a file is left alone.
import { refreshPanel, lostVideo, sendable } from './refresh.mjs'; import { art, translateRow } from './posts.mjs'; import { tintOf } from './v2.mjs';
let bad = 0; const ok = (n, c, x = '') => { if (!c) bad++; console.log((c ? 'ok   ' : 'FAIL ') + n, c ? '' : JSON.stringify(x).slice(0, 500)); };
const back = (url, id) => ({ type: 12, items: [{ media: { url, proxy_url: url, width: 900, height: 300, ...(id ? { attachment_id: id } : {}) } }] }); // like Discord gives it
const ban = art('changelog').url, panel = (...more) => [{ type: 17, accent_color: tintOf(ban), components: [back(ban), { type: 10, id: 80, content: '## Quillion v3.5.2' }, ...more, translateRow()] }];
const cdn = 'https://cdn.discordapp.com/attachments/1/2/Quillion-v3.5.2-before-after.mp4?ex=1&is=2&hm=3';
ok('a panel that has everything is not edited', refreshPanel(panel(), translateRow) === null, refreshPanel(panel(), translateRow));
const old = panel(); old[0].components.pop(); const r = refreshPanel(old, translateRow);
ok('an older one gets the button', r && JSON.stringify(r).includes('"tr:')); ok('and is sent without the size of the picture', r && !JSON.stringify(r).includes('proxy_url')); ok('after that it is done', refreshPanel(r, translateRow) === null);
const vid = panel(back(cdn, '7')); vid[0].accent_color = 1; vid[0].components.pop(); ok('a panel with a video is left alone, its file would be lost', refreshPanel(vid, translateRow) === null);
ok('a panel with a file too', refreshPanel(panel({ type: 13, file: { url: cdn } }).slice(0, 1).map((b) => ({ ...b, accent_color: 1 })), translateRow) === null);
const it = lostVideo(panel(back(cdn))); ok('the video is found, not the banner', it && it.media.url === cdn); ok('no video: nothing', lostVideo(panel()) === null);
const again = panel(back(cdn)); lostVideo(again).media = { url: 'attachment://a.mp4' }; ok('the video can be put back in its place', JSON.stringify(sendable(again)).includes('{"url":"attachment://a.mp4"}'));
process.exit(bad ? 1 : 0);
