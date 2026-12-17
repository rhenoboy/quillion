"""Makes site/apps.json for Quillion's installer: for every app in apps.txt the newest download of the maker, with its checksum.
The facts come from the public list of Microsoft (github.com/microsoft/winget-pkgs); Quillion does not need winget or the Store.
    python3 store/build.py site/apps.json"""
import io, json, re, sqlite3, sys, tempfile, os, time, urllib.error, urllib.request, zipfile
from concurrent.futures import ThreadPoolExecutor
import yaml

HERE = os.path.dirname(os.path.abspath(__file__)); UA = {"User-Agent": "Quillion"}
def get(url, head=None, tries=3):
    for n in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={**UA, **(head or {})}), timeout=40) as r: return r.read()
        except Exception:
            if n == tries - 1: raise
            time.sleep(1 + n * 2)

def answers(url):
    """The download still exists and is a program. Gives its size back (0 = the server does not say)."""
    with urllib.request.urlopen(urllib.request.Request(url, headers={**UA, "Range": "bytes=0-7"}), timeout=30) as r:
        b = r.read(8); size = (r.headers.get("Content-Range") or "").split("/")[-1] if r.status == 206 else r.headers.get("Content-Length") or ""
        assert r.url.startswith("https://"), "the download goes to http"
        assert b[:2] in (b"MZ", b"PK") or b[:4] == b"\xd0\xcf\x11\xe0", "the download is not a program"
        return int(size) if size.isdigit() else 0

def parse():
    cat, out = None, []
    for line in io.open(os.path.join(HERE, "apps.txt"), encoding="utf-8"):
        line = line.strip()
        if not line or line[0] == "#": continue
        if line[0] == "[": cat = line[1:-1]; continue
        name, where, what, *signer = [x.strip() for x in line.split(" | ")]; out.append((cat, name, where, what, signer[0] if signer else None))
    names = [x[1] for x in out]; assert len(set(names)) == len(names), "a name is in the list twice"
    return out

INSTALLER_ANYWAY = {"Roblox.Roblox"}  # listed as a loose program, but it installs itself
SILENT = {"nullsoft": "/S", "inno": "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", "burn": "/quiet /norestart", "msi": "/qn /norestart", "wix": "/qn /norestart"}
def winget(db, id):
    row = db.get(id.lower())
    if not row: raise Exception("not in the public list")
    id, ver = row; base = f"https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/{id[0].lower()}/{id.replace('.', '/')}/{ver}/"
    m = yaml.safe_load(get(f"{base}{urllib.request.quote(id)}.installer.yaml").decode("utf-8-sig"))
    best = None
    for i in m["Installers"]:
        f = lambda k, d=None: i.get(k, m.get(k, d))
        kind, arch, scope, loc = f("InstallerType", ""), i.get("Architecture"), f("Scope"), i.get("InstallerLocale", m.get("InstallerLocale")) or "en-US"
        inner = None
        if kind == "zip":  # the installer is packed in a zip
            kind, files = f("NestedInstallerType"), f("NestedInstallerFiles") or []
            if len(files) != 1 or ".." in files[0]["RelativeFilePath"]: continue
            inner = files[0]["RelativeFilePath"].replace("\\", "/")
        if kind == "portable" and id in INSTALLER_ANYWAY: kind = "exe"
        if kind not in ("exe", "nullsoft", "inno", "msi", "wix", "burn") or arch not in ("x64", "x86", "neutral"): continue
        low = f("MinimumOSVersion")
        score = (loc.lower().startswith("en"), scope == "user", {"x64": 2, "neutral": 1, "x86": 0}[arch], loc.lower() == "en-us")
        if best and score <= best[0]: continue
        sw = {**(m.get("InstallerSwitches") or {}), **(i.get("InstallerSwitches") or {})}
        args = sw.get("Silent") or sw.get("SilentWithProgress") or SILENT.get(kind, ""); quiet = bool(args)
        if f("InstallLocationRequired"): quiet, args = False, ""  # it wants to ask you where
        elif sw.get("Custom"): args = (args + " " + sw["Custom"]).strip()
        arp = [a.get("DisplayName") for a in (i.get("AppsAndFeaturesEntries") or m.get("AppsAndFeaturesEntries") or []) if a.get("DisplayName")]
        codes = [c for c in [i.get("ProductCode", m.get("ProductCode"))] + [a.get("ProductCode") for a in (i.get("AppsAndFeaturesEntries") or m.get("AppsAndFeaturesEntries") or [])] if c]
        best = (score, dict(url=i["InstallerUrl"].replace(" ", "%20"), sha=i["InstallerSha256"].lower(), kind="msi" if kind in ("msi", "wix") else "exe", args=args, quiet=quiet,
                scope=scope, admin=f("ElevationRequirement") == "elevationRequired", ver=str(ver), found=sorted(set(arp)), codes=sorted(set(codes)), ok=[c for c in (f("InstallerSuccessCodes") or []) if isinstance(c, int)], inner=inner))
    if not best: raise Exception("no normal installer, only " + ", ".join(sorted({str(i.get("InstallerType", m.get("InstallerType"))) for i in m["Installers"]})))
    return best[1]

def github(where):
    _, repo, pattern, args = where.split(":", 3); tok = os.environ.get("GH_TOKEN")
    rel = json.loads(get(f"https://api.github.com/repos/{repo}/releases/latest", {"Authorization": "Bearer " + tok} if tok else None))
    a = next(x for x in rel["assets"] if re.fullmatch(pattern, x["name"]) and (x.get("digest") or "").startswith("sha256:"))
    return dict(url=a["browser_download_url"], sha=a["digest"][7:].lower(), kind="exe", args=args, quiet=True, scope="user", admin=False, ver=re.sub(r"^\D*", "", rel["tag_name"]), found=[], codes=[], ok=[], inner=None)

def main(target):
    old = {}  # the list that is online now, else the one in the repository
    for load in (lambda: json.load(io.open(target, encoding="utf-8")), lambda: json.loads(get("https://quillion-optimizer.pages.dev/apps.json", tries=1))):
        try: old.update({x["name"]: x for x in load()["apps"]})
        except Exception: pass
    z = zipfile.ZipFile(io.BytesIO(get("https://cdn.winget.microsoft.com/cache/source2.msix"))); t = tempfile.NamedTemporaryFile(delete=False); t.write(z.read("Public/index.db")); t.close()
    c = sqlite3.connect(t.name); db = {r[0].lower(): r for r in c.execute("select id, latest_version from packages")}; c.close(); os.unlink(t.name)
    def one(x):
        cat, name, where, what, signer = x; base = dict(name=name, cat=cat, what=what)
        try:
            if where.startswith("steam:"): return {**base, "steam": int(where[6:])}, None
            if where.startswith("epic:"): return {**base, "epic": where[5:]}, None
            d = github(where) if where.startswith("github:") else winget(db, where)
            assert d["url"].startswith("https://") and re.fullmatch("[0-9a-f]{64}", d["sha"]), "odd address or checksum: " + d["url"]
            d = {k: v for k, v in d.items() if v not in (None, [], "")}
            if signer: d["signer"] = signer  # the maker changes this file without a new address: then its signature has to fit
            d["size"] = answers(d["url"]); return {**base, **d}, None
        except Exception as e:
            gone = isinstance(e, urllib.error.HTTPError) and e.code in (404, 410)
            if isinstance(e, (OSError, TimeoutError)) and not gone and name in old: return {**old[name], **base}, f"{name}: {e} (kept the one of last time)"  # a hiccup on the way, not the app
            return None, f"{name}: {e}"  # better not in the list than a button that fails
    with ThreadPoolExecutor(12) as p: res = list(p.map(one, parse()))
    apps = [a for a, _ in res if a]; bad = [b for _, b in res if b]
    for b in bad: print("PROBLEM", b)
    print(len(apps), "apps,", len(bad), "problems")
    assert len(apps) > 100, "too few apps, something is wrong"
    io.open(target, "w", encoding="utf-8", newline="\n").write('{"v":1,"made":"' + time.strftime("%Y-%m-%d") + '","apps":[\n' + ",\n".join(json.dumps(a, ensure_ascii=False, separators=(",", ":")) for a in apps) + "\n]}\n")

if __name__ == "__main__": main(sys.argv[1])
