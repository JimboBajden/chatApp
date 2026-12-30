export const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5090'

async function request(path, options = {}) {
  return fetch(`${API_URL}${path}`, {
    credentials: 'include',
    ...options,
    headers: {
      ...(options.body ? { 'Content-Type': 'application/json' } : {}),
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
