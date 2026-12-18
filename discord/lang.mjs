// Where members are from, and the language the "In my language" button translates to (used by sync.mjs and the Worker).
// Each country is a role that members pick in the onboarding questions (or the first time they click the button).
// [flag, name of the role, language for the AI]
export const COUNTRIES = [
  ['🇬🇧', 'UK / USA', 'English'], ['🇧🇪', 'België (Nederlands)', 'Dutch'], ['🇧🇪', 'Belgique (Français)', 'French'], ['🇳🇱', 'Nederland', 'Dutch'],
  ['🇫🇷', 'France', 'French'], ['🇩🇪', 'Deutschland', 'German'], ['🇪🇸', 'España', 'Spanish'], ['🇮🇹', 'Italia', 'Italian'],
  ['🇵🇹', 'Portugal / Brasil', 'Portuguese'], ['🇵🇱', 'Polska', 'Polish'], ['🇹🇷', 'Türkiye', 'Turkish'], ['🌍', 'Somewhere else', 'English'],
]; // at most 12: Discord allows no more options in one question
/** Roles of an older list: renamed to their new name, or removed when nobody has them. */
export const OLD_ROLES = { '🇬🇧 | United Kingdom': '🇬🇧 | UK / USA', '🇵🇹 | Portugal': '🇵🇹 | Portugal / Brasil', '🇺🇸 | United States': null, '🇧🇷 | Brasil': null };
export const countryRole = (c) => `${c[0]} | ${c[1]}`;
export const TRANSLATE_ROLE = '🌐 | Translate', ENGLISH_ROLE = '📖 | English';
/** The language of a member from the names of their roles (null: no country picked yet). */
export function languageOf(roleNames) {
  for (const c of COUNTRIES) if (roleNames.includes(countryRole(c))) return c[2];
  return null;
}
export const QUESTIONS = {
  country: { title: 'Where are you from?', options: COUNTRIES.map((c) => ({ emoji: c[0], title: c[1], role: countryRole(c) })) },
  language: { title: 'Read the server in your language?', options: [
    { emoji: '🌐', title: 'Translate into my language', description: 'Click "In my language" under any post', role: TRANSLATE_ROLE },
    { emoji: '📖', title: 'Keep English (original)', description: 'Everything stays as it is', role: ENGLISH_ROLE },
  ] },
};
