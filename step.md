# 단계별 체크리스트

기준 문서: `맥미니_개발커리큘럼.md`

## 0단계 — 사전 준비
- [ ] .NET SDK 설치 (`brew install --cask dotnet-sdk`)
- [ ] Node.js 설치 (`brew install node`)
- [ ] Docker Desktop 설치 (`brew install --cask docker`)
- [ ] Claude Code 설치 (`npm install -g @anthropic-ai/claude-code`)
- [ ] 프로젝트 루트 생성 및 `git init`
- [ ] `CLAUDE.md` 작성 (스택, 모노레포 구조, 코딩 컨벤션)

## 1단계 (하) — 개인 블로그/포트폴리오 (React) · 3~5일
- [v] `npm create vite@latest frontend -- --template react`로 프론트엔드 생성
- [v] 블로그 레이아웃 구현 (헤더, 포스트 목록, 상세 페이지 react-router 라우팅)
- [ ] GitHub Pages 또는 Vercel로 배포
- [ ] `git add/commit/push` 및 PR 생성 연습 (commit/push 완료, PR 미진행)
- [v] "오늘의 음성 메모" 업로드 UI 추가 (.m4a/.mp3 선택 + 업로드 버튼, 대상 `/api/voice-memo`만 지정)
- [ ] Harness 계정 생성 및 프로젝트("homelab") 생성
- [ ] Harness Policy(OPA) 초안 작성 (시크릿 하드코딩 금지 / production 승인 필수 / 이미지 태그 = commit SHA) (초안 `harness/policies/deploy-rules.rego` 작성 완료, Harness Policy 편집기에서 테스트 검증 대기)
- [v] `CLAUDE.md`에 "배포 규칙" 섹션 추가 (Harness Policy와 1:1 대응)
- [v] 단계 마무리 git 커밋 (`4c34da0`)

## 2단계 (하) — CLI 도구 (.NET Console App) · 2~3일
- [v] `dotnet new console -o backend/WeatherCli`
- [v] OpenWeatherMap API 호출 및 오늘 날씨 콘솔 출력
- [v] API 키를 환경변수(`WEATHER_API_KEY`)로 관리
- [v] 단계 마무리 git 커밋

## 3단계 (하) — REST API 서버 (ASP.NET Core Web API) · 4~5일
- [v] `dotnet new webapi -o backend/WeatherApi`
- [v] WeatherCli 로직을 `GET /api/weather` 엔드포인트로 이전
- [v] Swagger 적용
- [v] React 날씨 컴포넌트 작성 후 블로그 헤더에 배치
- [v] frontend → backend API 호출 구조 동작 확인
- [v] 단계 마무리 git 커밋

## 4단계 (중) — 홈 자동화 대시보드 · 1주
- [v] Home Assistant 준비 (또는 mock 센서 엔드포인트로 대체) (mock으로 대체, `HOME_ASSISTANT_URL` 설정 시 실제 HA 사용)
- [v] WeatherApi에 Home Assistant REST API 서비스 레이어 추가
- [v] 조명 on/off, 온도 조회 엔드포인트 구현
- [v] frontend 대시보드 페이지 (기기 상태 카드 + 토글 제어)
- [v] 단계 마무리 git 커밋 (`b5264ee`)

## 5단계 (중) — Docker 컨테이너화 · 1주
- [v] backend Dockerfile 작성 (멀티스테이지 빌드)
- [v] frontend Dockerfile 작성 (nginx 서빙)
- [v] `docker-compose.yml`에 backend, frontend, home-assistant 통합 (`WEATHER_API_KEY`는 프로젝트 루트 `.env`(git 제외)로 전달)
- [v] `docker compose up -d`로 전체 시스템 기동 확인
- [v] 단계 마무리 git 커밋

## 6단계 (중) — 파일 동기화 · 3~4일
> 보류: 맥미니가 준비되면 이어서 진행. 현재 기기에는 Syncthing 설치·`homelab` 폴더 등록까지 완료, 아이패드(Möbius Sync/Synctrain) 페어링 예정.
- [v] Syncthing 설치 (백그라운드 서비스로 실행 중) (`brew install syncthing`)
- [v] 이 MacBook에서 `MacminiProject` 폴더를 Syncthing 폴더(`macmini-project`)로 등록, `.stignore`(node_modules/bin/obj/dist/*.db 제외) 추가, 서비스 재기동
- [ ] 맥미니에 Syncthing 설치 후 기기 페어링 → `MacminiProject` 폴더 수락 (맥미니 Device ID 필요)
- [ ] 맥미니 VS Code에서 폴더 열어 동기화 확인 (`npm install`/`dotnet restore`는 맥미니에서 별도 실행)
- [ ] (선택) `~/homelab` 폴더도 맥미니와 동기화
- [ ] 동기화 동작 확인
- [ ] 단계 마무리 git 커밋

## 7단계 (중) — 크롤링/데이터 파이프라인 · 1~1.5주
- [v] `dotnet new console -o backend/Crawler` (USD/KRW 환율 수집 확인용 콘솔)
- [v] WeatherApi에 EF Core SQLite 패키지 추가
- [v] 주기 수집 백그라운드 워커 구현 (Hangfire 또는 BackgroundService) 후 SQLite 저장 (WeatherApi의 BackgroundService, 실내온도 기본 10분 간격, 환율은 하루 1회)
- [v] `GET /api/history` 엔드포인트 추가
- [v] 뉴스 헤드라인 수집 워커 추가 (Google News RSS → SQLite `Headlines`, 30분 간격, URL 중복 제외) 및 `GET /api/news`
- [v] 대시보드에 뉴스 헤드라인 목록 추가
- [v] 대시보드에 recharts 시각화 컴포넌트 추가
- [v] 단계 마무리 git 커밋 (`5530c0a`)

## 8단계 (상) — CI/CD (Harness) · 1.5주
- [v] GitHub에 리포지토리 push (msnanna03-sys/macminiProject, 공개 저장소·시크릿 이력 없음 확인)
- [v] Harness ↔ GitHub 연동 (GitHub Connector Connection Test 성공)
- [v] backend/frontend build/test 스크립트 작성 (Run Step에서 호출) (`scripts/build-backend.sh`, `test-backend.sh`, `build-frontend.sh`. 백엔드 테스트 프로젝트는 아직 없어 건너뜀 → 추후 `*Tests.csproj` 추가 시 자동 실행)
- [ ] `docker-compose.yml`을 `.env` 기반 환경변수 구성으로 리팩터링
- [ ] Harness 파이프라인 구성: Build → Push (Docker Hub/GHCR) → Deploy
- [ ] 맥미니에 Harness Delegate를 Docker로 실행 (compose 서비스로 포함)
- [ ] 파이프라인이 `CLAUDE.md` 배포 규칙을 따르는지 확인 (이미지 태그 = commit SHA, 시크릿은 Secret Manager 참조)
- [ ] 1단계 Policy Set을 파이프라인 Pipeline Evaluation에 연결
- [ ] 파이프라인 YAML에 Policy Set 참조 추가 (Deploy 스테이지 진입 전 평가)
- [ ] staging 통과 후 production으로 진행하는 순서 확인
- [ ] `skill-creator`로 "harness-pipeline" 스킬 생성
- [ ] push 시 자동 빌드·배포 동작 확인
- [ ] 단계 마무리 git 커밋

## 9단계 (상) — 로컬 LLM 서빙 · 1주
> 코드와 화면은 가짜 Ollama/whisper 서버로 확인했다. 실제 모델 실행, 속도, 음성 전사는 맥미니에서 확인해야 한다. 실행 순서: `docs/local-ai.md`
- [ ] 맥미니에 Ollama 설치 및 모델 받기 (`ollama pull gemma4:26b`) (계획의 llama3.1에서 변경, `OLLAMA_MODEL`로 교체 가능)
- [ ] 맥미니에서 `gemma4:26b`와 `qwen4:35b-a3b`의 한국어 답변과 속도 비교 후 모델 확정
- [v] WeatherApi에 `POST /api/chat` 스트리밍 응답 추가 (기존 코드에 맞춰 Controller 대신 minimal API)
- [v] frontend 챗봇 UI를 대시보드에 추가 (스트리밍 실시간 렌더링)
- [ ] 맥미니에 whisper.cpp의 `whisper-server` 빌드 및 실행 (brew의 whisper-cpp에는 서버가 빠져 있어 소스 빌드로 변경)
- [v] `POST /api/voice-memo` 구현 (업로드 후 백그라운드 처리, 가짜 서버로 확인)
  - [v] whisper-server로 음성 전사 호출
  - [v] Ollama로 블로그 포스트 형식(제목+요약+본문) 정리
  - [v] SQLite Posts 테이블에 저장
  - [v] 저장된 post id 반환 (`GET /api/voice-memo/{id}`)
- [ ] 맥미니에서 실제 녹음으로 전사 → 정리 → 게시 확인
- [v] 1단계 음성 메모 폼을 실제 API에 연결 (전사 중 → 정리 중 → 완료 상태 표시)
- [v] 블로그 포스트 목록을 `GET /api/posts` 기반 동적 목록으로 전환
- [v] 단계 마무리 git 커밋

## 10단계 (상) — k3s 오케스트레이션 · 1.5~2주
- [ ] k3d 설치 및 클러스터 생성 (`k3d cluster create homelab`)
- [ ] docker-compose를 Kubernetes manifest(Deployment, Service, Ingress)로 변환
- [ ] frontend, backend, home-assistant를 각각 별도 Deployment로 분리 (ollama와 whisper-server는 컨테이너에서 GPU를 쓸 수 없어 macOS에 두고, `OLLAMA_BASE_URL`/`WHISPER_BASE_URL`을 `host.k3d.internal`로 지정)
- [ ] Harness Deploy 스테이지를 `docker compose` 방식에서 `kubectl apply` 방식으로 변경
- [ ] push → 빌드·테스트 → 이미지 push → k3s 자동 배포 전 과정 확인
- [ ] 단계 마무리 git 커밋

---

## 공통 체크 (매 단계)
- [ ] 단계 시작 전 Claude Code로 프로젝트 구조 요약
- [ ] 새 폴더/컨벤션이 생기면 `CLAUDE.md` 갱신
- [ ] 최소 1개의 의미 있는 git 커밋으로 마무리
