#!/usr/bin/env python3
"""Builds the release folders for both Workshop entries from one source state (KONZEPT 3.5, 15.8).

    python3 tools/package.py [--no-build]

Output (next to the repo, never inside it):
  ../_Release/HearthHarbor/   main mod: About, LoadFolders, Common, 1.5/1.6/1.7 (release DLLs, no test harness), LICENSE, README
  ../_Release/Silverline/     standalone bank: Hearth.Core.dll + Silverline.dll, bank/insurance defs, languages, textures;
                              its content folders load only when Hearth & Harbor is NOT active (IfModNotActive; an always-loaded stub texture keeps it non-empty), so with both
                              active every type exists exactly once.
Checks: identical SHA-256 of the shared DLLs and shared files in both packages; no Source/, no test harness in the DLLs;
no .github, github-only README block or ko-fi.com/jbmods in any shipped file (README is stripped in the copy);
no packaged file with a relative path longer than MAX_REL characters (1.2.1: on Windows the Workshop download of 1.2.0 failed on
translation paths of up to 326 characters and left a mod folder without About.xml).
"""
import hashlib, re, shutil, struct, subprocess, sys, zlib
from pathlib import Path

R = Path(__file__).resolve().parent.parent
import os
OUT = Path(os.environ.get("HH_RELEASE_OUT", R.parent / "_Release"))
MAIN, BANK = OUT / "HearthHarbor", OUT / "Silverline"
VERSIONS = ["1.5", "1.6", "1.7"]
BANK_DEF_DIRS = ["Core", "Bank", "Insurance", "Finance"]
BANK_LANG = ["HH_Bank.xml", "HH_Insurance.xml", "HH_Finance.xml", "HH_Research.xml", "HH_UI.xml", "HH_Scenario.xml", "HH_Settings.xml"]
# DefInjected: Silverline.* folders whole; generic folders filtered to bank defNames (written fresh, so outside the byte-identity check)
BANK_DEFINJ_PREFIX = ("SL_", "HH_Bank", "HH_Banking")
BANK_SND = ["HH/Bank", "HH/Insurance"]
# Longest relative path below the package folder (characters as Windows counts them, UTF-16 units). Steam puts about 80 characters
# in front ("C:\\Program Files (x86)\\Steam\\steamapps\\workshop\\downloads\\294100\\<id>\\"), Windows stops at 259.
MAX_REL = 140
BANK_TEX = ["UI/HH/Bank", "UI/HH/Insurance", "UI/HH/Finance", "Things/HH/Bank", "UI/HH/Core"]


GH_START, GH_END = "<!-- github-only:start", "<!-- github-only:end -->"
TEXT_EXT = {".md", ".markdown", ".txt", ".xml", ".yml", ".yaml", ".json", ".html", ".htm", ".bbcode", ".cfg", ".ini", ".csv", ".url", ".svg", ".rtf"}
MAX_TEXT, MAX_DLL = 2 * 1024 * 1024, 30 * 1024 * 1024
DONATION_ERR = ("ko-fi.com/jbmods", "mods.jberger.de/kofi", "github-only:start", "github-only:end")
DONATION_WARN = ("patreon.com", "paypal.me", "buymeacoffee.com", "github.com/sponsors", "liberapay.com")


def _split_lines(text: str):
    return re.findall(r"[^\r\n]*(?:\r\n|\n|\r)|[^\r\n]+", text)


def _eol(line: str) -> str:
    return line[len(line.rstrip("\r\n")):]


def strip_github_only(text: str, name: str) -> str:
    """str -> str. No marker: returned unchanged. Else every start..end block is cut (blank lines around it collapse to one blank
    line, none at the top), the line-ending style is kept and the result ends with exactly one line ending.
    Raises ValueError on start without end, end without start or a second start before an end."""
    lines = _split_lines(text)
    blocks, open_at = [], None
    for i, l in enumerate(lines):
        s = l.strip()
        if l.lstrip().startswith(GH_START):
            if open_at is not None:
                raise ValueError(f"{name}: second '{GH_START}' before '{GH_END}'")
            open_at = i
        elif s == GH_END:
            if open_at is None:
                raise ValueError(f"{name}: '{GH_END}' without a start marker")
            blocks.append((open_at, i)); open_at = None
    if open_at is not None:
        raise ValueError(f"{name}: '{GH_START}' without '{GH_END}'")
    if not blocks:
        return text
    nl = next((_eol(l) for l in lines if _eol(l)), "\n")
    out, pos = [], 0
    for a, b in blocks:
        seg = lines[pos:a]
        while out == [] and seg and not seg[0].strip():   # nothing kept yet: no leading blank line
            seg = seg[1:]
        if out:
            while seg and not seg[0].strip():
                seg = seg[1:]
        while seg and not seg[-1].strip():
            seg = seg[:-1]
        if out and seg:
            out.append(_eol(out[-1]) or nl)
        out += seg
        pos = b + 1
    seg = lines[pos:]
    while seg and not seg[0].strip():
        seg = seg[1:]
    while seg and not seg[-1].strip():
        seg = seg[:-1]
    if out and seg:
        out.append(_eol(out[-1]) or nl)
    out += seg
    if not out:
        return ""
    if not _eol(out[-1]):
        out[-1] += nl
    return "".join(out)


def ship_readme(src: Path, dst: Path):
    """Writes the shipped copy of the repo README (bytes identical when it has no marker); raises ValueError on a broken block."""
    raw = src.read_bytes()
    text = raw.decode("utf-8")
    stripped = strip_github_only(text, src.name)
    dst.write_bytes(raw if stripped is text else stripped.encode("utf-8"))


def _decode_text(data: bytes) -> str:
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return data.decode("utf-16", errors="replace")
    return data.decode("utf-8", errors="replace")


def check_no_donation(pkgs):
    """Ludeon EULA: no donation ads in a Workshop upload. Returns the list of error strings (empty = clean); warnings are printed."""
    errs = []
    for pkg in pkgs:
        for f in sorted(pkg.rglob("*")):
            rel = f.relative_to(pkg)
            tag = f"{pkg.name}/{rel.as_posix()}"
            if f.is_dir():
                if f.name.lower() in (".github", ".git"):
                    errs.append(f"{tag}: {f.name} directory must not be shipped")
                continue
            if f.suffix.lower() == ".dll":
                if f.stat().st_size <= MAX_DLL:
                    data = f.read_bytes().lower()   # ASCII letters only, so it folds case in ASCII and in UTF-16LE alike
                    if b"ko-fi.com" in data or "ko-fi.com".encode("utf-16-le") in data:
                        errs.append(f"{tag}: donation link compiled into a DLL ({f.name}): never inside the game")
                continue
            if (f.suffix and f.suffix.lower() not in TEXT_EXT) or f.stat().st_size > MAX_TEXT:
                continue
            txt = _decode_text(f.read_bytes()).lower()
            hit = False
            for bad in DONATION_ERR:
                if bad in txt:
                    hit = True
                    errs.append(f"{tag}: contains '{bad}' (donation link in a shipped file, Ludeon EULA)")
            if not hit and "ko-fi.com" in txt:
                print(f"WARNING {tag}: mentions ko-fi.com (fine for credits, check it is not our own appeal)")
            for host in DONATION_WARN:
                if host in txt:
                    print(f"WARNING {tag}: mentions {host} (fine for credits, check it is not our own appeal)")
    return errs


def drop_packages(why: str):
    """C1: deletes the two package folders this run wrote (only MAIN and BANK) and exits non-zero."""
    for p in (MAIN, BANK):
        shutil.rmtree(p, ignore_errors=True)
    sys.exit(f"{why}\nDeleted {MAIN} and {BANK} (nothing tainted is left behind).")


def sh(cmd):
    print("$", cmd)
    subprocess.run(cmd, shell=True, check=True, cwd=R)


def sha(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    if "--no-build" not in sys.argv:
        sh("Source/build.sh all")
    for v in VERSIONS:
        for dll in ("Hearth.Core.dll", "Silverline.dll", "Hearth.dll"):
            data = (R / v / "Assemblies" / dll).read_bytes()
            if b"HearthTestRunner" in data:
                sys.exit(f"{v}/{dll} contains the test harness – build without --tests")
    if OUT.exists():
        shutil.rmtree(MAIN, ignore_errors=True); shutil.rmtree(BANK, ignore_errors=True)
    OUT.mkdir(exist_ok=True)
    try:
        build_all()
    except ValueError as e:   # broken github-only block in the README
        drop_packages(f"README strip failed: {e}")


def build_all():

    # ---- main mod
    for d in ["About", "Common", "Compat"] + VERSIONS:   # Compat: translations of optional content, see tools/i18n/split_optional.py
        if (R / d).exists():
            shutil.copytree(R / d, MAIN / d, ignore=shutil.ignore_patterns("*.pdb", ".DS_Store", ".github", ".git", "Silverline_*"))
    for f in ["LoadFolders.xml", "LICENSE", "README.md", "CHANGELOG.md", "AGENTS.md", "CREDITS.md"]:
        if (R / f).exists():
            if f == "README.md":
                ship_readme(R / f, MAIN / f)   # copy only: the repo README keeps its GitHub-only Support block
            else:
                shutil.copy2(R / f, MAIN / f)

    # ---- standalone bank
    (BANK / "About").mkdir(parents=True)
    about = (R / "About" / "About.xml").read_text(encoding="utf-8")
    def must_sub(pat, repl, txt, what):
        out, n = re.subn(pat, lambda m: repl, txt, flags=re.S)
        if n != 1:
            sys.exit(f"Silverline About.xml: '{what}' matched {n} times (expected 1) - About/About.xml changed shape")
        return out
    about = must_sub(r"<name>.*?</name>", "<name>Silverline – Banking, Loans &amp; Insurance</name>", about, "name")
    if about.count("juliusberger00.hearthharbor") != 1:
        sys.exit("Silverline About.xml: packageId marker not found exactly once")
    about = about.replace("juliusberger00.hearthharbor", "juliusberger00.silverline")
    about = must_sub(r"<url>.*?</url>", "<url>https://github.com/jb-rimworld/hearth-harbor</url>", about, "url")
    about = must_sub(r"<description>.*?</description>", "<description>Silverline is the bank of Hearth &amp; Harbor as a standalone mod: accounts at six very different banks, deposits and withdrawals, ATMs and branches, interest, loans with a polite-then-not-so-polite collections ladder, and insurance by Clawback Mutual.\n\nAlready using Hearth &amp; Harbor? Then you do not need this mod – the bank is built in. If both are active, this one steps aside automatically.</description>", about, "description")
    about = must_sub(r"<loadBefore>.*?</loadBefore>", "", about, "loadBefore")
    # safe next to Hearth & Harbor: load after it so the (inactive) content folders and the stub resolve in a fixed order
    if about.count("<loadAfter>") != 1:
        sys.exit("Silverline About.xml: <loadAfter> block not found exactly once")
    about = about.replace("<loadAfter>", "<loadAfter>\n    <li>juliusberger00.hearthharbor</li>", 1)
    about = re.sub(r"<incompatibleWith>.*?</incompatibleWith>", "", about, flags=re.S)   # optional: H&H no longer declares one (takeover dialog instead)
    for need in ("<packageId>juliusberger00.silverline</packageId>", "<li>juliusberger00.hearthharbor</li>", "steps aside automatically"):
        if need not in about:
            sys.exit(f"Silverline About.xml: missing {need}")
    if "<loadBefore>" in about or "<incompatibleWith>" in about or about.count("Orion.Hospitality") != 0:
        sys.exit("Silverline About.xml: loadBefore/incompatibleWith not removed")
    (BANK / "About" / "About.xml").write_text(about, encoding="utf-8")
    for extra in ["Preview.png", "ModIcon.png"]:   # ModIcon: mod list / mod settings icon (F34, 1.1.0)
        src = R / "About" / ("Silverline_" + extra)
        if src.exists():
            shutil.copy2(src, BANK / "About" / extra)
    if (R / "About" / "Silverline_PublishedFileId.txt").exists():
        shutil.copy2(R / "About" / "Silverline_PublishedFileId.txt", BANK / "About" / "PublishedFileId.txt")
    # Always-loaded stub: with Hearth & Harbor active every other content folder is skipped, and RimWorld would log
    # "did not load any content" (red error). One tiny texture under a Silverline-only path counts as content.
    stub = BANK / "Content" / "Always" / "Textures" / "Silverline" / "Stub.png"
    stub.parent.mkdir(parents=True)
    def chunk(t, d):
        c = struct.pack(">I", len(d)) + t + d
        return c + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    stub.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 1, 1, 8, 6, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(b"\x00\x00\x00\x00\x00")) + chunk(b"IEND", b""))
    C = BANK / "Content" / "Common"
    for d in BANK_DEF_DIRS:
        if (R / "Common" / "Defs" / d).exists():
            shutil.copytree(R / "Common" / "Defs" / d, C / "Defs" / d)
    # defs the bank package really ships: a translation is only taken along when its def is (1.1.1: the prefix alone also took
    # HH_BankFeeFactor, a stat of the DLC folder, and every language but English then reported two load errors)
    bank_defs = set()
    for xf in (C / "Defs").rglob("*.xml"):
        bank_defs.update(re.findall(r"<defName>\s*([^<\s]+)\s*</defName>", xf.read_text(encoding="utf-8")))

    def copy_languages(src_root: Path, dst_root: Path, keyed: bool):
        """Languages of one load folder (Common, or Compat/<slug>: translations of content that needs a DLC or another mod)."""
        for lang in sorted(src_root.iterdir()):
            if keyed:
                for f in BANK_LANG:
                    src = lang / "Keyed" / f
                    if src.exists():
                        (dst_root / lang.name / "Keyed").mkdir(parents=True, exist_ok=True)
                        shutil.copy2(src, dst_root / lang.name / "Keyed" / f)
            di = lang / "DefInjected"
            if not di.is_dir():
                continue
            for sub in sorted(di.iterdir()):
                if not sub.is_dir():
                    continue
                dst = dst_root / lang.name / "DefInjected" / sub.name
                if sub.name.startswith("Silverline."):
                    shutil.copytree(sub, dst)
                    continue
                for xf in sorted(sub.glob("*.xml")):
                    txt = xf.read_text(encoding="utf-8")
                    keep = [m.group(0) for m in re.finditer(r"^\s*<([A-Za-z0-9_]+)\.[^>]*>.*?</\1\.[^>]*>\s*$", txt, flags=re.M | re.S)
                            if m.group(1).startswith(BANK_DEFINJ_PREFIX) and m.group(1) in bank_defs]
                    if keep:
                        dst.mkdir(parents=True, exist_ok=True)
                        (dst / xf.name).write_text('<?xml version="1.0" encoding="utf-8"?>\n<LanguageData>\n' + "\n".join(k.rstrip() for k in keep) + "\n</LanguageData>\n", encoding="utf-8")

    copy_languages(R / "Common" / "Languages", C / "Languages", keyed=True)
    compat = []   # [(folder name, package ids)] of the conditional folders that hold something for the bank
    # the package ids of a Compat folder come from the main LoadFolders.xml (folder names are short slugs since 1.2.1, see split_optional.py)
    ids_of = {}
    for m in re.finditer(r'<li IfModActive="([^"]+)">Compat/([^<]+)</li>', (R / "LoadFolders.xml").read_text(encoding="utf-8")):
        if ids_of.setdefault(m.group(2), m.group(1)) != m.group(1):
            sys.exit(f"LoadFolders.xml: Compat/{m.group(2)} has different IfModActive values")
    for cf in sorted((R / "Compat").iterdir()) if (R / "Compat").exists() else []:
        if (cf / "Languages").is_dir():
            if cf.name not in ids_of:
                sys.exit(f"Compat/{cf.name} is not in LoadFolders.xml (run tools/i18n/split_optional.py)")
            dst = BANK / "Content" / "Compat" / cf.name / "Languages"
            copy_languages(cf / "Languages", dst, keyed=False)
            if dst.exists():
                compat.append((cf.name, ids_of[cf.name]))
    lf = ['<?xml version="1.0" encoding="utf-8"?>', "<loadFolders>"]
    for v in VERSIONS:
        lf.append(f"  <v{v}>")
        lf += ["    <li>/</li>", "    <li>Content/Always</li>", '    <li IfModNotActive="juliusberger00.hearthharbor">Content/Common</li>',
               f'    <li IfModNotActive="juliusberger00.hearthharbor">Content/{v}</li>']
        lf += [f'    <li IfModActive="{ids}" IfModNotActive="juliusberger00.hearthharbor">Content/Compat/{name}</li>' for name, ids in compat]
        lf.append(f"  </v{v}>")
    lf.append("</loadFolders>")
    (BANK / "LoadFolders.xml").write_text("\n".join(lf) + "\n", encoding="utf-8")
    for t in BANK_TEX:
        if (R / "Common" / "Textures" / t).exists():
            shutil.copytree(R / "Common" / "Textures" / t, C / "Textures" / t)
    # bank and insurance sounds (1.1.0): the Bank/Insurance SoundDefs point to these clips
    for snd in BANK_SND:
        if (R / "Common" / "Sounds" / snd).exists():
            shutil.copytree(R / "Common" / "Sounds" / snd, C / "Sounds" / snd)
    for v in VERSIONS:
        (BANK / "Content" / v / "Assemblies").mkdir(parents=True)
        for dll in ("Hearth.Core.dll", "Silverline.dll"):
            shutil.copy2(R / v / "Assemblies" / dll, BANK / "Content" / v / "Assemblies" / dll)
    shutil.copy2(R / "LICENSE", BANK / "LICENSE"); shutil.copy2(R / "CREDITS.md", BANK / "CREDITS.md")
    if (R / "CHANGELOG.md").exists():
        shutil.copy2(R / "CHANGELOG.md", BANK / "CHANGELOG.md")

    # ---- no donation links / .github in anything shipped (hard requirement, Ludeon EULA)
    errs = check_no_donation((MAIN, BANK))
    if errs:
        drop_packages("Donation check failed:\n" + "\n".join("  " + e for e in errs[:20]))

    # ---- byte identity
    bad = []
    for v in VERSIONS:
        for dll in ("Hearth.Core.dll", "Silverline.dll"):
            if sha(MAIN / v / "Assemblies" / dll) != sha(BANK / "Content" / v / "Assemblies" / dll):
                bad.append(f"{v}/{dll}")
    shared = list((BANK / "Content" / "Common").rglob("*")) + list((BANK / "Content" / "Compat").rglob("*"))
    for f in shared:
        if f.is_file() and not ("DefInjected" in f.parts and not any(p.startswith("Silverline.") for p in f.parts)):
            rel = f.relative_to(BANK / "Content")
            if not (MAIN / rel).exists() or sha(MAIN / rel) != sha(f):
                bad.append(str(rel))
    if bad:
        sys.exit("Byte identity broken: " + ", ".join(bad[:20]))

    # ---- path length (Windows MAX_PATH with the Steam folder in front)
    longest = []
    for pkg in (MAIN, BANK):
        for f in pkg.rglob("*"):
            if f.is_file():
                rel = f.relative_to(pkg).as_posix()
                longest.append((len(rel.encode("utf-16-le")) // 2, pkg.name, rel))
    longest.sort(reverse=True)
    too_long = [x for x in longest if x[0] > MAX_REL]
    if too_long:
        sys.exit(f"{len(too_long)} packaged paths longer than {MAX_REL} characters (Windows cannot install them from the Workshop):\n"
                 + "\n".join(f"  {n}  {pkg}/{rel}" for n, pkg, rel in too_long[:20]))
    for pkg in (MAIN, BANK):
        n, _, rel = next(x for x in longest if x[1] == pkg.name)
        print(f"longest path in {pkg.name}: {n} characters (limit {MAX_REL})  {rel}")
    n_main = sum(1 for _ in MAIN.rglob("*") if _.is_file())
    n_bank = sum(1 for _ in BANK.rglob("*") if _.is_file())
    print(f"OK  {MAIN} ({n_main} files)  {BANK} ({n_bank} files)  – shared files byte-identical")


if __name__ == "__main__":
    main()
