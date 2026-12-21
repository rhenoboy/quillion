// School holidays and public holidays per country, looked up online, so nobody has to type dates in.
// - OpenHolidays (openholidaysapi.org): school holidays for 36 countries, with their regions, and public holidays.
// - Nager.Date (date.nager.at): public holidays for about 200 countries.
// Both are free and need no key. Answers are cached for 12 hours by Cloudflare.
const OH = 'https://openholidaysapi.org', NAGER = 'https://date.nager.at/api/v3';

async function get(url) {
  const r = await fetch(url, { headers: { accept: 'application/json' }, cf: { cacheTtl: 43200, cacheEverything: true } });
  if (!r.ok) throw new Error(`holidays: ${r.status} from ${new URL(url).host}`);
  return r.json();
}
export const ymd = (d) => d.toISOString().slice(0, 10);
const plus = (d, days) => new Date(d.getTime() + days * 86400000);
const nameOf = (h) => ((h.name || []).find((n) => n.language === 'EN') || (h.name || [])[0] || {}).text || 'Holiday';

/** Countries with school holidays in OpenHolidays. */
export const SCHOOL = new Set('AD AL AT BE BG BR BY CH CZ DE EE ES FR HR HU IE IT LI LT LU LV MC MD MT MX NL PL PT RO RS SE SI SK SM VA ZA'.split(' '));

// names people type, in a few languages, next to the English names of Nager.Date
const ALIAS = {
  belgie: 'BE', 'belgië': 'BE', belgique: 'BE', belgien: 'BE', nederland: 'NL', holland: 'NL', 'the netherlands': 'NL', niederlande: 'NL', 'pays-bas': 'NL',
  duitsland: 'DE', deutschland: 'DE', allemagne: 'DE', frankrijk: 'FR', frankreich: 'FR', spanje: 'ES', 'españa': 'ES', espana: 'ES', spanien: 'ES', espagne: 'ES',
  italie: 'IT', 'italië': 'IT', italia: 'IT', italien: 'IT', polen: 'PL', polska: 'PL', pologne: 'PL', turkije: 'TR', 'türkiye': 'TR', turkiye: 'TR', turkey: 'TR', 'türkei': 'TR',
  engeland: 'GB', england: 'GB', uk: 'GB', 'united kingdom': 'GB', 'verenigd koninkrijk': 'GB', scotland: 'GB', schotland: 'GB', wales: 'GB', usa: 'US', us: 'US', amerika: 'US', america: 'US', 'verenigde staten': 'US', vs: 'US',
  brazilie: 'BR', 'brazilië': 'BR', brasil: 'BR', oostenrijk: 'AT', 'österreich': 'AT', zwitserland: 'CH', schweiz: 'CH', suisse: 'CH', luxemburg: 'LU', luxembourg: 'LU',
  portugal: 'PT', marokko: 'MA', maroc: 'MA', morocco: 'MA', denemarken: 'DK', danmark: 'DK', zweden: 'SE', sverige: 'SE', noorwegen: 'NO', norge: 'NO', finland: 'FI', suomi: 'FI',
  ierland: 'IE', griekenland: 'GR', roemenie: 'RO', 'roemenië': 'RO', 'românia': 'RO', hongarije: 'HU', tsjechie: 'CZ', 'tsjechië': 'CZ', slowakije: 'SK', kroatie: 'HR', 'kroatië': 'HR', servie: 'RS', 'servië': 'RS',
  oekraine: 'UA', 'oekraïne': 'UA', rusland: 'RU', canada: 'CA', mexico: 'MX', 'méxico': 'MX', 'zuid-afrika': 'ZA', australie: 'AU', 'australië': 'AU', japan: 'JP', china: 'CN', india: 'IN', indonesie: 'ID', 'indonesië': 'ID',
};

let LIST = null;
/** { code: 'BE', name: 'Belgium' } from what someone typed, or null. */
export async function findCountry(text) {
  const t = String(text || '').trim().toLowerCase().replace(/[.!?]+$/, ''); if (!t) return null;
  if (!LIST) LIST = await get(`${NAGER}/AvailableCountries`).catch(() => []);
  const byCode = (c) => LIST.find((x) => x.countryCode === c) || (c ? { countryCode: c, name: c } : null);
  let hit = ALIAS[t] ? byCode(ALIAS[t]) : null;
  hit = hit || LIST.find((x) => x.countryCode.toLowerCase() === t) || LIST.find((x) => x.name.toLowerCase() === t) || LIST.find((x) => x.name.toLowerCase().startsWith(t) && t.length >= 3);
  return hit ? { code: hit.countryCode, name: hit.name } : null;
}

/** School holidays of one country between two days. group: only that part, like 'BE-NL' (Flanders). [{ name, start, end, regions, everywhere }] */
export async function schoolHolidays(code, from, to, group) {
  if (!SCHOOL.has(code)) return null;
  const list = await get(`${OH}/SchoolHolidays?countryIsoCode=${code}&languageIsoCode=EN&validFrom=${ymd(from)}&validTo=${ymd(to)}`);
  return list
    .filter((h) => !group || h.nationwide || (h.groups || []).some((g) => g.code === group) || (h.subdivisions || []).some((s) => s.code === group))
    .map((h) => ({ name: nameOf(h), start: h.startDate, end: h.endDate, everywhere: !!h.nationwide, regions: [...(h.subdivisions || []), ...(h.groups || [])].map((s) => s.shortName || s.code) }));
}

/** Public holidays (days off for everyone) between two days: [{ name, date }]. */
export async function publicHolidays(code, from, to) {
  if (SCHOOL.has(code)) { // OpenHolidays knows this country well (Nager.Date also lists days that are not off for everyone)
    const list = await get(`${OH}/PublicHolidays?countryIsoCode=${code}&languageIsoCode=EN&validFrom=${ymd(from)}&validTo=${ymd(to)}`).catch(() => null);
    if (list) return list.filter((h) => h.nationwide).map((h) => ({ name: nameOf(h), date: h.startDate }));
  }
  const years = [], out = []; for (let y = from.getUTCFullYear(); y <= to.getUTCFullYear(); y++) years.push(y);
  for (const y of years) {
    const list = await get(`${NAGER}/PublicHolidays/${y}/${code}`).catch(() => []);
    for (const h of list) if ((!h.counties || !h.counties.length) && h.date >= ymd(from) && h.date <= ymd(to)) out.push({ name: h.name, date: h.date });
  }
  return out;
}

/** The owner's days off for the status: [name, first day, last day]. Flanders (Belgium, Dutch-speaking schools). */
export async function ownerDaysOff(now = new Date()) {
  const from = plus(now, -40), to = plus(now, 400);
  const school = await schoolHolidays('BE', from, to, 'BE-NL'), pub = await publicHolidays('BE', from, to);
  if (!school || !school.length) throw new Error('holidays: no school holidays came back');
  const word = { 'winter holidays': 'Christmas holiday', 'carnival holidays': 'Spring holiday', 'spring holidays': 'Easter holiday', 'all saints holidays': 'Autumn holiday', 'summer holidays': 'Summer holiday' };
  return [...school.filter((h) => !/^start of/i.test(h.name)).map((h) => [word[h.name.toLowerCase()] || h.name, h.start, h.end]), ...pub.map((p) => [p.name, p.date, p.date])];
}

const nice = (s) => new Date(`${s}T12:00:00Z`).toLocaleDateString('en-GB', { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long' });

/** Lines that answer "is it a holiday for me?" for one country (and one part of it, like 'BE-NL'). */
export async function holidayText(country, group, now = new Date()) {
  const today = ymd(now), lines = [];
  const [school, pub] = await Promise.all([
    schoolHolidays(country.code, plus(now, -60), plus(now, 120), group).catch(() => null),
    publicHolidays(country.code, now, plus(now, 365)).catch(() => []),
  ]);
  const off = pub.find((p) => p.date === today), nextPub = pub.find((p) => p.date > today);
  if (off) lines.push(`**Today is ${off.name}**: a public holiday in ${country.name}.`);
  if (school) {
    const nowOn = school.filter((h) => h.start <= today && h.end >= today && !/^start of/i.test(h.name));
    if (nowOn.length) for (const h of nowOn) {
      const where = h.everywhere || group || !h.regions.length ? '' : ` in ${h.regions.length > 8 ? `${h.regions.length} regions` : h.regions.join(', ')}`;
      lines.push(`**${h.name}${where}** until ${nice(h.end)}.`);
    }
    else {
      const next = school.filter((h) => h.start > today && !/^start of/i.test(h.name)).sort((a, b) => (a.start < b.start ? -1 : 1))[0];
      lines.push(`**No school holiday right now** in ${country.name}.${next ? ` Next: ${next.name}${next.everywhere || group || !next.regions.length ? '' : ` (${next.regions.length > 8 ? 'some regions' : next.regions.join(', ')})`}, from ${nice(next.start)}.` : ''}`);
    }
  } else lines.push(`We do not know the school holidays of ${country.name}: only the public holidays.`);
  if (!off && nextPub) lines.push(`Next public holiday: ${nextPub.name}, ${nice(nextPub.date)}.`);
  return lines;
}

// The countries of the member roles (discord/lang.mjs), for the list in #status that updates by itself.
export const WORLD = [
  ['🇧🇪', 'Belgium (Flanders)', 'BE', 'BE-NL'], ['🇧🇪', 'Belgium (Wallonia, Brussels FR)', 'BE', 'BE-FR'], ['🇳🇱', 'Netherlands', 'NL'], ['🇫🇷', 'France', 'FR'],
  ['🇩🇪', 'Germany', 'DE'], ['🇪🇸', 'Spain', 'ES'], ['🇮🇹', 'Italy', 'IT'], ['🇵🇹', 'Portugal', 'PT'], ['🇧🇷', 'Brazil', 'BR'], ['🇵🇱', 'Poland', 'PL'],
  ['🇹🇷', 'Türkiye', 'TR'], ['🇬🇧', 'United Kingdom', 'GB'], ['🇺🇸', 'United States', 'US'],
];
const short = (s) => new Date(`${s}T12:00:00Z`).toLocaleDateString('en-GB', { timeZone: 'UTC', day: 'numeric', month: 'short' });

/** One line per country: holiday or not, today. */
export async function worldLines(now = new Date()) {
  const today = ymd(now);
  return Promise.all(WORLD.map(async ([flag, name, code, group]) => {
    try {
      const [school, pub] = await Promise.all([schoolHolidays(code, plus(now, -60), plus(now, 1), group), publicHolidays(code, now, now)]);
      const off = pub.find((p) => p.date === today);
      const on = (school || []).filter((h) => h.start <= today && h.end >= today && !/^start of/i.test(h.name));
      if (on.length) {
        const h = on.sort((a, b) => b.regions.length - a.regions.length)[0], some = !h.everywhere && !group && h.regions.length;
        const hn = /^winter holidays$/i.test(h.name) && h.start.slice(5, 7) === '12' ? 'Christmas holidays' : h.name;
        return `${flag} **${name}**: ${hn}${some ? ' in some regions' : ''}, until ${short(h.end)}${off ? ` · today ${off.name}` : ''}`;
      }
      if (off) return `${flag} **${name}**: today ${off.name} (public holiday)`;
      return `${flag} **${name}**: ${school ? 'school as normal' : 'no public holiday today'}`;
    } catch { return `${flag} **${name}**: could not check right now`; }
  }));
}
