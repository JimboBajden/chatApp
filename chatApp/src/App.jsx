import { useState, useEffect, useRef } from 'react'
import './App.css'
import Auth from './components/Auth'
import Chat from './components/Chat'
import Hubs from './components/Hubs'
import { createRoom, getChatHistory, getMe, getRooms, getUsers, logout } from './api'
import { useChatConnection } from './hooks/useChatConnection'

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
  const [roomMembers, setRoomMembers] = useState([])
  const [showMembers, setShowMembers] = useState(true)
  const [newMessage, setNewMessage] = useState('')

  const lastMarkedReadRef = useRef({})

  const loadUsers = () => getUsers().then(setUsers).catch(() => {})
  const loadRooms = () => getRooms().then(setRooms).catch(() => {})

  const clearUnread = (chatType, targetId) => {
    if (chatType === 'dm') {
      setUsers((prev) => prev.map((u) => (u.id === targetId ? { ...u, unreadCount: 0 } : u)))
    } else {
      setRooms((prev) => prev.map((r) => (r.id === targetId ? { ...r, unreadCount: 0 } : r)))
    }
  }

  const connection = useChatConnection(currentUser, {
    onDirectMessage: (msg, conn) => {
      const isFromOther = msg.senderId !== currentUser.id
      const isActiveDm =
        activeChat?.type === 'dm' &&
        ((msg.senderId === activeChat.user.id && msg.receiverId === currentUser.id) ||
          (msg.senderId === currentUser.id && msg.receiverId === activeChat.user.id))

      if (isFromOther) {
        conn.invoke('MarkDelivered', 'dm', msg.senderId, msg.id).catch(() => {})
      }

      if (isActiveDm) {
        setMessages((prev) => [...prev, msg])
        if (isFromOther) {
          conn.invoke('MarkRead', 'dm', msg.senderId, msg.id).catch(() => {})
          clearUnread('dm', msg.senderId)
        }
      } else if (isFromOther) {
        setUsers((prev) =>
          prev.map((u) =>
            u.id === msg.senderId ? { ...u, unreadCount: (u.unreadCount || 0) + 1 } : u
          )
        )
      }
    },

    onRoomMessage: (msg, conn) => {
      const isFromOther = msg.senderId !== currentUser.id
      const isActiveRoom = activeChat?.type === 'room' && msg.roomId === activeChat.room.id

      if (isFromOther) {
        conn.invoke('MarkDelivered', 'room', msg.roomId, msg.id).catch(() => {})
      }

      if (isActiveRoom) {
        setMessages((prev) => [...prev, msg])
        if (isFromOther) {
          conn.invoke('MarkRead', 'room', msg.roomId, msg.id).catch(() => {})
          clearUnread('room', msg.roomId)
        }
      } else if (isFromOther) {
        setRooms((prev) =>
          prev.map((r) =>
            r.id === msg.roomId ? { ...r, unreadCount: (r.unreadCount || 0) + 1 } : r
          )
        )
      }
    },

    onStatusUpdated: (status) => {
      if (status.userId === currentUser.id) {
        clearUnread(status.chatType, status.targetId)
      }

      if (status.chatType === 'dm') {
        if (status.userId !== currentUser.id && activeChat?.type === 'dm' && status.userId === activeChat.user.id) {
          setDmPeerStatus((prev) => ({
            lastDeliveredMessageId: Math.max(prev.lastDeliveredMessageId, status.lastDeliveredMessageId),
            lastReadMessageId: Math.max(prev.lastReadMessageId, status.lastReadMessageId),
          }))
        }
        return
      }

      if (activeChat?.type === 'room' && status.targetId === activeChat.room.id) {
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
    },

    onOnlineUsersChanged: (ids) => {
      setOnlineUserIds(ids)
      loadUsers()
    },

    onRoomsChanged: loadRooms,

    onRoomMembersChanged: (roomId, members) => {
      if (activeChat?.type === 'room' && activeChat.room.id === roomId) {
        setRoomMembers(members)
      }
    },
  })

  // Update browser tab title with total unread count
  useEffect(() => {
    const total =
      users.reduce((sum, u) => sum + (u.unreadCount || 0), 0) +
      rooms.reduce((sum, r) => sum + (r.unreadCount || 0), 0)
    document.title = total > 0 ? `(${total}) chatapp` : 'chatapp'
  }, [users, rooms])

  // Check if the browser already has a valid auth cookie on page load
  useEffect(() => {
    getMe()
      .then(setCurrentUser)
      .catch(() => setCurrentUser(null))
      .finally(() => setCheckingAuth(false))
  }, [])

  // Load sidebar lists on login, reset state on logout
  useEffect(() => {
    if (!currentUser) {
      setRooms([])
      setUsers([])
      setOnlineUserIds([])
      setActiveChat(null)
      setLoadedChatKey(null)
      setMessages([])
      setDmPeerStatus(EMPTY_DM_STATUS)
      setRoomReceipts([])
      setRoomMembers([])
      lastMarkedReadRef.current = {}
      return
    }
    loadUsers()
    loadRooms()
  }, [currentUser])

  // Load saved history + read/delivery status whenever you switch chats
  useEffect(() => {
    if (!currentUser || !activeChat) {
      setLoadedChatKey(null)
      setMessages([])
      setDmPeerStatus(EMPTY_DM_STATUS)
      setRoomReceipts([])
      setRoomMembers([])
      return
    }

    let cancelled = false
    const isRoom = activeChat.type === 'room'
    const targetId = isRoom ? activeChat.room.id : activeChat.user.id
    const chatKey = `${activeChat.type}:${targetId}`

    setLoadedChatKey(null)
    setMessages([])

    getChatHistory(activeChat.type, targetId)
      .then((data) => {
        if (cancelled || !data) return
        setMessages(data.messages || [])
        setLoadedChatKey(chatKey)

        if (isRoom) {
          setRoomReceipts(data.readReceipts || [])
          setRoomMembers(data.members || [])
          setDmPeerStatus(EMPTY_DM_STATUS)
        } else {
          setDmPeerStatus(data.peerStatus || EMPTY_DM_STATUS)
          setRoomReceipts([])
          setRoomMembers([])
        }

        clearUnread(activeChat.type, targetId)
      })
      .catch((error) => console.error('Error loading history:', error))

    return () => {
      cancelled = true
    }
  }, [currentUser, activeChat])

  // Mark active chat as read once SignalR and this chat's history are both ready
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
    const { room, error } = await createRoom(name)
    if (error) return error
    if (connection) {
      await connection.invoke('JoinRoom', room.id)
    }
    loadRooms()
    setActiveChat({ type: 'room', room })
    return null
  }

  const handleLogout = async () => {
    await logout()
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
          <div className="header-actions">
            {activeChat?.type === 'room' && (
              <button type="button" onClick={() => setShowMembers((prev) => !prev)}>
                Members ({roomMembers.length})
              </button>
            )}
            <button onClick={handleLogout}>Log out</button>
          </div>
        </div>
        <div className="chat-body">
          <Chat
            messages={messages}
            activeChat={activeChat}
            currentUser={currentUser}
            dmPeerStatus={dmPeerStatus}
            roomReceipts={roomReceipts}
            roomMembers={roomMembers}
          />
          {activeChat?.type === 'room' && showMembers && (
            <aside className="members-panel">
              <div className="sidebar-title">Members ({roomMembers.length})</div>
              {roomMembers.map((member) => {
                const isOnline =
                  member.id === currentUser.id || onlineUserIds.includes(member.id)
                return (
                  <div key={member.id} className="member-item">
                    <span className={`status-dot ${isOnline ? 'online' : ''}`} />
                    <span>
                      {member.username}
                      {member.id === currentUser.id && ' (you)'}
                    </span>
                  </div>
                )
              })}
            </aside>
          )}
        </div>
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
