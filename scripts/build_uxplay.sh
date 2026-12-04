#!/usr/bin/env bash
# Builds UxPlay (the AirPlay receiver behind iOS mirroring) inside MSYS2 and
# stages a relocatable copy: uxplay.exe, the GStreamer plugins, and every
# MinGW DLL they load. Run it through scripts\build_uxplay.ps1, which sets up
# the MSYS2 environment; that is the supported entry point.
#
# Usage (inside an MSYS2 UCRT64 / CLANGARM64 / MINGW64 shell):
#   build_uxplay.sh <git-ref> <output-dir>
set -euo pipefail

REF="${1:?git ref (branch or tag) required}"
OUT="$(cygpath -u "${2:?output directory required}")"
: "${MINGW_PREFIX:?run this from an MSYS2 MinGW shell (UCRT64, CLANGARM64 or MINGW64)}"
P="$MINGW_PACKAGE_PREFIX"
WORK="${TMPDIR:-/tmp}/portal-uxplay"

echo "==> 1/4  Installing build + runtime packages ($MSYSTEM)"
pacman -S --needed --noconfirm git \
    "$P-gcc" "$P-cmake" "$P-ninja" "$P-ntldd" "$P-openssl" "$P-libplist" \
    "$P-gstreamer" "$P-gst-plugins-base" "$P-gst-plugins-good" \
    "$P-gst-plugins-bad" "$P-gst-libav" || {
    echo "pacman failed. Open an MSYS2 terminal, run 'pacman -Syu' until it reports" >&2
    echo "nothing left to do, then re-run this script." >&2
    exit 1
}

echo "==> 2/4  Building UxPlay ($REF)"
rm -rf "$WORK"
git clone --depth 1 --branch "$REF" https://github.com/FDH2/UxPlay "$WORK/src"
COMMIT="$(git -C "$WORK/src" rev-parse HEAD)"
# NO_MARCH_NATIVE: UxPlay defaults to -march=native, which tunes the binary to
# the build machine's CPU. A CI-built copy then dies with 0xC000001D (illegal
# instruction) on PCs lacking those instructions (e.g. Intel N-series).
cmake -G Ninja -S "$WORK/src" -B "$WORK/build" -DNO_MARCH_NATIVE=ON
ninja -C "$WORK/build"

echo "==> 3/4  Staging into $OUT"
rm -rf "$OUT"
mkdir -p "$OUT/bin" "$OUT/lib/gstreamer-1.0" "$OUT/libexec/gstreamer-1.0"
cp "$WORK/build/uxplay.exe" "$OUT/bin/"
cp "$MINGW_PREFIX"/lib/gstreamer-1.0/*.dll "$OUT/lib/gstreamer-1.0/"
SCANNER="$MINGW_PREFIX/libexec/gstreamer-1.0/gst-plugin-scanner.exe"
if [ -f "$SCANNER" ]; then cp "$SCANNER" "$OUT/libexec/gstreamer-1.0/"; fi

# Copy the DLL closure. ntldd resolves statically (nothing is executed); keep
# only what comes from MSYS2 - system DLLs stay with Windows.
echo "==> 4/4  Collecting dependent DLLs"
find "$OUT" -type f \( -name '*.exe' -o -name '*.dll' \) -print0 \
    | { xargs -0 ntldd -R 2>/dev/null || true; } \
    | sed -n 's/.*=> \(.*\) (0x.*/\1/p' | sort -u \
    | while IFS= read -r dll; do
        dll="$(cygpath -u "$dll")"
        case "$dll" in
            "$MINGW_PREFIX"/bin/*) cp -u "$dll" "$OUT/bin/" ;;
        esac
    done

cp "$WORK/src/LICENSE" "$OUT/LICENSE-UxPlay.txt"
cat > "$OUT/NOTICE.txt" <<NOTICE
UxPlay (GPL-3.0) built from https://github.com/FDH2/UxPlay
commit $COMMIT

The DLLs alongside it are unmodified MSYS2 ($MSYSTEM) packages - GStreamer,
FFmpeg, GLib, OpenSSL, libplist and their dependencies - under their own
licenses (mostly LGPL). Sources: https://packages.msys2.org
NOTICE

"$OUT/bin/uxplay.exe" -v || { echo "The staged uxplay.exe does not start." >&2; exit 1; }
echo "Done: $OUT ($(du -sh "$OUT" | cut -f1))"
