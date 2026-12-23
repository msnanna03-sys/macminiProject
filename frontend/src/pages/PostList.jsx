import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import VoiceMemoUploader from '../components/VoiceMemoUploader'
import { formatPostDate } from '../formatPostDate'

export default function PostList() {
  const [posts, setPosts] = useState(null)
  const [error, setError] = useState(false)

  const refresh = useCallback(async (signal) => {
    try {
      const res = await fetch('/api/posts', { signal })
      if (!res.ok) throw new Error(res.status)
      setPosts(await res.json())
      setError(false)
    } catch (e) {
      if (e.name !== 'AbortError') setError(true)
    }
  }, [])
  const handlePosted = useCallback(() => refresh(), [refresh])

  useEffect(() => {
    const controller = new AbortController()
    refresh(controller.signal)
    return () => controller.abort()
  }, [refresh])

  return (
    <>
      <VoiceMemoUploader onPosted={handlePosted} />
      <section>
        <h1>포스트 목록</h1>
        {error && <p className="dashboard__error">포스트를 불러오지 못했습니다.</p>}
        {!error && !posts && <p>불러오는 중…</p>}
        <ul className="post-list">
          {posts?.map((post) => (
            <li key={post.id} className="post-list__item">
              <Link to={`/posts/${post.id}`}>
                <h2>{post.title}</h2>
              </Link>
              <p className="post-list__date">{formatPostDate(post.createdAt)}</p>
              <p>{post.summary}</p>
            </li>
          ))}
        </ul>
      </section>
    </>
  )
}
