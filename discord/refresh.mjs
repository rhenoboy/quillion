// Older panels of the bot get what is new, without losing anything (used by sync.mjs, tested in discord/refresh.test.mjs).
import { art } from './posts.mjs';
import { tintOf } from './v2.mjs';

const walk = (cs, f) => (cs || []).forEach((x) => { f(x); walk(x.components, f); if (x.accessory) f(x.accessory); });
const banner = (url) => /\/dc\/(?:b\/)?[a-z-]+\.(gif|png)/.test(url || '');
/** Does the panel hold an uploaded file or a picture that is not our banner? Editing it would throw that file away. */
const holdsFile = (comps) => { let y = false; walk(comps, (x) => { if (x.type === 13 || x.type === 12 && (x.items || []).some((i) => !banner(i.media && i.media.url))) y = true; }); return y; };

/** What Discord wants back: of a picture only its address, not the size and the rest it adds itself. */
export function sendable(comps) {
  const out = JSON.parse(JSON.stringify(comps)), only = (m) => ({ url: m.url });
  walk(out, (x) => { if (x.type === 12) for (const i of x.items || []) i.media = only(i.media); if (x.type === 11) x.media = only(x.media); });
  return out;
}

/** The panel with the "In my language" button, the newest banner, its colour and full blue buttons; null when it has all that. */
export function refreshPanel(comps, translateRow) {
  const boxes = (comps || []).filter((x) => x.type === 17); if (!boxes.length || holdsFile(comps)) return null;
  const was = JSON.stringify(sendable(comps)), out = JSON.parse(was), box = out.filter((x) => x.type === 17);
  if (!was.includes('"tr:')) box[box.length - 1].components.push(translateRow());
  walk(out, (x) => {
    if (x.type === 2 && x.style === 2) x.style = 1;
    if (x.type === 12) for (const i of x.items || []) { const b = i.media.url.match(/\/dc\/b\/([a-z-]+)\.(gif|png)/); if (b && !/^(load|wait)-/.test(b[1])) i.media = { url: art(b[1]).url }; }
  });
  for (const b of box) { const g = (b.components || []).find((x) => x.type === 12), t = g && tintOf(g.items[0].media.url); if (t) b.accent_color = t; }
  return JSON.stringify(out) === was ? null : out;
}

/** The place of the video in a changelog panel: the picture that is not our banner. */
export function lostVideo(comps) { let it = null; walk(comps, (x) => { if (x.type === 12) for (const i of x.items || []) if (!it && i.media && !banner(i.media.url)) it = i; }); return it; }
