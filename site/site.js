// Quillion website: shared by every page.
const $ = (s) => document.querySelector(s), $$ = (s) => [...document.querySelectorAll(s)];

// ---------- top bar + phone menu
const bar = $('.top'), menu = $('.menu'), links = $('.links');
const onScroll = () => bar.classList.toggle('scrolled', scrollY > 8);
addEventListener('scroll', onScroll, { passive: true }); onScroll();
const openMenu = (on) => { links.classList.toggle('open', on); menu.setAttribute('aria-expanded', on); };
menu.addEventListener('click', () => openMenu(!links.classList.contains('open')));
links.addEventListener('click', () => openMenu(false));
addEventListener('keydown', (e) => { if (e.key === 'Escape' && links.classList.contains('open')) { openMenu(false); menu.focus(); } });

// ---------- smooth scrolling: the mouse wheel and the menu glide
let target = scrollY, current = scrollY, gliding = false;
const maxY = () => document.documentElement.scrollHeight - innerHeight;
function glide() {
  current += (target - current) * 0.12;
  if (Math.abs(target - current) < 0.5) { current = target; gliding = false; }
  scrollTo(0, current);
  if (gliding) requestAnimationFrame(glide);
}
function glideTo(y) { target = Math.max(0, Math.min(maxY(), y)); if (!gliding) { current = scrollY; gliding = true; requestAnimationFrame(glide); } }
if (matchMedia('(pointer: fine)').matches) addEventListener('wheel', (e) => {
  if (e.ctrlKey || e.defaultPrevented || Math.abs(e.deltaX) > Math.abs(e.deltaY)) return;
  e.preventDefault();
  if (!gliding) target = scrollY;
  glideTo(target + e.deltaY * (e.deltaMode === 1 ? 32 : e.deltaMode === 2 ? innerHeight : 1));
}, { passive: false });
addEventListener('scroll', () => { if (!gliding) target = current = scrollY; }, { passive: true });
$$('a[href^="#"]').forEach((a) => a.addEventListener('click', (e) => {
  const el = $(a.getAttribute('href')); if (!el) return;
  e.preventDefault(); glideTo(el.getBoundingClientRect().top + scrollY - 64);
  history.replaceState(null, '', a.getAttribute('href'));
  if (a.classList.contains('skip')) { el.tabIndex = -1; el.focus({ preventScroll: true }); }
}));

// ---------- things rise once when they come into view
const seen = new IntersectionObserver((es) => es.forEach((e) => { if (e.isIntersecting) { e.target.classList.add('in'); seen.unobserve(e.target); } }), { rootMargin: '0px 0px -8% 0px' });
const watch = () => $$('.r:not(.in)').forEach((el) => seen.observe(el));
watch();

// ---------- the frame time line: every frame on the left stutters, on the right they come out even
const rnd = (i) => { const x = Math.sin(i * 127.1 + 11.7) * 43758.5453; return x - Math.floor(x); };
$$('canvas[data-line]').forEach((cv) => {
  const kind = cv.dataset.line, g = cv.getContext('2d'), accent = getComputedStyle(document.documentElement).getPropertyValue('--accent');
  let on = false, last = 0;
  const draw = (ms) => {
    const w = cv.clientWidth, h = cv.clientHeight, r = Math.min(devicePixelRatio || 1, 2); if (!w) return;
    if (cv.width !== Math.round(w * r) || cv.height !== Math.round(h * r)) { cv.width = Math.round(w * r); cv.height = Math.round(h * r); }
    g.setTransform(r, 0, 0, r, 0, 0); g.clearRect(0, 0, w, h);
    const step = w < 600 ? 7 : 11, base = h - 16, shift = ms * 0.024, first = Math.floor(shift / step), off = shift - first * step, grow = Math.min(1, ms / 900);
    g.beginPath();
    for (let n = -1; n * step <= w + step * 2; n++) {
      const x = n * step + off, a = rnd(n - first), b = rnd((n - first) * 3 + 5);
      let k = kind === 'calm' ? 0 : kind === 'lost' ? Math.max(0, 1 - Math.abs(x - w / 2) / (w * .1)) : Math.max(0, 1 - x / (w * .66));
      const y = base - ((a > .62 ? Math.pow(b, 1.6) * (h - 32) : b * 16) * k + 3 * Math.sin((x - shift) / 40)) * grow;
      n === -1 ? g.moveTo(x, y) : g.lineTo(x, y);
    }
    g.strokeStyle = accent; g.lineWidth = 1.5; g.lineJoin = 'round'; g.stroke();
  };
  const start = performance.now();
  const loop = (now) => { if (!on) return; if (now - last > 32) { last = now; draw(window.__t ?? now - start); } requestAnimationFrame(loop); };
  new IntersectionObserver(([e]) => { const was = on; on = e.isIntersecting; if (on && !was) requestAnimationFrame(loop); }).observe(cv);
  addEventListener('resize', () => draw(performance.now() - start)); draw(1000);
});

// ---------- live from GitHub: versions and downloads (the download buttons follow the latest release by themselves)
const gh = (path) => fetch('https://api.github.com/repos/rhenoboy/quillion/releases' + path).then((r) => r.ok ? r.json() : Promise.reject());
// cur: the version you get with the download buttons. After a bad version that can be an older one than rels[0]
const releases = Promise.all([gh('?per_page=100'), gh('/latest').catch(() => null)]).then(([all, latest]) => {
  const rels = all.filter((r) => !r.draft);
  if (!rels.length) return Promise.reject();
  return { rels, cur: latest || rels[0], total: rels.reduce((n, r) => n + r.assets.reduce((m, a) => m + a.download_count, 0), 0) };
});
const day = (d) => new Date(d).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });
