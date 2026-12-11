#!/usr/bin/env bash
# 설치 안내 페이지의 '늘 최신' 링크를 맞춘다:
#   https://github.com/<저장소>/releases/download/windows-latest/COMMANDER-Setup.exe
#   https://github.com/<저장소>/releases/download/windows-latest/COMMANDER-portable.exe
# 인자로 버전(0.1.0)을 주면 그 정식판, 없으면 가장 새 windows-v* 정식판의 파일을 버전 없는 이름으로 windows-latest 에 올린다.
# windows-latest 는 프리릴리스라서 저장소의 'Latest' 표시나 앱의 새 버전 안내(windows-v*)에 끼지 않는다.
set -euo pipefail
repo="${GITHUB_REPOSITORY:?}"
version="${1:-}"
if [[ -z "$version" ]]; then
  tag=$(gh release list --repo "$repo" --limit 100 --exclude-drafts --exclude-pre-releases --json tagName,createdAt \
    --jq '[.[] | select(.tagName | startswith("windows-v"))] | sort_by(.createdAt) | reverse | .[0].tagName // ""')
  [[ -n "$tag" ]] || { echo "windows-v* 정식판이 아직 없다"; exit 0; }
  version="${tag#windows-v}"
fi
dir=$(mktemp -d)
gh release download "windows-v${version}" --repo "$repo" --dir "$dir" --pattern "COMMANDER-Setup-${version}.exe" --pattern "COMMANDER-${version}-portable.exe"
mv "$dir/COMMANDER-Setup-${version}.exe" "$dir/COMMANDER-Setup.exe"
mv "$dir/COMMANDER-${version}-portable.exe" "$dir/COMMANDER-portable.exe"
notes="늘 가장 새 정식판 (지금: ${version}). 설치 안내 페이지의 '받기' 링크가 이 파일을 가리켜요. 버전별 파일은 windows-v${version} 릴리스."
if gh release view windows-latest --repo "$repo" >/dev/null 2>&1; then
  gh release edit windows-latest --repo "$repo" --notes "$notes" --prerelease
else
  gh release create windows-latest --repo "$repo" --target "${GITHUB_SHA:-main}" --prerelease \
    --title "COMMANDER Windows (늘 최신)" --notes "$notes"
fi
gh release upload windows-latest "$dir/COMMANDER-Setup.exe" "$dir/COMMANDER-portable.exe" --repo "$repo" --clobber
echo "windows-latest → ${version}"
