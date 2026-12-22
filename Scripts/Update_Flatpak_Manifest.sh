#!/bin/bash

# Refreshes the tarball urls and sha256 checksums in Flatpak/com.getlibation.Libation.yml.
#
#   Scripts/Update_Flatpak_Manifest.sh <version>
#       Downloads Libation.<version>-linux-chardonnay-{amd64,arm64}.tar.gz from the GitHub
#       release tagged v<version> and rewrites the manifest.
#
#   Scripts/Update_Flatpak_Manifest.sh <version> <tarball-dir>
#       Uses tarballs that are already on disk (eg: the ./tarball dir made by Bundle_Tarball.sh).

set -e

VERSION=$1
TARBALL_DIR=$2
MANIFEST=$(dirname "$0")/../Flatpak/com.getlibation.Libation.yml

if [ -z "$VERSION" ]
then
  echo "Usage: $0 <version> [tarball-dir]"
  exit 1
fi

if [ ! -f "$MANIFEST" ]
then
  echo "Manifest not found: $MANIFEST"
  exit 1
fi

TMP_DIR=""
if [ -z "$TARBALL_DIR" ]
then
  TMP_DIR=$(mktemp -d)
  trap 'rm -rf "$TMP_DIR"' EXIT
  TARBALL_DIR="$TMP_DIR"
  for ARCH in amd64 arm64
  do
    FILE="Libation.${VERSION}-linux-chardonnay-${ARCH}.tar.gz"
    echo "Downloading $FILE"
    curl -fsSL -o "$TARBALL_DIR/$FILE" \
      "https://github.com/LibationOrg/Libation/releases/download/v${VERSION}/${FILE}"
  done
fi

for ARCH in amd64 arm64
do
  FILE="$TARBALL_DIR/Libation.${VERSION}-linux-chardonnay-${ARCH}.tar.gz"
  if [ ! -f "$FILE" ]
  then
    echo "Missing tarball: $FILE"
    exit 1
  fi

  SHA=$(sha256sum "$FILE" | cut -d' ' -f1)
  URL="https://github.com/LibationOrg/Libation/releases/download/v${VERSION}/Libation.${VERSION}-linux-chardonnay-${ARCH}.tar.gz"

  awk -v arch="$ARCH" -v url="$URL" -v sha="$SHA" '
    $0 ~ ("url: .*/Libation\\.[^/]*-" arch "\\.tar\\.gz$") { print "        url: " url; hit = 1; next }
    hit && /sha256:/ { sub(/sha256: .*/, "sha256: " sha); hit = 0; print; next }
    { print }
  ' "$MANIFEST" > "$MANIFEST.tmp"
  mv "$MANIFEST.tmp" "$MANIFEST"

  echo "$ARCH: $SHA"
done

echo "Updated $MANIFEST"
