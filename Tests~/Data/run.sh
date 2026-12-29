#!/bin/sh
# Saved data tests without Unity. Same needs as ../Netcode/run.sh, plus node.
set -e
cd "$(dirname "$0")"
node jslib.mjs
R=../..
NJ=${NEWTONSOFT_DLL:-/tmp/kruzic-nj/lib/net45/Newtonsoft.Json.dll}
[ -f "$NJ" ] || { echo "Run ../Netcode/run.sh once first: it downloads Newtonsoft.Json.dll"; exit 1; }
SRC=$(ls $R/Runtime/*.cs $R/Runtime/Overlay/*.cs $R/Runtime/Generated/*.cs | grep -v KruzicSocialPlatform)
mcs -nologo -nowarn:649,67,414 -r:"$NJ" -out:/tmp/kruzic-data-test.exe ../Netcode/Stubs.cs Test.cs $SRC
MONO_PATH=$(dirname "$NJ") mono /tmp/kruzic-data-test.exe
