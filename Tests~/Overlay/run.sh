#!/bin/sh
# Overlay tests without Unity. Same needs as ../Netcode/run.sh.
set -e
cd "$(dirname "$0")"
R=../..
NJ=${NEWTONSOFT_DLL:-/tmp/kruzic-nj/lib/net45/Newtonsoft.Json.dll}
[ -f "$NJ" ] || { echo "Run ../Netcode/run.sh once first: it downloads Newtonsoft.Json.dll"; exit 1; }
SRC=$(ls $R/Runtime/*.cs $R/Runtime/Overlay/*.cs $R/Runtime/Generated/*.cs | grep -v KruzicSocialPlatform)
mcs -nologo -nowarn:649,67,414 -d:UNITY_ANDROID -d:UNITY_EDITOR -r:"$NJ" -r:System.Xml.dll -out:/tmp/kruzic-overlay-test.exe ../Netcode/Stubs.cs Stubs.cs Test.cs $SRC $R/Editor/KruzicOverlayAndroid.cs
MONO_PATH=$(dirname "$NJ") mono /tmp/kruzic-overlay-test.exe
