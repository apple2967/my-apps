#!/usr/bin/env python3
"""새 버전을 목록(apps.ini)에 적고 서명한다.

사용법: MYAPPS_KEY=<비밀 열쇠 파일> python3 release.py <앱 이름> <exe 파일>
예:     MYAPPS_KEY=~/열쇠.pem python3 release.py study-timer 공부타이머.exe
목록만 손으로 고쳤을 때: MYAPPS_KEY=<비밀 열쇠 파일> python3 release.py sign

비밀 열쇠는 절대 이 저장소에 넣지 않는다. 앱들은 서명이 맞는 목록만 믿는다.

exe 안에 적힌 버전을 읽고 크기와 SHA-256을 계산해서 apps.ini의 그 앱 칸을 고친다.
exe는 files/<앱 이름>-<버전>.exe로 넣고, 바로 앞 버전 하나만 남기고 더 오래된 파일은 지운다.
그다음 바뀐 파일을 모두 커밋해서 main에 올리면 된다.
"""
import base64, hashlib, os, re, shutil, subprocess, sys, tempfile
from pathlib import Path

BASE = "https://raw.githubusercontent.com/apple2967/my-apps/main/files/{tag}.exe"


def text(data, key):
    i = data.find((key + "\0").encode("utf-16-le"))
    if i < 0:
        sys.exit(f"exe에 {key}가 없어요")
    s = data[i + 2 * len(key) + 2:i + 400].decode("utf-16-le", "ignore").lstrip("\0")
    return s.split("\0")[0]


MARK = "# sign "


def sign(ini="apps.ini"):
    key = os.environ.get("MYAPPS_KEY")
    if not key or not Path(key).expanduser().is_file():
        sys.exit("비밀 열쇠 파일이 없어요. MYAPPS_KEY에 위치를 적어 주세요")
    body = Path(ini).read_bytes().decode("utf-8").replace("\r\n", "\n")
    # 옛 서명 줄만 뺀다. 서명 뒤에 새 칸을 적었어도 지워지지 않게.
    body = re.sub(r"(?m)^# sign .*$\n?", "", body).strip("\n") + "\n"
    with tempfile.NamedTemporaryFile() as t:
        t.write(body.encode("utf-8"))
        t.flush()
        s = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(Path(key).expanduser()), t.name],
                           check=True, capture_output=True).stdout
    Path(ini).write_bytes((body + MARK + base64.b64encode(s).decode() + "\n").encode("utf-8"))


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
    sign(ini)
    Path(out).mkdir(exist_ok=True)
    shutil.copy(exe, Path(out) / f"{tag}.exe")
    old = [f for f in Path(out).glob("*.exe") if re.fullmatch(re.escape(app) + r"-[\d.]+\.exe", f.name)]
    old.sort(key=lambda f: [int(x) for x in f.stem[len(app) + 1:].split(".")])
    for f in old[:-2]:
        f.unlink()
    readme = Path(ini).with_name("README.md")
    if app == "study-timer" and readme.exists():     # 받기 링크를 새 파일로
        readme.write_text(re.sub(r"files/[\w-]+-[\d.]+\.exe", f"files/{tag}.exe", readme.read_text("utf-8")), "utf-8")
    print(tag)


if __name__ == "__main__":
    if sys.argv[1:] == ["sign"]:
        sign()
    elif len(sys.argv) == 3:
        main(*sys.argv[1:])
    else:
        sys.exit(__doc__)
