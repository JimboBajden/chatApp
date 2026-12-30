import { useState, useEffect, useRef } from 'react'
import Avatar from './Avatar'

const STATUS_OPTIONS = [
  { value: 'online', label: 'Online', desc: 'Visible to everyone' },
  { value: 'idle', label: 'Idle', desc: 'Appear away' },
  { value: 'dnd', label: 'Do Not Disturb', desc: 'Mute tab alerts' },
  { value: 'invisible', label: 'Invisible', desc: 'Appear offline to others' },
]

export default function ProfileMenu({
  currentUser,
  onChangePresence,
  onQuickStatusSave,
  onOpenEditProfile,
  onLogout,
}) {
  const [open, setOpen] = useState(false)
  const [statusInput, setStatusInput] = useState(currentUser.statusText || '')
  const [savingStatus, setSavingStatus] = useState(false)
  const menuRef = useRef(null)

  useEffect(() => {
    setStatusInput(currentUser.statusText || '')
  }, [currentUser.statusText])

  useEffect(() => {
    if (!open) return

    const handleClickOutside = (e) => {
      if (menuRef.current && !menuRef.current.contains(e.target)) {
        setOpen(false)
      }
    }
    const handleKeyDown = (e) => {
      if (e.key === 'Escape') setOpen(false)
    }

    document.addEventListener('mousedown', handleClickOutside)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('mousedown', handleClickOutside)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [open])

  const handleStatusSubmit = async (e) => {
    e.preventDefault()
    setSavingStatus(true)
    await onQuickStatusSave(statusInput.trim())
    setSavingStatus(false)
  }

  return (
    <div className="profile-menu-root" ref={menuRef}>
      <button
        type="button"
        className="profile-trigger"
        onClick={() => setOpen((prev) => !prev)}
        aria-label="Open profile menu"
        aria-expanded={open}
      >
        <Avatar
          username={currentUser.username}
          avatarUrl={currentUser.avatarUrl}
          presence={currentUser.presence || 'online'}
          size={36}
        />
      </button>

      {open && (
        <div className="profile-dropdown">
          <div className="profile-dropdown-header">
            <Avatar
              username={currentUser.username}
              avatarUrl={currentUser.avatarUrl}
              presence={currentUser.presence || 'online'}
              size={40}
            />
            <div className="profile-dropdown-identity">
              <strong>{currentUser.username}</strong>
              {currentUser.statusText && (
                <div className="profile-dropdown-sub">{currentUser.statusText}</div>
              )}
            </div>
          </div>

          <div className="profile-dropdown-section">
            <div className="profile-section-label">Status</div>
            {STATUS_OPTIONS.map((opt) => {
              const active = (currentUser.presence || 'online') === opt.value
              return (
                <button
                  key={opt.value}
                  type="button"
                  className={`profile-menu-item ${active ? 'active' : ''}`}
                  onClick={() => onChangePresence(opt.value)}
                >
                  <span className={`presence-dot-inline presence-${opt.value}`} />
                  <span className="profile-option-text">
                    <span>{opt.label}</span>
                    <span className="profile-option-desc">{opt.desc}</span>
                  </span>
                  {active && <span className="profile-check">✓</span>}
                </button>
              )
            })}
          </div>

          <form className="profile-dropdown-section quick-status-form" onSubmit={handleStatusSubmit}>
            <div className="profile-section-label">Custom status</div>
            <div className="quick-status-row">
              <input
                type="text"
                maxLength={60}
                placeholder="What are you up to?"
                value={statusInput}
                onChange={(e) => setStatusInput(e.target.value)}
              />
              <button type="submit" disabled={savingStatus}>
                {savingStatus ? '...' : 'Set'}
              </button>
            </div>
          </form>

          <div className="profile-dropdown-section">
            <button
              type="button"
              className="profile-menu-item"
              onClick={() => {
                setOpen(false)
                onOpenEditProfile()
              }}
            >
              Edit Profile &amp; Picture
            </button>
            <button
              type="button"
              className="profile-menu-item danger"
              onClick={() => {
                setOpen(false)
                onLogout()
              }}
            >
              Log out
            </button>
          </div>
        </div>
      )}
    </div>
  )
}
