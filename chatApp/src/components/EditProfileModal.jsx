import { useState, useEffect, useRef } from 'react'
import Avatar from './Avatar'
import { updateProfile, uploadAvatar } from '../api'

export default function EditProfileModal({ currentUser, onProfileUpdated, onClose }) {
  const [bio, setBio] = useState(currentUser.bio || '')
  const [statusText, setStatusText] = useState(currentUser.statusText || '')
  const [avatarUrl, setAvatarUrl] = useState(currentUser.avatarUrl || null)
  const [uploading, setUploading] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const fileInputRef = useRef(null)

  useEffect(() => {
    const handleKeyDown = (e) => {
      if (e.key === 'Escape') onClose()
    }
    document.addEventListener('keydown', handleKeyDown)
    return () => document.removeEventListener('keydown', handleKeyDown)
  }, [onClose])

  const handleFileChange = async (e) => {
    const file = e.target.files?.[0]
    if (!file) return
    setError('')
    setUploading(true)
    const result = await uploadAvatar(file)
    setUploading(false)

    if (result.error) {
      setError(result.error)
      return
    }

    setAvatarUrl(result.avatarUrl)
    onProfileUpdated({ ...currentUser, avatarUrl: result.avatarUrl })
  }

  const handleSave = async (e) => {
    e.preventDefault()
    setError('')
    setSaving(true)
    const result = await updateProfile(bio, statusText)
    setSaving(false)

    if (result.error) {
      setError(result.error)
      return
    }

    onProfileUpdated(result.profile)
    onClose()
  }

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" onClick={(e) => e.stopPropagation()}>
        <div className="modal-header">
          <h3>Edit Profile</h3>
          <button type="button" className="modal-close" onClick={onClose}>×</button>
        </div>

        <div className="modal-avatar-section">
          <Avatar
            username={currentUser.username}
            avatarUrl={avatarUrl}
            presence={currentUser.presence || 'online'}
            size={64}
          />
          <div>
            <input
              ref={fileInputRef}
              type="file"
              accept=".png,.jpg,.jpeg,.webp,.gif"
              style={{ display: 'none' }}
              onChange={handleFileChange}
            />
            <button
              type="button"
              onClick={() => fileInputRef.current?.click()}
              disabled={uploading}
            >
              {uploading ? 'Uploading...' : 'Upload picture'}
            </button>
            <div className="modal-hint">PNG, JPG, WEBP, or GIF (max 2 MB)</div>
          </div>
        </div>

        <form onSubmit={handleSave} className="modal-form">
          <label>
            Custom status
            <input
              type="text"
              maxLength={60}
              placeholder="e.g. Coding, Gaming, AFK..."
              value={statusText}
              onChange={(e) => setStatusText(e.target.value)}
            />
          </label>

          <label>
            Bio
            <textarea
              rows={3}
              maxLength={200}
              placeholder="Tell others a bit about yourself..."
              value={bio}
              onChange={(e) => setBio(e.target.value)}
            />
          </label>

          {error && <div className="auth-error">{error}</div>}

          <div className="modal-actions">
            <button type="button" onClick={onClose}>Cancel</button>
            <button type="submit" disabled={saving}>
              {saving ? 'Saving...' : 'Save changes'}
            </button>
          </div>
        </form>
      </div>
    </div>
  )
}
