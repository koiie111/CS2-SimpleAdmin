"""Check the tracked VPK against the layout sources and the compiler manifest on CI."""
import hashlib
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET
import zlib

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "addon"
manifest = json.loads((ROOT / "docs/admin-hud/native-evidence/build-manifest.json").read_text(encoding="utf-8-sig"))
vpk = (ROOT / "resources/simpleadmin_hud/pak01.vpk").read_bytes()
assert hashlib.sha256(vpk).hexdigest() == manifest["vpk_sha256"]
magic, version, tree_size, data_size, *_ = struct.unpack_from("<7I", vpk)
assert (magic, version, len(vpk)) == (0x55AA1234, 2, 28 + tree_size + data_size)
pos = 28
data_start = pos + tree_size
entries = {}


def string():
    global pos
    end = vpk.index(0, pos, data_start)
    result = vpk[pos:end].decode()
    pos = end + 1
    return result


while ext := string():
    while folder := string():
        while name := string():
            crc, preload, archive, offset, length, terminator = struct.unpack_from("<IHHIIH", vpk, pos)
            pos += 18
            assert (preload, archive, terminator) == (0, 0x7FFF, 0xFFFF)
            data = vpk[data_start + offset:data_start + offset + length]
            assert len(data) == length and zlib.crc32(data) == crc
            key = f"{folder}/{name}.{ext}"
            assert key not in entries
            entries[key] = hashlib.sha256(data).hexdigest()

assert pos == data_start
assert {asset["compiled"]: asset["compiled_sha256"] for asset in manifest["files"]} == entries
for asset in manifest["files"]:
    source = (ASSETS / asset["source"]).read_bytes().replace(b"\r\n", b"\n")
    assert hashlib.sha256(source).hexdigest() == asset["source_lf_sha256"], asset["source"]

layout = ET.parse(ASSETS / "panorama/layout/custom_game/sa_admin.xml")
ids = [node.get("id") for node in layout.iter() if node.get("id")]
assert len(ids) == len(set(ids))
assert {
    "sa_inbox", "sa_inbox_dot", "sa_close", "sa_shade", "sa_card_summary",
    "sa_summary_title", "sa_summary_detail", "sa_summary_total", "sa_progress", "sa_progress_fill",
    "sa_card_summary_title", "sa_card_summary_detail",
    "sa_status", "sa_status_text", "sa_return", "sa_primary", "sa_primary_text",
    "sa_search", "sa_search_text", "sa_tools", "sa_identity", "sa_identity_value",
} <= set(ids)
for tool in range(4):
    assert {f"sa_tool_{tool}", f"sa_tool_{tool}_text"} <= set(ids)
for group in range(3):
    assert f"sa_group_{group}" in ids
    for action in range(6):
        prefix = f"sa_group_{group}_{action}"
        assert {prefix, prefix + "_text"} <= set(ids)
for bank in range(2):
    for row in range(8):
        prefix = f"sa_{bank}_{row}"
        assert {prefix, *(prefix + suffix for suffix in (
            "_title", "_detail", "_icon", "_badge", "_initials", "_trailing", "_arrow"
        ))} <= set(ids)
notice = ET.parse(ASSETS / "panorama/layout/custom_game/sa_notice.xml")
assert all(node.get("hittest") == "false" for node in notice.iter() if node.tag in {"Panel", "Label"})
print(f"Verified {len(entries)} compiled HUD assets, menu rows and non-interactive notification")
