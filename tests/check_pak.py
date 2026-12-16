"""Check the binary archive independently and via LSLib; compare the in-game trial."""
import hashlib
import struct
import subprocess
import sys
import tempfile
import zlib
from pathlib import Path
from xml.etree import ElementTree as ET
import lz4.block

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import workshop as w

BUILD = ROOT / "build"


def inspect(data):
    header = struct.unpack_from("<IIIHBB16sI4s", data, len(data)-40)
    version, pos, length, parts, flags, priority, checksum, size, tag = header
    assert (version, parts, flags, priority, size, tag) == (13,1,0,0,40,b"LSPK")
    assert pos + length == len(data) - 40
    assert struct.unpack_from("<I", data, pos)[0] == 5
    raw = lz4.block.decompress(data[pos+4:pos+length], uncompressed_size=5*280)
    assert len(raw) == 5*280
    payload = {}
    for key, offset, n, original, part, codec, crc in struct.iter_unpack("<256s6I", raw):
        name = key.partition(b"\0")[0].decode("ascii")
        assert name not in payload and codec == 0x42 and part == 0
        assert offset % 64 == 0 and offset+n <= pos
        compressed = data[offset:offset+n]
        assert zlib.crc32(compressed) == crc
        payload[name] = lz4.block.decompress(compressed, uncompressed_size=original)
        assert len(payload[name]) == original
    h = hashlib.md5(b"".join(payload[p] for p in sorted(payload))).digest()
    assert checksum == bytes((b+1)%256 for b in h)
    return payload


def main():
    data = w.PAK.read_bytes()
    parts = inspect(data)
    with tempfile.TemporaryDirectory(dir=BUILD) as tmp:
        tmp = Path(tmp)
        assert parts == w.resources(tmp)
        assert data == w.v13(parts)
        out = tmp / "extract"
        subprocess.run([str(w.DIVINE),"-g","dosee","-a","extract-package","-s",str(w.PAK),
                        "-d",str(out)], check=True, capture_output=True)
        assert {f.relative_to(out).as_posix(): f.read_bytes() for f in out.rglob("*") if f.is_file()} == parts
    print("PASS V13 footer, file inventory, checksums, deterministic build, independent LSLib extraction")
    meta = ET.fromstring(parts["Mods/"+w.MOD+"/meta.lsx"])
    info = {e.get("id"): e.get("value") for e in meta.find(".//node[@id='ModuleInfo']").findall("attribute")}
    assert info["UUID"]==w.UID and info["Folder"]==w.MOD and info["Type"]=="EE" and info["NumPlayers"]=="2"
    assert int(info["Version"])==2<<28
    script = parts[f"Public/{w.MOD}/Scripts/CT20_Tempo.charScript"].decode("ascii")
    stats_name = f"Public/{w.MOD}/Stats/Generated/Data/CT20.txt"
    stats = parts[stats_name].decode("ascii")
    assert stats.count('data "ActionPoints" "0"') == 3 and stats.count('data "Cooldown" "0"') == 3
    for state, _, _, icon in w.STATES:
        key="Shout_CT20_"+state
        assert f'new entry "{key}"' in stats and f'OnSkillCast(__Me, {key})' in script
        assert f'CharacterAddSkill("{key}")' in script and f'CharacterRemoveSkill({key})' in script
    print("PASS metadata, 2 players, three zero-AP switches, skill ID bindings")
    if (BUILD / "tested.pak").is_file():
        prior=inspect((BUILD / "tested.pak").read_bytes())
        assert prior[stats_name].count(b"Skill_Air_Haste")==1
        prior[stats_name]=prior[stats_name].replace(b"Skill_Air_Haste",b"Skill_Fire_Haste")
        assert prior==parts
        print("PASS only one icon reference changed from the live PAK")
    atlas=BUILD / "icon-check/Public/Shared/GUI/Ability_Skill_Status_Icons.lsx"
    if atlas.is_file():
        ids={x.get("value") for x in ET.parse(atlas).iter("attribute") if x.get("id")=="MapKey"}
        assert all(icon in ids for _,_,_,icon in w.STATES)
        print("PASS all three icons found in local vanilla atlas")
    print("SHA256", hashlib.sha256(data).hexdigest())


if __name__ == "__main__":
    main()
