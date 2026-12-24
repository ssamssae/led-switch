#!/usr/bin/env python3
"""맥 앱에 든 라이브러리 표(THIRD-PARTY-NOTICES.md)가 실제로 담는 것과 같은지 본다.

사용: python3 build/check-mac-notices.py [--zip <OpenRGB 맥 zip>]...
저장소 글만으로 본다: mac/openrgb-mac.lock.json, mac/scripts/build-app.sh,
mac/Package.swift, mac/THIRD-PARTY-MAC.txt.
--zip 을 주거나 mac/build/cache 에 잠금 파일의 zip 이 있으면 그 안의 파일 목록과도 맞춘다.
종료값: 0 같음, 1 다름, 2 인자가 틀림(값 없는 --zip, 모르는 인자, 없는 파일).
"""
import hashlib
import json
import pathlib
import re
import sys
import zipfile

ROOT = pathlib.Path(__file__).resolve().parent.parent
HEADING = "## 맥 앱에 든 라이브러리"
PLUGINS = "imageformats plugins"
USAGE = "usage: check-mac-notices.py [--zip <file>]..."
fails = []


def read(rel):
    return (ROOT / rel).read_text(encoding="utf-8")


def names(cell):
    return frozenset(part.strip() for part in cell.split(",") if part.strip())


def section():
    """표가 든 절의 줄."""
    lines, inside = [], False
    for line in read("THIRD-PARTY-NOTICES.md").splitlines():
        if line.startswith("## "):
            if inside:
                break
            inside = line.startswith(HEADING)
        elif inside:
            lines.append(line)
    return lines


def table_rows(lines):
    """표의 줄: 든 파일 묶음 -> (이름, 판, 출처, 라이선스)."""
    rows = {}
    for line in lines:
        if not line.startswith("|"):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 5 or cells[0].startswith(("이름", "-")):
            continue
        if names(cells[4]) in rows:
            fails.append("duplicate row " + cells[4])
        rows[names(cells[4])] = tuple(cells[:4])
    return rows


def expected_rows(lock):
    """담는 것: 든 파일 묶음 -> (판 또는 None, 출처, 라이선스 또는 None)."""
    want = {names(",".join(b["file"] for b in lock["builds"])): (lock["version"], lock["source"], None)}
    lines = read("mac/THIRD-PARTY-MAC.txt").splitlines()
    qt = next(i for i, line in enumerate(lines) if re.fullmatch(r"Qt \d[\d.]*", line))
    qt_version = lines[qt].split()[1]
    start = next(i for i, line in enumerate(lines) if line.startswith("목록 / List"))
    for line in lines[qt:start]:
        found = re.fullmatch(r"- (.+?): (.+) — (https?://\S+)", line)
        if found:
            want[names(found.group(1))] = (qt_version, found.group(3), found.group(2))
    i = start + 1
    while i < len(lines) and not lines[i].startswith("====="):
        found = re.fullmatch(r"- (.+?): (.+)", lines[i])
        if found and i + 2 < len(lines):
            version = re.search(r" (\d+(?:\.\d+)+)$", found.group(1))
            want[names(lines[i + 1])] = (version.group(1) if version else None, lines[i + 2].strip(), found.group(2))
            i += 3
        else:
            i += 1
    return want


def zip_names(path, lock):
    """실제 zip 안의 Qt 모듈·dylib·imageformats 이름. 잠금 파일에 없는 zip 이면 None."""
    digest = hashlib.sha256(pathlib.Path(path).read_bytes()).hexdigest()
    if digest not in {b["sha256"] for b in lock["builds"]}:
        return None
    found = set()
    for name in zipfile.ZipFile(path).namelist():
        parts = name.split("/")
        if "Frameworks" in parts[:-1]:
            item = parts[parts.index("Frameworks") + 1]
            if item.endswith(".framework"):
                found.add(item[: -len(".framework")])
            elif item.endswith(".dylib"):
                found.add(item)
        elif "/PlugIns/imageformats/" in name and name.endswith(".dylib"):
            found.add(PLUGINS)
    return found


def zip_args(argv):
    """--zip 으로 받은 파일들. 인자가 틀리면 (None, 까닭)."""
    zips, i = [], 0
    while i < len(argv):
        if argv[i] == "--zip" and i + 1 < len(argv):
            value, i = argv[i + 1], i + 2
        elif argv[i] == "--zip":
            return None, "--zip needs a file"
        elif argv[i].startswith("--zip="):
            value, i = argv[i][len("--zip="):], i + 1
        else:
            return None, "unknown argument " + argv[i]
        if not pathlib.Path(value).is_file():
            return None, "no such zip file: " + value
        zips.append(value)
    return zips, None


def main(argv):
    zips, wrong = zip_args(argv)
    if wrong:
        print("NOTICES FAIL %s (%s)" % (wrong, USAGE))
        return 2
    lock = json.loads(read("mac/openrgb-mac.lock.json"))
    text = section()
    have, want = table_rows(text), expected_rows(lock)
    for build in lock["builds"]:
        if build["sha256"] not in "\n".join(text):
            fails.append("section does not name the lock sha256 of " + build["file"])
    if not have:
        fails.append("no table under " + HEADING.encode("unicode_escape").decode())
    for key in sorted(want.keys() - have.keys(), key=sorted):
        fails.append("no row for " + ", ".join(sorted(key)))
    for key in sorted(have.keys() - want.keys(), key=sorted):
        fails.append("row not in the Mac build sources: " + ", ".join(sorted(key)))
    for key in sorted(want.keys() & have.keys(), key=sorted):
        label = ", ".join(sorted(key))
        version, source, license_name = want[key]
        if version and not (have[key][1] + " ").startswith((version + " ", version + ".")):
            fails.append("version of %s must be %s" % (label, version))
        if have[key][2] != source:
            fails.append("source of %s must be %s" % (label, source))
        if license_name and have[key][3] != license_name:
            fails.append("license of %s must be %s" % (label, license_name))

    build = read("mac/scripts/build-app.sh")
    unzipped = set(re.findall(r"cache/([^\"/]+\.zip)", build))
    if unzipped != {b["file"] for b in lock["builds"]}:
        fails.append("build-app.sh unzips %s, not the lock files" % sorted(unzipped))
    sources = {row[2] for row in have.values()}
    for url in re.findall(r"\.package\(\s*url:\s*\"([^\"]+)\"", read("mac/Package.swift")):
        if url not in sources:
            fails.append("Package.swift dependency has no row: " + url)

    zips += [str(p) for p in (ROOT / "mac/build/cache" / b["file"] for b in lock["builds"]) if p.exists()]
    listed = set().union(*have.keys()) - {b["file"] for b in lock["builds"]} if have else set()
    for path in zips:
        inside = zip_names(path, lock)
        if inside is None:
            fails.append("zip is not in the lock: " + pathlib.Path(path).name)
            continue
        for name in sorted(inside - listed):
            fails.append("%s ships %s, no row" % (pathlib.Path(path).name, name))
        for name in sorted(listed - inside):
            fails.append("%s does not ship %s" % (pathlib.Path(path).name, name))

    for reason in fails:
        print("NOTICES FAIL " + reason)
    if fails:
        return 1
    print("NOTICES OK rows=%d zips=%d" % (len(have), len(zips)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
