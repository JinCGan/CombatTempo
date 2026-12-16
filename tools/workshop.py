"""Generate the five DOSEE mod resources and a deterministic single-part V13 PAK."""
import hashlib
import os
import struct
import subprocess
import tempfile
import zlib
from pathlib import Path
from xml.etree import ElementTree as ET
import lz4.block

ROOT = Path(__file__).resolve().parents[1]
DIVINE = Path(os.environ.get("DIVINE", ROOT.parent / "Fleetfoot/tools/lslib/Packed/Tools/Divine.exe"))
UID = "715df446-b9fc-478f-be96-184cbd675912"
MOD = "CombatTempo2_" + UID
PAK = ROOT / "dist" / (MOD + ".pak")
ACTOR_SCRIPT = "2c23ce6e-6807-4743-ac1d-54ebd9bf786f"
VERSION = 2 << 28
STATES = [
    ("Normal", "1×", "1.5×", "Skill_Water_Slow"),
    ("Half", "1.5×", "2×", "Skill_Fire_Haste"),
    ("Double", "2×", "1×", "Skill_Rogue_FastTrack"),
]


def node(parent, name):
    children = parent.find("children")
    if children is None:
        children = ET.SubElement(parent, "children")
    return ET.SubElement(children, "node", id=name)


def attr(parent, name, value, kind="22", **extra):
    ET.SubElement(parent, "attribute", id=name, value=str(value), type=kind, **extra)


def new_xml(region):
    doc = ET.Element("save")
    ET.SubElement(doc, "version", major="2", minor="0", revision="0", build="0")
    root = ET.SubElement(ET.SubElement(doc, "region", id=region), "node", id="root")
    return doc, root


def xml(doc):
    ET.indent(doc)
    return ET.tostring(doc, encoding="utf-8", xml_declaration=True)


def metadata():
    doc, root = new_xml("Config")
    doc.insert(0, ET.Element("header", version="2", time="1797379200"))
    packs = node(root, "DataPacks")
    deps = node(root, "DependentModules")
    for folder, title, uuid, version in [
        (MOD, "CombatTempo2", UID, VERSION),
        ("Shared", "Shared", "2bd9bdbe-22ae-4aa2-9c93-205880fc6564", 1 << 28),
        ("Main", "Main", "00000000-0000-0000-0000-000000000000", 1 << 28),
    ]:
        for parent, tag in [(packs, "DataPack"), (deps, "ModuleShortDesc")]:
            if parent == deps and uuid == UID:
                continue
            e = node(parent, tag)
            attr(e, "Folder", folder, "30")
            attr(e, "MD5", "", "23")
            attr(e, "Name", title)
            attr(e, "UUID", uuid)
            attr(e, "Version", version, "4")
    mod = node(root, "ModuleInfo")
    attr(mod, "Author", "CombatTempo", "30")
    attr(mod, "Description", "战斗倍速联机开关。两端须另行启动 CombatTempo 2 控制器，单独启用此包只同步技能。", "30")
    attr(mod, "Folder", MOD, "30")
    attr(mod, "MD5", "", "23")
    attr(mod, "MenuLevelName", "Menuscreen_Cyseal")
    attr(mod, "Name", "CombatTempo 2 战斗倍速")
    attr(mod, "NumPlayers", 2, "1")
    attr(mod, "StartupLevelName", "CharacterCreation")
    attr(mod, "Tags", "", "30")
    attr(mod, "Type", "EE")
    attr(mod, "UUID", UID)
    attr(mod, "Version", VERSION, "4")
    node(mod, "Scripts")
    return xml(doc)


def scripts():
    doc, root = new_xml("ResourceBank")
    for tag in ("Animation", "AnimationSet", "Material", "Physics", "Script", "Sound", "Texture", "Visual"):
        bank = node(root, tag + "Bank")
        if tag == "Script":
            res = node(bank, "Resource")
            attr(res, "ID", ACTOR_SCRIPT)
            attr(res, "Localized", "False", "19")
            attr(res, "MapKey", ACTOR_SCRIPT)
            attr(res, "Name", "CT20_Tempo", "23")
            attr(res, "SourceFile", "Public/" + MOD + "/Scripts/CT20_Tempo.charScript", "30")
            node(res, "Parameters")
    return xml(doc)


def skill_data():
    doc, root = new_xml("TranslatedStringKeys")
    all_skills = []
    for tag, now, nxt, icon in STATES:
        name = "Shout_CT20_" + tag
        lines = ['new entry "' + name + '"', 'type "SkillData"']
        props = dict(SkillType="Shout", Ability="None", Element="None", ActionPoints=0,
                     Cooldown=0, CooldownReduction=0, ChargeDuration=0, AddWeaponRange="No",
                     TargetConditions="Self", UseCharacterStats="No", UseWeaponDamage="No",
                     Autocast="Yes", Icon=icon)
        for stat, suffix, value in [
            ("DisplayName", "Name", "战斗倍速 · " + now),
            ("Description", "Desc", "使用后全队切换至 " + nxt + "。双方均需运行 CombatTempo 2。"),
            ("StatsDescription", "Stats", "仅在全队同场参战时生效，脱战自动恢复原速。")
        ]:
            key = "CT20_" + tag + "_" + suffix
            props[stat] = key
            props[stat + "Ref"] = "CombatTempo " + now.replace("×", "x")
            text = node(root, "TranslatedStringKey")
            attr(text, "Content", value, "28", handle="ls::TranslatedStringRepository::s_HandleUnknown")
            attr(text, "ExtraData", "", "23")
            attr(text, "Speaker", "")
            attr(text, "Stub", "True", "19")
            attr(text, "UUID", key)
        props.update(StatsDescriptionParams="", FXScale=100, CastAnimation="skill_stance_cast",
                     CastTextEvent="cast", CastEffect="")
        props["Magic Cost"] = 0
        lines.extend('data "{}" "{}"'.format(k, v) for k, v in props.items())
        lines.extend(["", 'new entry "' + name + '_-1"', 'type "SkillData"',
                      'using "' + name + '"', 'data "Level" "-1"', ""])
        all_skills.extend(lines)
    return xml(doc), "\r\n".join(all_skills).encode("ascii")


def convert(folder, name, content):
    src, dst = folder / (name + ".lsx"), folder / (name + ".lsb")
    src.write_bytes(content)
    subprocess.run([str(DIVINE), "-g", "dosee", "-a", "convert-resource", "-s", str(src),
                    "-d", str(dst)], check=True, cwd=folder, capture_output=True)
    return dst.read_bytes()


def resources(folder):
    loc, stats = skill_data()
    return {
        f"Mods/{MOD}/meta.lsx": metadata(),
        f"Mods/{MOD}/Localization/CT20.lsb": convert(folder, "CT20", loc),
        f"Public/{MOD}/Content/[PAK]_CT20_Scripts/CT20_Scripts.lsb": convert(folder, "CT20_Scripts", scripts()),
        f"Public/{MOD}/Scripts/CT20_Tempo.charScript":
            (ROOT / "workshop/CT20_Tempo.charScript").read_text("ascii").replace("\n", "\r\n").encode("ascii"),
        f"Public/{MOD}/Stats/Generated/Data/CT20.txt": stats,
    }


def v13(payload):
    data, entries = bytearray(), bytearray()
    md5 = hashlib.md5()
    for name, raw in sorted(payload.items()):
        md5.update(raw)
        compressed = lz4.block.compress(raw, store_size=False)
        entries.extend(struct.pack("<256s6I", name.encode("ascii"), len(data), len(compressed),
                                   len(raw), 0, 0x42, zlib.crc32(compressed)))
        data.extend(compressed)
        data.extend(b"\xad" * (-len(data) % 64))
    directory = struct.pack("<I", len(payload)) + lz4.block.compress(bytes(entries), store_size=False)
    checksum = bytes((v+1) % 256 for v in md5.digest())
    footer = struct.pack("<IIIHBB16sI4s", 13, len(data), len(directory), 1, 0, 0, checksum, 40, b"LSPK")
    return bytes(data) + directory + footer


def main():
    (ROOT / "build").mkdir(exist_ok=True)
    PAK.parent.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=ROOT / "build") as tmp:
        payload = resources(Path(tmp))
    archive = v13(payload)
    PAK.write_bytes(archive)
    print(PAK.name, len(archive), archive[-24:-8].hex(), hashlib.sha256(archive).hexdigest())


if __name__ == "__main__":
    main()
