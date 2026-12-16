"""Only export approved files. Do not copy build/ or publisher credentials."""
import hashlib
import io
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
DIST = ROOT / "dist"
PAK = DIST / "CombatTempo2_715df446-b9fc-478f-be96-184cbd675912.pak"
ZIP = DIST / "CombatTempo-DOSEE-2.0.0-preview.zip"
EXE = ROOT / "build" / "CombatTempo2.exe"


def digest(data):
    return hashlib.sha256(data).hexdigest()


def windows(text):
    return text.replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8-sig")


def payload():
    setup = (ROOT / "tools/Setup.ps1").read_text("utf-8-sig")
    setup = setup.replace("@@PAK@@", PAK.name).replace("@@PAK_SHA@@", digest(PAK.read_bytes()))
    setup = setup.replace("@@EXE_SHA@@", digest(EXE.read_bytes()))
    files = {
        PAK.name: PAK.read_bytes(), EXE.name: EXE.read_bytes(),
        "使用说明.txt": windows((ROOT / "使用说明.txt").read_text("utf-8-sig")),
        "Setup.ps1": windows(setup)
    }
    for action in ("Install", "Check", "Uninstall"):
        cmd = ['@echo off','setlocal',
               r'"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File "%~dp0Setup.ps1" -Action ' + action,
               'set "result=%errorlevel%"','pause','exit /b %result%','']
        files[action+".cmd"] = "\r\n".join(cmd).encode("ascii")
    return files


def archive(files):
    buf = io.BytesIO()
    with ZipFile(buf, "w") as target:
        for name, data in sorted(files.items()):
            item = ZipInfo(name, (2026,12,16,0,0,0))
            item.create_system = 0
            item.external_attr = 0x20
            target.writestr(item, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    return buf.getvalue()


if __name__ == "__main__":
    files = payload()
    portable = DIST / "portable"
    portable.mkdir(exist_ok=True, parents=True)
    for name, data in files.items():
        (portable / name).write_bytes(data)
    # Separate staging area. Never put executables, scripts for Windows or
    # other output from the portable build into the Workshop payload.
    workshop = DIST / "WorkshopCandidate"
    workshop.mkdir(exist_ok=True)
    if any(p.name != PAK.name for p in workshop.iterdir()):
        raise SystemExit("Unexpected files in WorkshopCandidate. Inspect staging directory.")
    (workshop / PAK.name).write_bytes(files[PAK.name])
    release = archive(files)
    ZIP.write_bytes(release)
    line = digest(release) + "  " + ZIP.name
    Path(str(ZIP)+".sha256").write_text(line + "\n", encoding="ascii")
    print(line, len(release), "bytes")
