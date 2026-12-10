#!/usr/bin/env bash
set -euo pipefail
python3 - "${1:-Ciallo}/Ciallo.csproj" <<'PY'
import sys, re, xml.etree.ElementTree as ET
version = ET.parse(sys.argv[1]).findtext('PropertyGroup/Version', '')
if not re.fullmatch(r'\d+\.\d+\.\d+', version): raise SystemExit('Invalid Ciallo.csproj Version')
print(version)
PY
