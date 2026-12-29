import { useState, useEffect, useRef } from 'react'
import './App.css'
import Auth from './components/Auth'
import Chat from './components/Chat'
import Hubs from './components/Hubs'

import * as signalR from '@microsoft/signalr'

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5090'
const EMPTY_DM_STATUS = { lastDeliveredMessageId: 0, lastReadMessageId: 0 }

function App() {
  const [currentUser, setCurrentUser] = useState(null)
  const [checkingAuth, setCheckingAuth] = useState(true)
  const [rooms, setRooms] = useState([])
  const [users, setUsers] = useState([])
  const [onlineUserIds, setOnlineUserIds] = useState([])
  const [activeChat, setActiveChat] = useState(null) // { type: 'dm', user } | { type: 'room', room }
  const [loadedChatKey, setLoadedChatKey] = useState(null)
  const [messages, setMessages] = useState([])
  const [dmPeerStatus, setDmPeerStatus] = useState(EMPTY_DM_STATUS)
  const [roomReceipts, setRoomReceipts] = useState([])
  const [newMessage, setNewMessage] = useState('')
  const [connection, setConnection] = useState(null)

  const activeChatRef = useRef(activeChat)
  activeChatRef.current = activeChat
  const lastMarkedReadRef = useRef({})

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

  const clearUnread = (chatType, targetId) => {
    if (chatType === 'dm') {
      setUsers((prev) => prev.map((u) => (u.id === targetId ? { ...u, unreadCount: 0 } : u)))
    } else {
      setRooms((prev) => prev.map((r) => (r.id === targetId ? { ...r, unreadCount: 0 } : r)))
    }
  }

  // Update browser tab title with total unread count
  useEffect(() => {
    const dmUnread = users.reduce((sum, u) => sum + (u.unreadCount || 0), 0)
    const roomUnread = rooms.reduce((sum, r) => sum + (r.unreadCount || 0), 0)
    const total = dmUnread + roomUnread
    document.title = total > 0 ? `(${total}) chatapp` : 'chatapp'
  }, [users, rooms])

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
      setLoadedChatKey(null)
      setMessages([])
      setDmPeerStatus(EMPTY_DM_STATUS)
      setRoomReceipts([])
      lastMarkedReadRef.current = {}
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
      const isFromOther = msg.senderId !== currentUser.id
      const isActiveDm =
        active?.type === 'dm' &&
        ((msg.senderId === active.user.id && msg.receiverId === currentUser.id) ||
          (msg.senderId === currentUser.id && msg.receiverId === active.user.id))

      if (isFromOther) {
        newConnection.invoke('MarkDelivered', 'dm', msg.senderId, msg.id).catch(() => {})
      }

      if (isActiveDm) {
        setMessages((prev) => [...prev, msg])
        if (isFromOther) {
          newConnection.invoke('MarkRead', 'dm', msg.senderId, msg.id).catch(() => {})
          clearUnread('dm', msg.senderId)
        }
      } else if (isFromOther) {
        setUsers((prev) =>
          prev.map((u) =>
            u.id === msg.senderId ? { ...u, unreadCount: (u.unreadCount || 0) + 1 } : u
          )
        )
      }
    })

    newConnection.on('ReceiveRoomMessage', (msg) => {
      const active = activeChatRef.current
      const isFromOther = msg.senderId !== currentUser.id
      const isActiveRoom = active?.type === 'room' && msg.roomId === active.room.id

      if (isFromOther) {
        newConnection.invoke('MarkDelivered', 'room', msg.roomId, msg.id).catch(() => {})
      }

      if (isActiveRoom) {
        setMessages((prev) => [...prev, msg])
        if (isFromOther) {
          newConnection.invoke('MarkRead', 'room', msg.roomId, msg.id).catch(() => {})
          clearUnread('room', msg.roomId)
        }
      } else if (isFromOther) {
        setRooms((prev) =>
          prev.map((r) =>
            r.id === msg.roomId ? { ...r, unreadCount: (r.unreadCount || 0) + 1 } : r
          )
        )
      }
    })

    newConnection.on('ChatStatusUpdated', (status) => {
      const active = activeChatRef.current

      if (status.chatType === 'dm') {
        if (status.userId === currentUser.id) {
          clearUnread('dm', status.targetId)
        } else if (active?.type === 'dm' && status.userId === active.user.id) {
          setDmPeerStatus((prev) => ({
            lastDeliveredMessageId: Math.max(prev.lastDeliveredMessageId, status.lastDeliveredMessageId),
            lastReadMessageId: Math.max(prev.lastReadMessageId, status.lastReadMessageId),
          }))
        }
      } else if (status.chatType === 'room') {
        if (status.userId === currentUser.id) {
          clearUnread('room', status.targetId)
        }
        if (active?.type === 'room' && status.targetId === active.room.id) {
          setRoomReceipts((prev) => {
            const exists = prev.some((r) => r.userId === status.userId)
            if (!exists) {
              return [
                ...prev,
                {
                  userId: status.userId,
                  username: status.username,
                  lastDeliveredMessageId: status.lastDeliveredMessageId,
                  lastReadMessageId: status.lastReadMessageId,
                },
              ]
            }
            return prev.map((r) =>
              r.userId === status.userId
                ? {
                    ...r,
                    lastDeliveredMessageId: Math.max(r.lastDeliveredMessageId, status.lastDeliveredMessageId),
                    lastReadMessageId: Math.max(r.lastReadMessageId, status.lastReadMessageId),
                  }
                : r
            )
          })
        }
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

  // Load saved history + read/delivery status whenever you switch rooms or DM threads
  useEffect(() => {
    if (!currentUser || !activeChat) {
      setLoadedChatKey(null)
      setMessages([])
      setDmPeerStatus(EMPTY_DM_STATUS)
      setRoomReceipts([])
      return
    }

    let cancelled = false
    const isRoom = activeChat.type === 'room'
    const targetId = isRoom ? activeChat.room.id : activeChat.user.id
    const chatKey = `${activeChat.type}:${targetId}`
    const url = isRoom
      ? `${API_URL}/rooms/${targetId}/messages`
      : `${API_URL}/messages/${targetId}`

    setLoadedChatKey(null)
    setMessages([])

    fetch(url, { credentials: 'include' })
      .then((res) => (res.ok ? res.json() : null))
      .then((data) => {
        if (cancelled || !data) return
        const loadedMessages = data.messages || []
        setMessages(loadedMessages)
        setLoadedChatKey(chatKey)

        if (isRoom) {
          setRoomReceipts(data.readReceipts || [])
          setDmPeerStatus(EMPTY_DM_STATUS)
        } else {
          setDmPeerStatus(data.peerStatus || EMPTY_DM_STATUS)
          setRoomReceipts([])
        }

        clearUnread(activeChat.type, targetId)
      })
      .catch((error) => console.error('Error loading history:', error))

    return () => {
      cancelled = true
    }
  }, [currentUser, activeChat])

  // Mark active chat as read once SignalR and this chat's message history are both ready
  useEffect(() => {
    if (!connection || !currentUser || !activeChat || messages.length === 0) return
    const targetId = activeChat.type === 'room' ? activeChat.room.id : activeChat.user.id
    const chatKey = `${activeChat.type}:${targetId}`
    if (loadedChatKey !== chatKey) return

    const lastMsg = messages[messages.length - 1]
    if (lastMarkedReadRef.current[chatKey] === lastMsg.id) return
    lastMarkedReadRef.current[chatKey] = lastMsg.id

    connection.invoke('MarkRead', activeChat.type, targetId, lastMsg.id).catch(() => {})
  }, [connection, currentUser, activeChat, loadedChatKey, messages])

  const handleSelectRoom = async (room) => {
    if (!room.isMember && connection) {
      await connection.invoke('JoinRoom', room.id)
      const joinedRoom = { ...room, isMember: true, unreadCount: 0 }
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
        <Chat
          messages={messages}
          activeChat={activeChat}
          currentUser={currentUser}
          dmPeerStatus={dmPeerStatus}
          roomReceipts={roomReceipts}
        />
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
