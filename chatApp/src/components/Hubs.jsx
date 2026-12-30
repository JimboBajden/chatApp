import { useState } from 'react'
import Avatar from './Avatar'

export default function Hubs({
  rooms,
  users,
  activeChat,
  onSelectRoom,
  onSelectUser,
  onCreateRoom,
  onUserHover,
  onUserHoverEnd,
  onUserProfileClick,
}) {
  const [roomName, setRoomName] = useState('')
  const [roomError, setRoomError] = useState('')

  const handleCreate = async (e) => {
    e.preventDefault()
    if (!roomName.trim()) return
    setRoomError('')
    const err = await onCreateRoom(roomName.trim())
    if (err) {
      setRoomError(err)
    } else {
      setRoomName('')
    }
  }

  return (
    <div className="Hubs">
      <div className="sidebar-title">Rooms</div>
      <form className="create-room-form" onSubmit={handleCreate}>
        <input
          type="text"
          placeholder="New room..."
          value={roomName}
          onChange={(e) => setRoomName(e.target.value)}
        />
        <button type="submit">+</button>
      </form>
      {roomError && <div className="sidebar-error">{roomError}</div>}

      {rooms.length === 0 && <div className="sidebar-empty">No rooms yet</div>}
      {rooms.map((room) => {
        const isSelected = activeChat?.type === 'room' && activeChat.room.id === room.id
        const unread = room.unreadCount || 0
        return (
          <div
            key={room.id}
            onClick={() => onSelectRoom(room)}
            className={`group ${isSelected ? 'selected' : ''} ${unread > 0 ? 'has-unread' : ''}`}
          >
            <span className="item-label"># {room.name}</span>
            {!room.isMember && <span className="join-badge">Join</span>}
            {unread > 0 && <span className="unread-badge">{unread}</span>}
          </div>
        )
      })}

      <div className="sidebar-title">Direct Messages</div>
      {users.length === 0 && <div className="sidebar-empty">No other users yet</div>}
      {users.map((user) => {
        const isSelected = activeChat?.type === 'dm' && activeChat.user.id === user.id
        const unread = user.unreadCount || 0
        return (
          <div
            key={user.id}
            onClick={() => onSelectUser(user)}
            onMouseEnter={(e) => onUserHover?.(user.id, e.currentTarget)}
            onMouseLeave={() => onUserHoverEnd?.()}
            className={`group ${isSelected ? 'selected' : ''} ${unread > 0 ? 'has-unread' : ''}`}
          >
            <Avatar
              username={user.username}
              avatarUrl={user.avatarUrl}
              presence={user.presence || 'offline'}
              size={28}
              onClick={(e) => {
                e.stopPropagation()
                onUserProfileClick?.(user.id, e.currentTarget)
              }}
              title={`View ${user.username}'s profile`}
            />
            <span className="item-label">{user.username}</span>
            {unread > 0 && <span className="unread-badge">{unread}</span>}
          </div>
        )
      })}
    </div>
  )
}
