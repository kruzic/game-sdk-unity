#!/bin/sh
# Netcode transport tests without Unity: stubs for UnityEngine and Netcode, a fake relay.
# Needs mono (apt install mono-mcs libmono-system-runtime-serialization4.0-cil libmono-system-data4.0-cil) and Newtonsoft.Json.dll (downloaded from
# nuget.org unless NEWTONSOFT_DLL is set). Unity ignores folders ending in "~".
set -e
cd "$(dirname "$0")"
R=../..
NJ=${NEWTONSOFT_DLL:-/tmp/kruzic-nj/lib/net45/Newtonsoft.Json.dll}
if [ ! -f "$NJ" ]; then
  mkdir -p /tmp/kruzic-nj
  curl -sSfL -o /tmp/kruzic-nj/nj.zip https://api.nuget.org/v3-flatcontainer/newtonsoft.json/13.0.3/newtonsoft.json.13.0.3.nupkg
  (cd /tmp/kruzic-nj && unzip -q -o nj.zip 'lib/net45/*')
fi
# KruzicSocialPlatform needs UnityEngine.SocialPlatforms, which the stubs leave out; Netcode doesn't use it
SRC=$(ls $R/Runtime/*.cs $R/Runtime/Overlay/*.cs $R/Runtime/Generated/*.cs | grep -v KruzicSocialPlatform)
mcs -nologo -nowarn:649,67,414 -r:"$NJ" -out:/tmp/kruzic-netcode-test.exe Stubs.cs Test.cs $SRC $R/Netcode/*.cs
MONO_PATH=$(dirname "$NJ") mono /tmp/kruzic-netcode-test.exe
