export const API_URL =
  import.meta.env.VITE_API_URL ?? (import.meta.env.DEV ? 'http://localhost:5090' : '')

export function resolveAvatarUrl(avatarUrl) {
  if (!avatarUrl) return null
  if (avatarUrl.startsWith('http://') || avatarUrl.startsWith('https://')) return avatarUrl
  return `${API_URL}${avatarUrl}`
}

async function request(path, options = {}) {
  const isFormData = options.body instanceof FormData
  return fetch(`${API_URL}${path}`, {
    credentials: 'include',
    ...options,
    headers: {
      ...(!isFormData && options.body ? { 'Content-Type': 'application/json' } : {}),
      ...options.headers,
    },
  })
}

export async function getMe() {
  const res = await request('/me')
  return res.ok ? res.json() : null
}

export async function register(username, password) {
  const res = await request('/register', {
    method: 'POST',
    body: JSON.stringify({ username, password }),
  })
  if (!res.ok) return (await res.text()) || 'Registration failed.'
  return null
}

export async function login(username, password) {
  const res = await request('/login', {
    method: 'POST',
    body: JSON.stringify({ username, password }),
  })
  if (!res.ok) return null
  return res.json()
}

export async function logout() {
  await request('/logout', { method: 'POST' })
}

export async function getUsers() {
  const res = await request('/users')
  return res.ok ? res.json() : []
}

export async function getRooms() {
  const res = await request('/rooms')
  return res.ok ? res.json() : []
}

export async function createRoom(name) {
  const res = await request('/rooms', {
    method: 'POST',
    body: JSON.stringify({ name }),
  })
  if (!res.ok) return { error: (await res.text()) || 'Could not create room.' }
  return { room: await res.json() }
}

export async function getChatHistory(chatType, targetId) {
  const path = chatType === 'room' ? `/rooms/${targetId}/messages` : `/messages/${targetId}`
  const res = await request(path)
  return res.ok ? res.json() : null
}

export async function updateProfile(bio, statusText) {
  const res = await request('/profile', {
    method: 'PUT',
    body: JSON.stringify({ bio, statusText }),
  })
  if (!res.ok) return { error: (await res.text()) || 'Could not update profile.' }
  return { profile: await res.json() }
}

export async function updatePresence(presence) {
  const res = await request('/profile/presence', {
    method: 'PUT',
    body: JSON.stringify({ presence }),
  })
  if (!res.ok) return null
  return res.json()
}

export async function uploadAvatar(file) {
  const formData = new FormData()
  formData.append('file', file)
  const res = await request('/profile/avatar', {
    method: 'POST',
    body: formData,
  })
  if (!res.ok) return { error: (await res.text()) || 'Upload failed.' }
  return await res.json()
}
