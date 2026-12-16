import { useState, useEffect, useRef } from 'react'
import './App.css'
import Auth from './components/Auth'
import Chat from './components/Chat'
import Hubs from './components/Hubs'

import * as signalR from '@microsoft/signalr'

const API_URL = 'http://localhost:5090'

function App() {
  const [currentUser, setCurrentUser] = useState(null)
  const [checkingAuth, setCheckingAuth] = useState(true)
  const [rooms, setRooms] = useState([])
  const [users, setUsers] = useState([])
  const [onlineUserIds, setOnlineUserIds] = useState([])
  const [activeChat, setActiveChat] = useState(null) // { type: 'dm', user } | { type: 'room', room }
  const [messages, setMessages] = useState([])
  const [newMessage, setNewMessage] = useState('')
  const [connection, setConnection] = useState(null)

  const activeChatRef = useRef(activeChat)
  activeChatRef.current = activeChat

  const loadUsers = () => {
    fetch(`${API_URL}/users`, { credentials: 'include' })
      .then((res) => (res.ok ? res.json() : []))
      .then((data) => setUsers(data))
      .catch(() => {})
  }

  const loadRooms = () => {
    fetch(`${API_URL}/rooms`, { credentials: 'include' })
      .then((res) => (res.ok ? res.json() : []))
      .then((data) => setRooms(data))
      .catch(() => {})
  }

  // Check if the browser already has a valid auth cookie on page load
  useEffect(() => {
    fetch(`${API_URL}/me`, { credentials: 'include' })
      .then((res) => (res.ok ? res.json() : null))
      .then((user) => setCurrentUser(user))
      .catch(() => setCurrentUser(null))
      .finally(() => setCheckingAuth(false))
  }, [])

  // Load rooms + users and connect to SignalR once logged in
  useEffect(() => {
    if (!currentUser) {
      setConnection(null)
      setRooms([])
      setUsers([])
      setOnlineUserIds([])
      setActiveChat(null)
      setMessages([])
      return
    }

    loadUsers()
    loadRooms()

    const newConnection = new signalR.HubConnectionBuilder()
      .withUrl(`${API_URL}/chatHub`, { withCredentials: true })
      .withAutomaticReconnect()
      .build()

    newConnection.on('ReceiveDirectMessage', (msg) => {
      const active = activeChatRef.current
      if (!active || active.type !== 'dm') return
      const belongsToActiveChat =
        (msg.senderId === active.user.id && msg.receiverId === currentUser.id) ||
        (msg.senderId === currentUser.id && msg.receiverId === active.user.id)

      if (belongsToActiveChat) {
        setMessages((prev) => [...prev, msg])
      }
    })

    newConnection.on('ReceiveRoomMessage', (msg) => {
      const active = activeChatRef.current
      if (!active || active.type !== 'room') return
      if (msg.roomId === active.room.id) {
        setMessages((prev) => [...prev, msg])
      }
    })

    newConnection.on('OnlineUsersChanged', (ids) => {
      setOnlineUserIds(ids)
      loadUsers()
    })

    newConnection.on('RoomsChanged', () => {
      loadRooms()
    })

    newConnection.start()
      .then(() => {
        console.log('Connected to SignalR hub')
        setConnection(newConnection)
      })
      .catch((error) => console.error(error))

    return () => {
      newConnection.stop().catch(() => {})
    }
  }, [currentUser])

  // Load saved history whenever you switch rooms or DM threads
  useEffect(() => {
    if (!currentUser || !activeChat) {
      setMessages([])
      return
    }

    const url =
      activeChat.type === 'room'
        ? `${API_URL}/rooms/${activeChat.room.id}/messages`
        : `${API_URL}/messages/${activeChat.user.id}`

    fetch(url, { credentials: 'include' })
      .then((res) => (res.ok ? res.json() : []))
      .then((history) => setMessages(history))
      .catch((error) => console.error('Error loading history:', error))
  }, [currentUser, activeChat])

  const handleSelectRoom = async (room) => {
    if (!room.isMember && connection) {
      await connection.invoke('JoinRoom', room.id)
      const joinedRoom = { ...room, isMember: true }
      setRooms((prev) => prev.map((r) => (r.id === room.id ? joinedRoom : r)))
      setActiveChat({ type: 'room', room: joinedRoom })
      return
    }
    setActiveChat({ type: 'room', room })
  }

  const handleCreateRoom = async (name) => {
    const res = await fetch(`${API_URL}/rooms`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'include',
      body: JSON.stringify({ name }),
    })

    if (!res.ok) {
      return (await res.text()) || 'Could not create room.'
    }

    const created = await res.json()
    if (connection) {
      await connection.invoke('JoinRoom', created.id)
    }
    loadRooms()
    setActiveChat({ type: 'room', room: created })
    return null
  }

  const handleLogout = async () => {
    await fetch(`${API_URL}/logout`, {
      method: 'POST',
      credentials: 'include',
    })
    setCurrentUser(null)
  }

  const handleSendMessage = async (e) => {
    e.preventDefault()
    if (!connection || !activeChat || !newMessage.trim()) return
    try {
      if (activeChat.type === 'room') {
        await connection.invoke('SendRoomMessage', activeChat.room.id, newMessage)
      } else {
        await connection.invoke('SendDirectMessage', activeChat.user.id, newMessage)
      }
      setNewMessage('')
    } catch (error) {
      console.error('Error sending message:', error)
    }
  }

  if (checkingAuth) {
    return <div className="auth-page">Loading...</div>
  }

  if (!currentUser) {
    return <Auth onAuthSuccess={setCurrentUser} />
  }

  const activeTitle = activeChat
    ? activeChat.type === 'room'
      ? `# ${activeChat.room.name}`
      : activeChat.user.username
    : null

  return (
    <div className="App">
      <Hubs
        rooms={rooms}
        users={users}
        onlineUserIds={onlineUserIds}
        activeChat={activeChat}
        onSelectRoom={handleSelectRoom}
        onSelectUser={(user) => setActiveChat({ type: 'dm', user })}
        onCreateRoom={handleCreateRoom}
      />
      <div className="chat-container">
        <div className="chat-header">
          <span>
            Logged in as <strong>{currentUser.username}</strong>
            {activeTitle && <> &middot; <strong>{activeTitle}</strong></>}
          </span>
          <button onClick={handleLogout}>Log out</button>
        </div>
        <Chat messages={messages} activeChat={activeChat} />
        <form className="input-container" onSubmit={handleSendMessage}>
          <input
            type="text"
            placeholder={activeTitle ? `Message ${activeTitle}...` : 'Select a room or user first...'}
            value={newMessage}
            onChange={(e) => setNewMessage(e.target.value)}
            disabled={!activeChat}
          />
          <button type="submit" disabled={!activeChat || !newMessage.trim()}>
            Send
          </button>
        </form>
      </div>
    </div>
  )
}

export default App
