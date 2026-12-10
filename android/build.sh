#!/usr/bin/env bash
# Builds Quillion.apk with the plain Android SDK tools (no Gradle): aapt2 -> javac -> d8 -> zipalign -> apksigner.
# Runs on GitHub's Ubuntu machines, which already have the Android SDK and Java.
#   VERSION=2.5.0 ANDROID_KEYSTORE_B64=... ANDROID_KEYSTORE_PASSWORD=... ./android/build.sh
set -euo pipefail
cd "$(dirname "$0")"
VERSION="${VERSION:-0.0.0}"
IFS=. read -r MA MI PA <<< "$VERSION"
CODE=$(( ${MA:-0} * 10000 + ${MI:-0} * 100 + ${PA:-0} ))   # 2.5.0 -> 20500 (always grows)

SDK="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}"
BT="$SDK/build-tools/$(ls "$SDK/build-tools" | sort -V | tail -1)"
PLATFORM="$SDK/platforms/$(ls "$SDK/platforms" | sort -V | tail -1)"
JAR="$PLATFORM/android.jar"
echo "Build tools: $BT"; echo "Platform: $PLATFORM"; echo "Version: $VERSION ($CODE)"

rm -rf out && mkdir -p out/gen out/classes out/dex

fail() { # show compiler errors on the run's summary page (the log needs a GitHub login)
  head -20 "$1" | while IFS= read -r line; do echo "::error::${line//%/%25}"; done
  exit 1
}

"$BT/aapt2" compile --dir res -o out/res.zip 2> out/err.txt || fail out/err.txt
"$BT/aapt2" link -o out/base.apk -I "$JAR" --manifest AndroidManifest.xml -A assets --java out/gen out/res.zip \
  --min-sdk-version 26 --target-sdk-version 34 --version-code "$CODE" --version-name "$VERSION" 2> out/err.txt || fail out/err.txt

find src out/gen -name '*.java' > out/sources.txt
javac -source 8 -target 8 -encoding UTF-8 -nowarn -Xlint:-options -bootclasspath "$JAR" -classpath "$JAR" -d out/classes @out/sources.txt 2> out/err.txt || fail out/err.txt
find out/classes -name '*.class' > out/classes.txt
"$BT/d8" --release --min-api 26 --lib "$JAR" --output out/dex @out/classes.txt 2> out/err.txt || fail out/err.txt
(cd out/dex && zip -q -u ../base.apk classes.dex)
"$BT/zipalign" -f -p 4 out/base.apk out/aligned.apk

# signing: the same key every release, or Android refuses to update the app
if [ -n "${ANDROID_KEYSTORE_B64:-}" ]; then
  echo "$ANDROID_KEYSTORE_B64" | base64 -d > out/release.p12
  PASS="$ANDROID_KEYSTORE_PASSWORD"
else
  echo "::warning::No ANDROID_KEYSTORE secret - signed with a temporary key. Phones must uninstall the old app to install this one."
  PASS=temporary
  keytool -genkeypair -keystore out/release.p12 -storetype PKCS12 -storepass "$PASS" -alias quillion -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Quillion" > /dev/null 2>&1
fi
"$BT/apksigner" sign --ks out/release.p12 --ks-type PKCS12 --ks-pass "pass:$PASS" --out ../Quillion.apk out/aligned.apk
"$BT/apksigner" verify ../Quillion.apk
ls -l ../Quillion.apk
