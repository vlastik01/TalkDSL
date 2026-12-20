#!/usr/bin/env bash
# Publish TalkDSL Studio and Migration Dashboard as separate desktop products.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
rid="${1:-}"
out="$root/artifacts/products"
version="$(git -C "$root" describe --tags --always --dirty)"

publish() {
  local project="$1"
  local name="$2"
  local dest="$out/$name"
  rm -rf "$dest"
  if [[ -n "$rid" ]]; then
    dotnet publish "$root/$project" -c Release -r "$rid" --self-contained false -o "$dest"
    tar -C "$out" -czf "$out/${name}-${rid}.tar.gz" "$name"
  else
    dotnet publish "$root/$project" -c Release --self-contained false -o "$dest"
    tar -C "$out" -czf "$out/${name}.tar.gz" "$name"
  fi
}

mkdir -p "$out"
publish "src/TalkDSL.Studio/TalkDSL.Studio.csproj" "TalkDSL-Studio"
if [[ "$(uname -s)" == Darwin ]]; then
  for helper in LiveSpeechHelper libTalkDSLWebView.dylib libTalkDSLVideo.dylib; do
    if [[ ! -f "$out/TalkDSL-Studio/$helper" ]]; then
      echo "Published TalkDSL Studio is missing $helper" >&2
      exit 1
    fi
  done
fi
publish "src/MigrationDashboard/MigrationDashboard.csproj" "Migration-Dashboard"

echo "Published $version to $out"
ls -1 "$out"
