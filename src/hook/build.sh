#!/bin/sh
# 重新編譯遊戲元件（只有改 hook.c 時才需要）。需要 mingw-w64。
cd "$(dirname "$0")"
for b in 64:x86_64 32:i686; do
  ${b#*:}-w64-mingw32-gcc -shared -Os -s -static -Wall -Wl,--no-insert-timestamp \
    -o ../../lib/NookLoop-hook${b%%:*}.dll hook.c minhook/src/*.c minhook/src/hde/hde${b%%:*}.c
done
