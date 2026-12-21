// When the owner is around, for the #status channel and the plugin reviews. Times are Central European time
// (Europe/Brussels, summer time included). Change the hours here; the Worker updates the channel every minute.
import { ownerDaysOff } from './holidays.mjs';
export const ZONE = 'Europe/Brussels';
/** Offline hours per day (0 = Sunday): [from, to] as "HH:MM". */
export const OFFLINE = {
  0: [['01:00', '10:00']], 1: [['08:00', '16:00']], 2: [['08:00', '16:00']], 3: [['08:00', '13:00']],
  4: [['08:00', '16:00']], 5: [['08:00', '16:00']], 6: [['01:00', '10:00']],
};
/** School holidays and days off in Flanders: these days use the weekend hours. They are looked up online by
 *  loadHolidays() (discord/holidays.mjs). This list from vlaanderen.be is only used when that does not work. */
export const HOLIDAYS = [
  ['Christmas holiday', '2026-12-21', '2027-01-03'],
  ['Spring holiday', '2027-02-08', '2027-02-14'],
  ['Easter holiday', '2027-03-29', '2027-04-11'],
  ['Day off', '2027-05-06', '2027-05-07'],
  ['Day off', '2027-05-17', '2027-05-17'],
  ['Summer holiday', '2027-07-01', '2027-08-31'],
  ['Autumn holiday', '2027-11-01', '2027-11-07'],
  ['Day off', '2027-11-11', '2027-11-11'],
  ['Christmas holiday', '2027-12-27', '2028-01-09'],
  ['Spring holiday', '2028-02-28', '2028-03-05'],
  ['Easter holiday', '2028-04-03', '2028-04-17'],
  ['Day off', '2028-05-01', '2028-05-01'],
  ['Day off', '2028-05-25', '2028-05-26'],
  ['Day off', '2028-06-05', '2028-06-05'],
  ['Summer holiday', '2028-07-01', '2028-08-31'],
];
let LIVE = null, LIVE_AT = 0;
const daysOff = () => LIVE || HOLIDAYS;
/** Looks up the owner's school holidays and public holidays (at most every 6 hours). Safe to call every minute. */
export async function loadHolidays(now = new Date()) {
  if (LIVE && Date.now() - LIVE_AT < 6 * 3600000) return;
  try { LIVE = await ownerDaysOff(now); LIVE_AT = Date.now(); } catch (e) { console.log(`holidays: ${e.message}`); }
}
export const SOON = 60; // minutes before coming back that the status turns orange
export const COLORS = { online: 0x3ddc84, soon: 0xf5a524, offline: 0xff4d5e };
export const DOTS = { online: '🟢', soon: '🟠', offline: '🔴' };
export const WORDS = { online: 'Online', soon: 'Back soon', offline: 'Offline' };
const DAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const mins = (hm) => { const [h, m] = hm.split(':').map(Number); return h * 60 + m; };

/** The local day and minute of a moment in ZONE. */
let FMT = null;
function local(date) {
  FMT = FMT || new Intl.DateTimeFormat('en-GB', { timeZone: ZONE, weekday: 'short', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
  const p = Object.fromEntries(FMT.formatToParts(date).map((x) => [x.type, x.value]));
  return { day: ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'].indexOf(p.weekday), min: +p.hour * 60 + +p.minute, date: `${p.year}-${p.month}-${p.day}` };
}
/** The holiday of that moment: { name, to } (to = last day, "YYYY-MM-DD"), or null. */
export function holidayAt(date = new Date()) {
  const d = local(date).date, h = daysOff().find(([, a, b]) => d >= a && d <= b);
  return h ? { name: h[0], to: h[2] } : null;
}
const offlineAt = (date) => {
  const { day, min, date: d } = local(date);
  const hours = daysOff().some(([, a, b]) => d >= a && d <= b) ? OFFLINE[6] : OFFLINE[day]; // a holiday is like Saturday
  return (hours || []).some(([a, b]) => min >= mins(a) && min < mins(b));
};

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
export function weekText(now = new Date()) {
  const h = holidayAt(now), hol = [];
  if (h) {
    const [y, m, d] = h.to.split('-').map(Number), last = new Date(Date.UTC(y, m - 1, d, 12));
    const until = last.toLocaleDateString('en-GB', { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long' });
    hol.push(`**${h.name} until ${until}**: every day has the weekend hours`);
  }
  const groups = new Map();
  for (let d = 1; d <= 7; d++) { const day = d % 7, key = JSON.stringify(OFFLINE[day] || []); if (!groups.has(key)) groups.set(key, []); groups.get(key).push(DAYS[day]); }
  return [...hol, ...[...groups].map(([key, days]) => { const spans = JSON.parse(key); return `**${days.join(', ')}**: ${spans.length ? 'offline ' + spans.map(([a, b]) => `${a} to ${b}`).join(', ') : 'online all day'}`; }), '**School holidays and days off**: the weekend hours'];
}
