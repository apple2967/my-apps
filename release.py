#!/usr/bin/env python3
"""새 버전을 목록(apps.ini)에 적는다.

사용법: python3 release.py <앱 이름> <exe 파일>
예:     python3 release.py study-timer 공부타이머.exe

exe 안에 적힌 버전을 읽고 크기와 SHA-256을 계산해서 apps.ini의 그 앱 칸을 고친다.
exe는 files/<앱 이름>-<버전>.exe로 넣고, 바로 앞 버전 하나만 남기고 더 오래된 파일은 지운다.
그다음 바뀐 파일을 모두 커밋해서 main에 올리면 된다.
"""
import hashlib, re, shutil, sys
from pathlib import Path

BASE = "https://raw.githubusercontent.com/apple2967/my-apps/main/files/{tag}.exe"


def text(data, key):
    i = data.find((key + "\0").encode("utf-16-le"))
    if i < 0:
        sys.exit(f"exe에 {key}가 없어요")
    s = data[i + 2 * len(key) + 2:i + 400].decode("utf-16-le", "ignore").lstrip("\0")
    return s.split("\0")[0]


def main(app, exe, base=BASE, ini="apps.ini", out="files"):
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
    old = [f for f in Path(out).glob("*.exe") if re.fullmatch(re.escape(app) + r"-[\d.]+\.exe", f.name)]
    old.sort(key=lambda f: [int(x) for x in f.stem[len(app) + 1:].split(".")])
    for f in old[:-2]:
        f.unlink()
    readme = Path(ini).with_name("README.md")
    if app == "my-apps" and readme.exists():     # 받기 링크를 새 파일로
        readme.write_text(re.sub(r"files/my-apps-[\d.]+\.exe", f"files/{tag}.exe", readme.read_text("utf-8")), "utf-8")
    print(tag)


if __name__ == "__main__":
    main(*sys.argv[1:])
