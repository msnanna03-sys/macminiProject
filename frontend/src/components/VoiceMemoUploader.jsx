import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'

const VOICE_MEMO_ENDPOINT = '/api/voice-memo'
const POLL_MS = 2000
// 전사는 오래 걸릴 수 있어, 다른 화면에 다녀와도 진행 상태를 이어서 보여 준다.
const STORAGE_KEY = 'voiceMemoId'

const STATUS_TEXT = {
  queued: '대기 중…',
  transcribing: '전사 중…',
  writing: '글로 정리 중…',
}

async function readMemo(res) {
  if (res.ok) return res.json()
  const problem = await res.json().catch(() => null)
  const fallback = res.status === 413 ? '파일이 너무 큽니다.' : '음성 메모를 처리하지 못했습니다.'
  throw new Error(problem?.detail ?? fallback)
}

export default function VoiceMemoUploader({ onPosted }) {
  const [file, setFile] = useState(null)
  const [memoId, setMemoId] = useState(() => localStorage.getItem(STORAGE_KEY))
  const [memo, setMemo] = useState(null)
  const [uploading, setUploading] = useState(false)
  const [error, setError] = useState(null)

  const finished = memo?.status === 'done' || memo?.status === 'failed'

  useEffect(() => {
    if (!memoId || finished) return undefined
    const controller = new AbortController()

    async function poll() {
      try {
        const res = await fetch(`${VOICE_MEMO_ENDPOINT}/${memoId}`, { signal: controller.signal })
        if (res.status === 404) {
          localStorage.removeItem(STORAGE_KEY)
          setMemoId(null)
          setMemo(null)
          return
        }
        const next = await readMemo(res)
        setMemo(next)
        setError(null)
        if (next.status === 'done') {
          localStorage.removeItem(STORAGE_KEY)
          onPosted?.()
        }
      } catch (e) {
        // 서버가 잠시 응답하지 않아도 작업은 계속되므로 조회를 멈추지 않는다.
        if (e.name !== 'AbortError') setError('진행 상태를 확인하지 못했습니다. 다시 확인하는 중…')
      }
    }

    poll()
    const timer = setInterval(poll, POLL_MS)
    return () => {
      controller.abort()
      clearInterval(timer)
    }
  }, [memoId, finished, onPosted])

  async function send(url, body) {
    setUploading(true)
    setError(null)
    try {
      const next = await readMemo(await fetch(url, { method: 'POST', body }))
      localStorage.setItem(STORAGE_KEY, next.id)
      setMemoId(String(next.id))
      setMemo(next)
      return true
    } catch (e) {
      setError(e instanceof TypeError ? '서버에 연결하지 못했습니다.' : e.message)
      return false
    } finally {
      setUploading(false)
    }
  }

  async function handleSubmit(event) {
    event.preventDefault()
    const form = event.currentTarget
    const body = new FormData()
    body.append('file', file)
    if (await send(VOICE_MEMO_ENDPOINT, body)) {
      form.reset()
      setFile(null)
    }
  }

  const working = uploading || (memoId !== null && !finished)

  return (
    <section className="voice-memo">
      <h2>오늘의 음성 메모</h2>
      <p className="voice-memo__hint">
        하루 녹음 파일(.m4a/.mp3)을 올리면 맥미니에서 전사하고 글로 정리해 블로그에 바로 게시합니다.
      </p>
      <form className="voice-memo__form" onSubmit={handleSubmit}>
        <input
          type="file"
          aria-label="음성 메모 파일"
          accept=".m4a,.mp3,audio/mp4,audio/mpeg"
          disabled={working}
          onChange={(e) => setFile(e.target.files?.[0] ?? null)}
        />
        <button type="submit" disabled={!file || working}>
          업로드
        </button>
      </form>
      <div className="voice-memo__status" role="status">
        {uploading && <p>업로드 중…</p>}
        {!uploading && memo && STATUS_TEXT[memo.status] && (
          <p>
            {memo.fileName}: {STATUS_TEXT[memo.status]}
          </p>
        )}
        {!uploading && memo?.status === 'done' && (
          <p>
            게시했습니다. <Link to={`/posts/${memo.postId}`}>글 보기</Link>
          </p>
        )}
        {!uploading && memo?.status === 'failed' && (
          <p className="dashboard__error">
            {memo.fileName}: {memo.error}{' '}
            <button type="button" onClick={() => send(`${VOICE_MEMO_ENDPOINT}/${memo.id}/retry`)}>
              다시 시도
            </button>
          </p>
        )}
        {error && <p className="dashboard__error">{error}</p>}
      </div>
    </section>
  )
}
