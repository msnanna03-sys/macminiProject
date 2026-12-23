# 로컬 AI 실행 (챗봇, 음성 메모 자동 포스팅)

macOS의 Docker 컨테이너는 GPU(Metal)를 쓸 수 없다([Ollama FAQ](https://docs.ollama.com/faq)). 그래서 Ollama와 whisper-server는 macOS에서 직접 실행하고, 백엔드가 주소 설정으로 호출한다.

```
브라우저 → frontend(nginx) → backend 컨테이너 → host.docker.internal:11434  Ollama (macOS)
                                             → host.docker.internal:8178   whisper-server (macOS)
```

> **확인 상태:** 아래 명령은 문서를 보고 적은 것으로, 맥미니에서 아직 실행하지 않았다. API와 화면은 가짜 Ollama와 whisper 서버로만 확인했다.

## 맥미니에서 실행하는 순서

1. 설치
   ```bash
   brew install ollama ffmpeg cmake
   brew services start ollama
   ```
   `brew install whisper-cpp`에는 이 앱이 쓰는 `whisper-server`가 들어 있지 않다([formula](https://github.com/Homebrew/homebrew-core/blob/main/Formula/w/whisper.cpp.rb)의 `WHISPER_BUILD_SERVER=OFF`). 소스에서 빌드한다.
   ```bash
   git clone --depth 1 --branch v1.9.6 https://github.com/ggml-org/whisper.cpp ~/homelab/whisper.cpp
   cd ~/homelab/whisper.cpp
   cmake -B build -DWHISPER_BUILD_SERVER=ON
   cmake --build build -j --config Release
   ```
2. 모델 받기 (약 18GB)
   ```bash
   ollama pull gemma4:26b
   ollama run gemma4:26b --verbose "한국어로 자기소개를 두 문장으로 해줘"
   ollama ps
   ```
   `--verbose`의 `eval rate`가 생성 속도다. `ollama ps`의 PROCESSOR가 `100% GPU`인지 확인한다.
3. 음성 전사 모델 받기 (약 1.5GB)
   ```bash
   mkdir -p ~/homelab/models
   curl -L -o ~/homelab/models/ggml-large-v3-turbo.bin \
     https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin
   ```
4. 전사 서버 실행. `--convert`와 ffmpeg가 있어야 m4a/mp3를 읽는다. 계속 켜 둬야 한다(자동 시작 등록은 아직 없음).
   ```bash
   ~/homelab/whisper.cpp/build/bin/whisper-server -m ~/homelab/models/ggml-large-v3-turbo.bin -l ko --convert --host 127.0.0.1 --port 8178
   ```
5. 전사만 따로 확인
   ```bash
   curl http://127.0.0.1:8178/inference -F file=@짧은녹음.m4a -F response_format=json
   ```
6. 앱 실행과 연결 확인
   ```bash
   docker compose up -d --build
   curl -N http://localhost:8081/api/chat -H 'Content-Type: application/json' \
     -d '{"messages":[{"role":"user","content":"안녕?"}]}'
   ```
7. http://localhost:8081/dashboard 에서 챗봇을, http://localhost:8081 에서 음성 메모 업로드를 확인한다.

6번에서 "연결하지 못했습니다"가 나오면 컨테이너가 macOS의 `127.0.0.1` 서버에 닿지 못하는 것이다. Docker Desktop에서는 닿을 것으로 **추측**한다. 닿지 않으면 두 서버를 `0.0.0.0`으로 열어야 하는데, 두 서버 모두 인증이 없으므로 macOS 방화벽으로 내부망 접근을 막은 뒤에 한다.

## 설정 (환경변수)

| 이름 | 기본값 | 설명 |
|---|---|---|
| `OLLAMA_BASE_URL` | `http://localhost:11434` (compose: `http://host.docker.internal:11434`) | Ollama 주소 |
| `OLLAMA_MODEL` | `gemma4:26b` | 모델 이름 |
| `OLLAMA_NUM_CTX` | `16384` | 컨텍스트 길이. Ollama 기본값 4096은 긴 전사문을 자른다 |
| `OLLAMA_THINK` | `false` | 추론 과정 생성 여부 |
| `OLLAMA_KEEP_ALIVE` | `-1m` | 모델을 메모리에 두는 시간. 음수는 계속. 단위(`30m`, `1h`)를 붙인다 |
| `WHISPER_BASE_URL` | `http://localhost:8178` (compose: `http://host.docker.internal:8178`) | whisper-server 주소 |
| `WHISPER_LANGUAGE` | `ko` | 녹음 언어 |
| `VOICE_MEMO_MAX_MB` | `300` | 업로드 한도. 늘리면 `frontend/nginx.conf`의 `client_max_body_size`도 늘린다 |
| `VOICE_MEMO_CHUNK_CHARS` | `6000` | 이보다 긴 전사문은 나눠서 요약한 뒤 글로 만든다 |
| `VOICE_MEMO_DIR` | `data/voice-memos` | 녹음 임시 보관 위치 |

아래 네 개는 compose가 전달하지 않으므로, 바꾸려면 `docker-compose.yml`에 추가한다.

## API

- `POST /api/chat` `{"messages":[{"role":"user","content":"..."}]}` → 한 줄에 JSON 하나(NDJSON). `{"content":"..."}` 여러 줄 뒤에 `{"done":true}`, 도중에 실패하면 `{"error":"..."}`. 시작 전에 실패하면 502.
- `POST /api/voice-memo` (multipart `file`, .m4a/.mp3) → 202와 `id`
- `GET /api/voice-memo/{id}` → `status`: `queued` → `transcribing` → `writing` → `done`(`postId`) 또는 `failed`(`error`)
- `POST /api/voice-memo/{id}/retry` → 실패한 작업을 다시 시작. 전사가 끝났으면 정리부터 한다.
- `GET /api/posts`, `GET /api/posts/{id}`

글은 확인 단계 없이 바로 게시된다. 로그인이 없으므로, 블로그를 외부에 공개하기 전에 초안 방식과 인증을 검토한다. 게시가 끝난 녹음 원본은 서버에서 지우고, 전사 텍스트는 SQLite에 남긴다.

## 64GB 모델 후보

크기는 Ollama 다운로드 기준이다. 속도는 모두 다른 사람의 자료이며 이 맥미니에서 잰 값은 없다(2026-12-23 조사).

| 모델 | 크기 | 구조 | 참고 |
|---|---|---|---|
| **`gemma4:26b`** (기본값) | 약 18GB | MoE, 활성 4B | Docker, whisper와 함께 써도 여유가 크다. M5 Pro 추정 약 41 t/s(Q8) |
| `gemma4:31b` | 약 20GB | dense | 한국어 벤치마크(KBS)의 기본 채팅 조건에서 공개 모델 중 상위. dense라 느리다. 추정 약 7 t/s(Q8) |
| `qwen4:35b-a3b` | 약 37GB | MoE, 활성 3B | 2026-12-03 공개. M5 Pro 64GB 사용자 제보 중앙값 55 t/s(4bit). 맥미니에서 비교할 후보 |
| `qwen3.8:27b` | 약 18GB | dense | 한국어 점수를 찾지 못했다 |
| `gpt-oss:20b` | 14GB | MoE | 가장 작다. 한국어 점수를 찾지 못했다 |

`gemma4:26b`의 한국어 점수는 찾지 못했다. 같은 계열인 31B의 결과를 보고 고른 **추측**이므로, 맥미니에서 같은 한국어 질문으로 `qwen4:35b-a3b`와 비교해 정한다.

출처: [64GB Mac 모델 목록](https://aiproductivitywizard.com/best-local-llms-64gb-mac/), [Ollama 모델 크기](https://cohorte.co/blog/ollama-models-list), [KBS 한국어 벤치마크](https://arxiv.org/html/2610.21227v1), [M5 Pro 사용자 제보](https://llamaperf.com/mac/m5), [M5 Pro 추정 속도](https://canitrun.dev/gpus/m5-pro/)
