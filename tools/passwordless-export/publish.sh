#!/usr/bin/env bash
# Builds self-contained single-file binaries for every supported platform into ./dist,
# plus a SHA256SUMS file customers can use to verify their download.
set -euo pipefail

cd "$(dirname "$0")"
rm -rf dist
mkdir -p dist

for rid in osx-arm64 osx-x64 linux-x64 linux-arm64 win-x64 win-arm64; do
  echo "==> $rid"
  dotnet publish src/PasswordlessExport.csproj -c Release -r "$rid" -o "dist/$rid" --nologo -v quiet
  if [[ "$rid" == win-* ]]; then
    (cd "dist/$rid" && zip -q "../passwordless-export-$rid.zip" passwordless-export.exe)
  else
    tar -C "dist/$rid" -czf "dist/passwordless-export-$rid.tar.gz" passwordless-export
  fi
  rm -rf "dist/$rid"
done

(cd dist && shasum -a 256 passwordless-export-* > SHA256SUMS)
echo
cat dist/SHA256SUMS
