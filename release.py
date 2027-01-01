#!/usr/bin/env python3
"""새 버전을 목록(apps.ini)에 적는다.

사용법: python3 release.py <앱 이름> <exe 파일>
예:     python3 release.py study-timer 공부타이머.exe

exe 안에 적힌 버전을 읽고 크기와 SHA-256을 계산해서 apps.ini의 그 앱 칸을 고친다.
exe는 GitHub Releases에 <앱 이름>-<버전> 태그로, <앱 이름>-<버전>.exe 이름으로 올린다.
exe를 먼저 올리고 apps.ini를 나중에 올려야 한다.
"""
import hashlib, re, shutil, sys
from pathlib import Path

BASE = "https://github.com/apple2967/my-apps/releases/download/{tag}/{tag}.exe"


def text(data, key):
    i = data.find((key + "\0").encode("utf-16-le"))
    if i < 0:
        sys.exit(f"exe에 {key}가 없어요")
    s = data[i + 2 * len(key) + 2:i + 400].decode("utf-16-le", "ignore").lstrip("\0")
    return s.split("\0")[0]


def main(app, exe, base=BASE, ini="apps.ini", out="dist"):
    data = Path(exe).read_bytes()
    version = ".".join(text(data, "FileVersion").split(".")[:2])
    tag = f"{app}-{version}"
    new = {"version": version, "sha256": hashlib.sha256(data).hexdigest(), "size": str(len(data)),
           "internal": text(data, "InternalName"), "url": base.format(tag=tag)}
    lines, inside, found = Path(ini).read_text("utf-8").split("\n"), False, False
    for n, l in enumerate(lines):
        if re.fullmatch(r"\[.+\]", l.strip()):
            inside = l.strip() == f"[{app}]"
            found |= inside
        elif inside and "=" in l:
            k = l.split("=")[0].strip()
            if k == "version" and [int(x) for x in version.split(".")] < [int(x) for x in l.split("=")[1].strip().split(".")]:
                sys.exit("목록에 있는 것보다 낮은 버전이에요")
            if k in new:
                lines[n] = f"{k}={new.pop(k)}"
    if not found or new:
        sys.exit(f"apps.ini에 [{app}] 칸이나 항목이 없어요: {', '.join(new)}")
    Path(ini).write_text("\n".join(lines), "utf-8")
    Path(out).mkdir(exist_ok=True)
    shutil.copy(exe, Path(out) / f"{tag}.exe")
    print(tag)


if __name__ == "__main__":
    main(*sys.argv[1:])
