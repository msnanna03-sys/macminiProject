#!/bin/sh
# 레지스트리의 이미지를 받아 docker compose로 배포하고 응답을 확인한다. (Harness Deploy 스테이지용)
# 사용법: IMAGE_TAG=<commit SHA> BACKEND_IMAGE=... FRONTEND_IMAGE=... FRONTEND_PORT=... scripts/deploy.sh <staging|production>
set -eu
cd "$(dirname "$0")/.."

target="${1:-}"
case "$target" in
  # staging은 Home Assistant 없이 mock 센서로 실행해 실제 기기를 건드리지 않는다.
  staging)
    services="backend frontend"
    export HOME_ASSISTANT_URL= HOME_ASSISTANT_TOKEN=
    ;;
  production) services="backend frontend home-assistant" ;;
  *) echo "사용법: $0 <staging|production>" >&2; exit 2 ;;
esac

: "${IMAGE_TAG:?IMAGE_TAG(commit SHA)가 필요합니다}"
: "${BACKEND_IMAGE:?BACKEND_IMAGE가 필요합니다}"
: "${FRONTEND_IMAGE:?FRONTEND_IMAGE가 필요합니다}"
: "${FRONTEND_PORT:?FRONTEND_PORT가 필요합니다}"

# 환경마다 프로젝트 이름을 나눠 컨테이너와 볼륨을 분리한다.
export COMPOSE_PROJECT_NAME="homelab-$target"

echo "==> $target 배포: $IMAGE_TAG"
# shellcheck disable=SC2086
docker compose pull $services
# shellcheck disable=SC2086
docker compose up -d --no-build $services

url="http://localhost:$FRONTEND_PORT"
echo "==> 응답 확인: $url"
attempt=1
while [ "$attempt" -le "${SMOKE_ATTEMPTS:-30}" ]; do
  # /api/news는 외부 키나 Home Assistant 없이 nginx, 백엔드, DB를 모두 거친다.
  if curl -fsS -m 5 -o /dev/null "$url/" && curl -fsS -m 5 -o /dev/null "$url/api/news?limit=1"; then
    echo "==> $target 배포 완료"
    exit 0
  fi
  attempt=$((attempt + 1))
  sleep 2
done

echo "ERROR: $target 응답 확인 실패" >&2
docker compose ps >&2
exit 1
