#!/bin/sh
# backend 테스트 프로젝트(backend/<이름>/*Tests.csproj)를 모두 실행한다. (Harness Run 스텝 / 로컬 공용)
# 테스트가 실패하거나, 테스트 프로젝트 또는 그 안의 테스트가 하나도 없으면 실패한다.
set -eu
cd "$(dirname "$0")/.."

found=0
for proj in backend/*/*Tests.csproj; do
  [ -f "$proj" ] || continue
  found=1
  echo "==> dotnet test $proj"
  dotnet test "$proj" -c Release --nologo -- RunConfiguration.TreatNoTestsAsError=true
done

if [ "$found" -eq 0 ]; then
  echo "ERROR: backend 테스트 프로젝트(backend/*/*Tests.csproj)가 없습니다." >&2
  exit 1
fi
