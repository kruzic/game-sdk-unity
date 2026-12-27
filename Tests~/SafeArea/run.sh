#!/bin/sh
# Screen.safeArea on the web without Unity: the plugin compiled to WebAssembly against a stand-in engine, in Chromium.
# Needs emscripten (apt install emscripten) and playwright.
set -e
cd "$(dirname "$0")"
P=../../Runtime/Plugins
OUT=${TMPDIR:-/tmp}/kruzic-safe-area
mkdir -p "$OUT"
emcc -O2 -c $P/WebSafeArea.c -o "$OUT/plugin.o"
em++ -O2 engine.cpp "$OUT/plugin.o" --js-library $P/KruzicSDK.jslib -s EXPORTED_RUNTIME_METHODS=ccall -s SINGLE_FILE=1 \
  -s MODULARIZE=1 -s EXPORT_NAME=createUnity -o "$OUT/unity.js"
node test.cjs "$OUT/unity.js"
