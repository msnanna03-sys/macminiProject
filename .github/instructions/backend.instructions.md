---
applyTo: "backend/**"
---
- C#은 최신 문법을 사용한다: file-scoped namespace, primary constructor, records, `<Nullable>enable</Nullable>`.
- API 경로는 `/api/...` 접두사를 쓴다.
- 시크릿(API 키, 토큰)은 코드에 하드코딩하지 말고 환경변수(`WEATHER_API_KEY`, `HOME_ASSISTANT_TOKEN` 등)로 읽는다. 배포 파이프라인에서는 Harness Secret Manager 참조로만 넣는다.
- 새 서비스는 `backend/<서비스명>/` 아래에 추가한다.
- 로컬 실행: `dotnet run --project backend/WeatherApi --launch-profile http` (포트 5224).
- 변경 후 확인: `sh scripts/build-backend.sh`, `sh scripts/test-backend.sh` (테스트 프로젝트가 없으면 경고만 남기고 성공 종료).
