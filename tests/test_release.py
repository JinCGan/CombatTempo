"""Verify the archive, exercise the Windows installer against a throwaway Documents."""
import hashlib
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import package as pkg


def test():
    expected = {"Install.cmd", "Uninstall.cmd", "Check.cmd", "Setup.ps1", "使用说明.txt",
                "CombatTempo2.exe", pkg.PAK.name}
    assert pkg.archive(pkg.payload()) == pkg.ZIP.read_bytes()
    stage = pkg.DIST / "WorkshopCandidate"
    assert [p.name for p in stage.iterdir()] == [pkg.PAK.name]
    assert (stage/pkg.PAK.name).read_bytes() == pkg.PAK.read_bytes()
    print("PASS Workshop staging area contains only the matching PAK")
    sha = pkg.digest(pkg.ZIP.read_bytes())
    assert Path(str(pkg.ZIP)+".sha256").read_text("ascii").strip() == sha+"  "+pkg.ZIP.name
    with tempfile.TemporaryDirectory(prefix="联机 试装 [2] ", dir=ROOT/"build") as tmp:
        root = Path(tmp)
        out, docs = root/"解压 [A]", root/"隔离 documents"
        docs.mkdir()
        (docs/".ct2-fixture").touch()
        with ZipFile(pkg.ZIP) as z:
            assert z.testzip() is None and set(z.namelist())==expected and len(z.namelist())==len(expected)
            for name in expected:
                assert z.read(name)==(pkg.DIST/"portable"/name).read_bytes()
                z.extract(name,out)
        print("PASS deterministic ZIP, exact allowlist, CRC, Unicode paths and portable copy")
        exe=out/"CombatTempo2.exe"
        assert exe.read_bytes()==pkg.EXE.read_bytes()
        for data, rc, reply in [(b"exit\n",0,b""),(b"",0,b""),(b"wrong\n",4,b"")]:
            p=subprocess.run([str(exe),"--clock"],input=data,capture_output=True,timeout=10,
                             cwd=out,creationflags=subprocess.CREATE_NO_WINDOW)
            assert p.returncode==rc and p.stdout.strip()==reply
        print("PASS worker exits on request, lost parent or invalid input")
        mods = docs/"Larian Studios/Divinity Original Sin Enhanced Edition/Mods"
        other = mods/"existing.pak"
        installed = mods/pkg.PAK.name
        source = out/pkg.PAK.name
        ps = Path(os.environ["SystemRoot"])/"System32/WindowsPowerShell/v1.0/powershell.exe"
        def setup(action, ok=True):
            wrapper=(out/(action+".cmd")).read_text("ascii")
            assert '-File "%~dp0Setup.ps1" -Action '+action in wrapper
            r=subprocess.run([str(ps),"-NoProfile","-NonInteractive","-File",str(out/"Setup.ps1"),
                              "-Action",action,"-TestDocuments",str(docs)], cwd=out, capture_output=True,
                              timeout=12, creationflags=subprocess.CREATE_NO_WINDOW)
            assert (r.returncode==0)==ok, (action,r.stdout[:300],r.stderr[:350])
        setup("Check",False)
        setup("Install")
        assert installed.read_bytes()==source.read_bytes()
        other.write_bytes(b"other mod fixture")
        before = installed.stat().st_mtime_ns
        setup("Install")
        setup("Check")
        assert installed.stat().st_mtime_ns==before
        print("PASS missing file, installation, validation, repeated install leaves file untouched")
        installed.write_bytes(b"foreign")
        for action in ("Install","Check","Uninstall"):
            setup(action,False)
            assert installed.read_bytes()==b"foreign"
        installed.write_bytes(pkg.PAK.read_bytes())
        setup("Uninstall")
        setup("Uninstall")
        assert not installed.exists()
        assert other.read_bytes()==b"other mod fixture"
        print("PASS refuse replacement and removal on conflict, uninstall twice, adjacent mod preserved")
        source.write_bytes(b"wrong")
        setup("Install",False)
        assert not installed.exists()
        source.write_bytes(pkg.PAK.read_bytes())
        exe.write_bytes(b"wrong")
        setup("Install",False)
        assert not installed.exists()
        print("PASS reject corrupt package or controller")
    original=ROOT/"build/original.json"
    if original.exists():
        baseline=json.loads(original.read_text("utf-8"))
        actual={f.relative_to(ROOT.parent).as_posix() for f in (ROOT.parent/"CombatTempo").rglob("*") if f.is_file()}
        assert actual=={name for name in baseline if name.startswith("CombatTempo/")}
        for name, digest in baseline.items():
            assert hashlib.sha256((ROOT.parent/name).read_bytes()).hexdigest()==digest,name
        print("PASS",len(actual),"v1 files plus existing Fleetfoot archive byte-for-byte")
    print("SHA256",sha)


if __name__ == "__main__":
    test()
