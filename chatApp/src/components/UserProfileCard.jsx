import { useState, useEffect, useRef } from 'react'
import Avatar from './Avatar'

const PRESENCE_LABELS = {
  online: 'Online',
  idle: 'Idle',
  dnd: 'Do Not Disturb',
  invisible: 'Invisible',
  offline: 'Offline',
}

function formatLastSeen(lastSeenAt) {
  if (!lastSeenAt) return 'Offline'
  const date = new Date(lastSeenAt)
  if (Number.isNaN(date.getTime())) return 'Offline'

  const diffSeconds = Math.max(0, Math.floor((Date.now() - date.getTime()) / 1000))
  if (diffSeconds < 60) return 'Last seen just now'

  const diffMinutes = Math.floor(diffSeconds / 60)
  if (diffMinutes < 60) return `Last seen ${diffMinutes}m ago`

  const diffHours = Math.floor(diffMinutes / 60)
  if (diffHours < 24) return `Last seen ${diffHours}h ago`

  const diffDays = Math.floor(diffHours / 24)
  if (diffDays === 1) return 'Last seen yesterday'
  if (diffDays < 7) return `Last seen ${diffDays}d ago`

  return `Last seen ${date.toLocaleDateString()}`
}

export default function UserProfileCard({
  user,
  anchorRect,
  isMe,
  pinned,
  onMouseEnter,
  onMouseLeave,
  onSendMessage,
  onOpenEditProfile,
  onClose,
}) {
  const [copied, setCopied] = useState(false)
  const cardRef = useRef(null)

  useEffect(() => {
    setCopied(false)
  }, [user?.id])

  useEffect(() => {
    if (!pinned) return
    const handleMouseDown = (e) => {
      if (cardRef.current && !cardRef.current.contains(e.target)) {
        onClose()
      }
    }
    const handleKeyDown = (e) => {
      if (e.key === 'Escape') onClose()
    }
    document.addEventListener('mousedown', handleMouseDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('mousedown', handleMouseDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [pinned, onClose])

  if (!user || !anchorRect) return null

  const cardWidth = 260
  const cardHeight = 220
  const gap = 10

  // Prefer placing to the right of the anchor; flip to the left if near right viewport edge
  let left = anchorRect.right + gap
  if (left + cardWidth > window.innerWidth - 12) {
    left = anchorRect.left - cardWidth - gap
  }
  if (left < 12) left = 12

  let top = anchorRect.top
  if (top + cardHeight > window.innerHeight - 12) {
    top = Math.max(12, window.innerHeight - cardHeight - 12)
  }

  const presence = user.presence || 'offline'
  const statusSummary =
    presence === 'offline'
      ? formatLastSeen(user.lastSeenAt)
      : PRESENCE_LABELS[presence] || 'Online'

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(user.username)
      setCopied(true)
      setTimeout(() => setCopied(false), 1500)
    } catch {
      // ignore clipboard errors
    }
  }

  return (
    <div
      ref={cardRef}
      className="user-profile-card"
      style={{ top, left }}
      onMouseEnter={onMouseEnter}
      onMouseLeave={onMouseLeave}
    >
      <div className="user-card-header">
        <Avatar
          username={user.username}
          avatarUrl={user.avatarUrl}
          presence={presence}
          size={52}
        />
        <div className="user-card-identity">
          <div className="user-card-name">
            {user.username}
            {isMe && <span className="user-card-you"> (you)</span>}
          </div>
          <div className="user-card-presence">
            <span className={`presence-dot-inline presence-${presence}`} />
            <span>{statusSummary}</span>
          </div>
        </div>
      </div>

      {user.statusText && (
        <div className="user-card-status-text">{user.statusText}</div>
      )}

      <div className="user-card-bio">
        <div className="user-card-label">About</div>
        <div className={user.bio ? '' : 'user-card-empty'}>
          {user.bio || 'No bio set yet.'}
        </div>
      </div>

      <div className="user-card-actions">
        {isMe ? (
          <button
            type="button"
            className="primary-btn"
            onClick={() => {
              onClose()
              onOpenEditProfile()
            }}
          >
            Edit Profile
          </button>
        ) : (
          <button
            type="button"
            className="primary-btn"
            onClick={() => {
              onClose()
              onSendMessage(user)
            }}
          >
            Message
          </button>
        )}
        <button type="button" onClick={handleCopy}>
          {copied ? 'Copied!' : 'Copy name'}
        </button>
      </div>
    </div>
  )
}
