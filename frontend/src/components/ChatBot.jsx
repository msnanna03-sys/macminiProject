import { useEffect, useRef, useState } from 'react'

// 응답은 한 줄에 JSON 하나(NDJSON): {content} 여러 줄 뒤에 {done}, 도중에 실패하면 {error}.
async function streamChat(messages, signal, onContent) {
  const res = await fetch('/api/chat', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ messages }),
    signal,
  })
  if (!res.ok) {
    const problem = await res.json().catch(() => null)
    throw new Error(problem?.detail ?? '챗봇에 연결하지 못했습니다.')
  }

  const reader = res.body.pipeThrough(new TextDecoderStream()).getReader()
  let buffer = ''
  for (;;) {
    const { value, done } = await reader.read()
    if (done) throw new Error('답변이 중간에 끊겼습니다.')
    buffer += value
    const lines = buffer.split('\n')
    buffer = lines.pop()
    for (const line of lines) {
      const chunk = JSON.parse(line)
      if (chunk.error) throw new Error(chunk.error)
      if (chunk.done) return
      onContent(chunk.content)
    }
  }
}

export default function ChatBot() {
  const [messages, setMessages] = useState([])
  const [input, setInput] = useState('')
  const [error, setError] = useState(null)
  const [busy, setBusy] = useState(false)
  const controllerRef = useRef(null)
  const logRef = useRef(null)

  useEffect(() => () => controllerRef.current?.abort(), [])

  useEffect(() => {
    logRef.current?.scrollTo({ top: logRef.current.scrollHeight })
  }, [messages])

  async function handleSubmit(event) {
    event.preventDefault()
    const question = input.trim()
    if (!question || busy) return

    const history = [...messages, { role: 'user', content: question }]
    const controller = new AbortController()
    controllerRef.current = controller
    setMessages([...history, { role: 'assistant', content: '' }])
    setInput('')
    setError(null)
    setBusy(true)

    let answer = ''
    try {
      await streamChat(history, controller.signal, (content) => {
        answer += content
        setMessages([...history, { role: 'assistant', content: answer }])
      })
    } catch (e) {
      if (e.name !== 'AbortError') setError(e.message)
    } finally {
      if (answer) {
        setMessages([...history, { role: 'assistant', content: answer }])
      } else {
        // 답을 하나도 받지 못했으면 질문을 입력창에 되돌려 다시 보낼 수 있게 한다.
        setMessages(messages)
        setInput(question)
      }
      setBusy(false)
    }
  }

  return (
    <section className="chatbot">
      <h2>AI 챗봇</h2>
      {messages.length > 0 && (
        <ul className="chatbot__log" ref={logRef} aria-live="polite" aria-busy={busy}>
          {messages.map((m, i) => (
            <li key={i} className={`chatbot__message is-${m.role}`}>
              {m.content || '생각 중…'}
            </li>
          ))}
        </ul>
      )}
      {error && <p className="dashboard__error">{error}</p>}
      <form className="chatbot__form" onSubmit={handleSubmit}>
        <input
          type="text"
          aria-label="챗봇에게 보낼 메시지"
          placeholder="맥미니의 AI에게 물어보세요"
          maxLength={8000}
          value={input}
          onChange={(e) => setInput(e.target.value)}
        />
        {busy ? (
          <button type="button" onClick={() => controllerRef.current?.abort()}>
            중지
          </button>
        ) : (
          <button type="submit" disabled={!input.trim()}>
            보내기
          </button>
        )}
      </form>
    </section>
  )
}
