#!/usr/bin/env bash
set -euo pipefail

# Zero-dependency native Android SDK APK builder (uses aapt2 + javac + d8 + zipalign + apksigner)
# Runs in ~5 seconds on GitHub Actions ubuntu-latest or any machine with Android SDK installed.

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SDK_ROOT="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}"
if [ -z "$SDK_ROOT" ]; then
  echo "ERROR: ANDROID_HOME or ANDROID_SDK_ROOT is not set." >&2
  exit 1
fi

BUILD_TOOLS_DIR="$(ls -d "$SDK_ROOT"/build-tools/* 2>/dev/null | sort -V | tail -n 1)"
PLATFORM_JAR="$(ls "$SDK_ROOT"/platforms/android-*/android.jar 2>/dev/null | sort -V | tail -n 1)"

if [ -z "$BUILD_TOOLS_DIR" ] || [ -z "$PLATFORM_JAR" ]; then
  echo "ERROR: Could not find Android build-tools or android.jar in $SDK_ROOT" >&2
  exit 1
fi

echo "Using build-tools: $BUILD_TOOLS_DIR"
echo "Using platform:    $PLATFORM_JAR"

SRC_MAIN="$SCRIPT_DIR/app/src/main"
OUT_DIR="$SCRIPT_DIR/build_out"
rm -rf "$OUT_DIR"
mkdir -p "$OUT_DIR/res_flat" "$OUT_DIR/gen" "$OUT_DIR/classes" "$OUT_DIR/dex"

# 1. Compile resources with aapt2
"$BUILD_TOOLS_DIR/aapt2" compile --dir "$SRC_MAIN/res" -o "$OUT_DIR/res_flat/resources.zip"

# 2. Link resources & generate R.java + base APK
"$BUILD_TOOLS_DIR/aapt2" link \
  -I "$PLATFORM_JAR" \
  --manifest "$SRC_MAIN/AndroidManifest.xml" \
  --java "$OUT_DIR/gen" \
  -o "$OUT_DIR/unaligned.apk" \
  "$OUT_DIR/res_flat/resources.zip"

# 3. Compile Java sources (Java 11 bytecode targeting Android API 24+)
JAVA_FILES=$(find "$SRC_MAIN/java" "$OUT_DIR/gen" -name "*.java")
javac -encoding UTF-8 -source 11 -target 11 -classpath "$PLATFORM_JAR" -d "$OUT_DIR/classes" $JAVA_FILES

# 4. Convert class files to Dalvik DEX using d8
CLASS_FILES=$(find "$OUT_DIR/classes" -name "*.class")
"$BUILD_TOOLS_DIR/d8" --min-api 24 --lib "$PLATFORM_JAR" --output "$OUT_DIR/dex" $CLASS_FILES

# 5. Package classes.dex into APK
(cd "$OUT_DIR/dex" && zip -q -u "$OUT_DIR/unaligned.apk" classes*.dex)

# 6. Zipalign
"$BUILD_TOOLS_DIR/zipalign" -f -p 4 "$OUT_DIR/unaligned.apk" "$OUT_DIR/aligned.apk"

# 7. Sign APK (uses provided keystore or generates a v2+v3 signing keystore for release distribution)
KEYSTORE="${LANCAST_KEYSTORE:-$OUT_DIR/lancast-release.jks}"
KEY_ALIAS="${LANCAST_KEY_ALIAS:-lancast}"
KEY_PASS="${LANCAST_KEY_PASS:-lancast123456}"

if [ ! -f "$KEYSTORE" ]; then
  keytool -genkeypair -noprompt \
    -keystore "$KEYSTORE" \
    -storepass "$KEY_PASS" \
    -keypass "$KEY_PASS" \
    -alias "$KEY_ALIAS" \
    -keyalg RSA -keysize 2048 -validity 10000 \
    -dname "CN=LanCast, OU=Mobile, O=LanCast, L=LAN, S=LAN, C=CN"
fi

FINAL_APK="$SCRIPT_DIR/LanCast-Android.apk"
"$BUILD_TOOLS_DIR/apksigner" sign \
  --ks "$KEYSTORE" \
  --ks-key-alias "$KEY_ALIAS" \
  --ks-pass "pass:$KEY_PASS" \
  --key-pass "pass:$KEY_PASS" \
  --out "$FINAL_APK" \
  "$OUT_DIR/aligned.apk"

"$BUILD_TOOLS_DIR/apksigner" verify --verbose "$FINAL_APK"
ls -lh "$FINAL_APK"
echo "APK built successfully: $FINAL_APK"
