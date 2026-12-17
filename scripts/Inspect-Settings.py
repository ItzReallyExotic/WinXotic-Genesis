"""Read tracked WinXotic source only and report AppConfig calls. Never read profiles."""
import argparse
import csv
import io
from pathlib import Path
import re
import subprocess

repo = Path(__file__).resolve().parents[1]
destination = repo / "docs" / "SETTINGS-INVENTORY.csv"
parser = argparse.ArgumentParser()
parser.add_argument("--write", action="store_true", help="refresh the tracked inventory")
args = parser.parse_args()
methods = "Get|Set|Is|GetString|IsNotFalse|Remove|Exists|GetMode|SetMode|IsMode|RemoveMode|GetModeString"
calls = re.compile(r"\bAppConfig\.(" + methods + r")\s*\(\s*")
local = re.compile(r"(?<![\w.])(" + methods + r")\s*\(\s*")
literal = re.compile(r'"([A-Za-z0-9_. /:-]+)"\s*(?=[,)])')
symbol = re.compile(r"([A-Za-z_][\w.]+)\s*(?=[,)])")
paths = subprocess.check_output(["git", "ls-files", "-z", "--", "app/*.cs"], cwd=repo).decode().strip("\0").split("\0")
rows = []
keys = set()
for path in paths:
    try:
        source = (repo / path).read_text(encoding="utf-8-sig")
    except UnicodeDecodeError:
        source = (repo / path).read_text(encoding="cp1252")
    constants = dict(re.findall(r'\bconst\s+string\s+(\w+)\s*=\s*"([A-Za-z0-9_. /:-]+)"\s*;', source))
    for number, line in enumerate(source.splitlines(), 1):
        if line.lstrip().startswith("//"):
            continue
        for match in (local if path == "app/AppConfig.cs" else calls).finditer(line):
            rest = line[match.end():]
            if path == "app/AppConfig.cs" and rest.startswith("string "):
                continue
            method = match[1]
            key = literal.match(rest)
            variable = symbol.match(rest)
            if key:
                kind, name = "literal", key[1]
                keys.add(name)
            elif variable and variable[1] in constants:
                kind, name = "file constant", constants[variable[1]]
                keys.add(name)
            elif variable:
                kind, name = "symbol", variable[1]
            else:
                kind, name = "expression", ""
            rows.append((kind, name, "mode" if "Mode" in method else "global", method, path, number))
assert {"limit_total", "cosmic_media_queue"}.issubset(keys)
assert any(row[1] == "HudReadings.Key" for row in rows)
data = io.StringIO(newline="")
writer = csv.writer(data, lineterminator="\n")
writer.writerow(["kind", "name", "scope", "method", "source", "line"])
writer.writerows(sorted(rows))
if args.write:
    destination.write_bytes(data.getvalue().encode())
elif destination.read_text(encoding="utf-8") != data.getvalue():
    raise SystemExit("Source and settings inventory differ")
print(f"PASS settings files={len(paths)} occurrences={len(rows)} literal_and_constant_names={len(keys)}")
