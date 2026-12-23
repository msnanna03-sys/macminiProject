import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { formatPostDate } from '../formatPostDate'

export default function PostDetail() {
  const { id } = useParams()
  const [result, setResult] = useState({ id: null })

  useEffect(() => {
    const controller = new AbortController()
    fetch(`/api/posts/${encodeURIComponent(id)}`, { signal: controller.signal })
      .then((res) => {
        if (res.status === 404) return null
        return res.ok ? res.json() : Promise.reject(new Error(res.status))
      })
      .then((post) => setResult({ id, post }))
      .catch((e) => {
        if (e.name !== 'AbortError') setResult({ id, error: true })
      })
    return () => controller.abort()
  }, [id])

  if (result.id !== id) return <p>불러오는 중…</p>

  const { post, error } = result
  if (!post) {
    return (
      <section>
        <p>{error ? '포스트를 불러오지 못했습니다.' : '포스트를 찾을 수 없습니다.'}</p>
        <Link to="/">목록으로 돌아가기</Link>
      </section>
    )
  }

  return (
    <article>
      <Link to="/" className="post-detail__back">
        ← 목록으로
      </Link>
      <h1>{post.title}</h1>
      <p className="post-list__date">{formatPostDate(post.createdAt)}</p>
      <p className="post-detail__content">{post.content}</p>
    </article>
  )
}
