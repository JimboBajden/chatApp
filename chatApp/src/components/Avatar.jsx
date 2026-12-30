import { resolveAvatarUrl } from '../api'

const AVATAR_COLORS = [
  '#2563eb',
  '#7c3aed',
  '#db2777',
  '#ea580c',
  '#059669',
  '#0891b2',
  '#4f46e5',
  '#b45309',
]

function colorForName(name) {
  const str = name || '?'
  let hash = 0
  for (let i = 0; i < str.length; i++) {
    hash = (hash * 31 + str.charCodeAt(i)) | 0
  }
  return AVATAR_COLORS[Math.abs(hash) % AVATAR_COLORS.length]
}

export default function Avatar({
  username,
  avatarUrl,
  presence,
  size = 32,
  onClick,
  onMouseEnter,
  onMouseLeave,
  title,
}) {
  const src = resolveAvatarUrl(avatarUrl)
  const initial = (username?.trim()?.[0] || '?').toUpperCase()
  const dotSize = Math.max(8, Math.round(size * 0.3))

  return (
    <span
      className={`avatar-wrap ${onClick ? 'clickable' : ''}`}
      style={{ width: size, height: size }}
      onClick={onClick}
      onMouseEnter={onMouseEnter}
      onMouseLeave={onMouseLeave}
      title={title}
    >
      {src ? (
        <img
          src={src}
          alt={username || 'User'}
          className="avatar-img"
          style={{ width: size, height: size }}
        />
      ) : (
        <span
          className="avatar-fallback"
          style={{
            width: size,
            height: size,
            backgroundColor: colorForName(username),
            fontSize: Math.round(size * 0.44),
          }}
        >
          {initial}
        </span>
      )}
      {presence && (
        <span
          className={`avatar-presence presence-${presence}`}
          style={{ width: dotSize, height: dotSize }}
        />
      )}
    </span>
  )
}
