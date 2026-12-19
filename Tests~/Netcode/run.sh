#!/bin/sh
# Netcode transport tests without Unity: stubs for UnityEngine and Netcode, a fake relay.
# Needs mono (apt install mono-mcs mono-runtime). Unity ignores folders ending in "~".
set -e
cd "$(dirname "$0")"
R=../..
mcs -nologo -nowarn:649,67,414 -out:/tmp/kruzic-netcode-test.exe Stubs.cs Test.cs $R/Runtime/*.cs $R/Netcode/*.cs
mono /tmp/kruzic-netcode-test.exe
