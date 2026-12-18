// When the owner is around, for the #status channel and the plugin reviews. Times are Central European time
// (Europe/Brussels, summer time included). Change the hours here; the Worker updates the channel every minute.
export const ZONE = 'Europe/Brussels';
/** Offline hours per day (0 = Sunday): [from, to] as "HH:MM". */
export const OFFLINE = {
  0: [['01:00', '10:00']], 1: [['08:00', '16:00']], 2: [['08:00', '16:00']], 3: [['08:00', '13:00']],
  4: [['08:00', '16:00']], 5: [['08:00', '16:00']], 6: [['01:00', '10:00']],
};
export const SOON = 60; // minutes before coming back that the status turns orange
export const COLORS = { online: 0x3ddc84, soon: 0xf5a524, offline: 0xff4d5e };
export const DOTS = { online: '🟢', soon: '🟠', offline: '🔴' };
export const WORDS = { online: 'Online', soon: 'Back soon', offline: 'Offline' };
const DAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const mins = (hm) => { const [h, m] = hm.split(':').map(Number); return h * 60 + m; };

/** The local day and minute of a moment in ZONE. */
let FMT = null;
function local(date) {
  FMT = FMT || new Intl.DateTimeFormat('en-GB', { timeZone: ZONE, weekday: 'short', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
  const p = Object.fromEntries(FMT.formatToParts(date).map((x) => [x.type, x.value]));
  return { day: ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'].indexOf(p.weekday), min: +p.hour * 60 + +p.minute };
}
const offlineAt = (date) => { const { day, min } = local(date); return (OFFLINE[day] || []).some(([a, b]) => min >= mins(a) && min < mins(b)); };

/** { state: online | soon | offline, next: the moment it changes (Date) }. Looks ahead minute by minute (at most 8 days). */
export function statusAt(date = new Date()) {
  const t0 = Math.floor(date.getTime() / 60000) * 60000, off = offlineAt(new Date(t0));
  let next = null;
  // in steps of 15 minutes, then back to the exact minute (light enough to run every minute in the Worker)
  for (let t = t0 + 900000; t < t0 + 8 * 86400000; t += 900000) if (offlineAt(new Date(t)) !== off) {
    for (let u = t - 840000; u <= t; u += 60000) if (offlineAt(new Date(u)) !== off) { next = new Date(u); break; }
    break;
  }
  const state = !off ? 'online' : next && next.getTime() - date.getTime() <= SOON * 60000 ? 'soon' : 'offline';
  return { state, next };
}

/** The week in words, for the channel: "Monday, Tuesday, Thursday, Friday: offline 08:00 to 16:00". */
export function weekText() {
  const groups = new Map();
  for (let d = 1; d <= 7; d++) { const day = d % 7, key = JSON.stringify(OFFLINE[day] || []); if (!groups.has(key)) groups.set(key, []); groups.get(key).push(DAYS[day]); }
  return [...groups].map(([key, days]) => { const spans = JSON.parse(key); return `**${days.join(', ')}**: ${spans.length ? 'offline ' + spans.map(([a, b]) => `${a} to ${b}`).join(', ') : 'online all day'}`; });
}
