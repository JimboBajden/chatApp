import Avatar from './Avatar'

export default function Chat({
  messages,
  activeChat,
  currentUser,
  dmPeerStatus,
  roomReceipts,
  roomMembers = [],
  onUserHover,
  onUserHoverEnd,
  onUserProfileClick,
}) {
  if (!activeChat) {
    return (
      <div className="Chat">
        <div className="messages empty-chat">Select a room or user on the left to start chatting.</div>
      </div>
    )
  }

  const label = activeChat.type === 'room' ? `# ${activeChat.room.name}` : activeChat.user.username
  const memberIds = new Set(roomMembers.map((m) => m.id))

  // Find the newest message sent by the logged-in user (for DM status & group Sent/Delivered)
  let lastMyMessageId = null
  for (let i = messages.length - 1; i >= 0; i--) {
    if (messages[i].senderId === currentUser.id) {
      lastMyMessageId = messages[i].id
      break
    }
  }

  // For rooms: map each other member's read cursor to the newest message they've reached
  const readersByMessageId = {}
  if (activeChat.type === 'room') {
    for (const receipt of roomReceipts) {
      if (receipt.userId === currentUser.id || receipt.lastReadMessageId <= 0) continue
      if (!memberIds.has(receipt.userId)) continue
      for (let i = messages.length - 1; i >= 0; i--) {
        if (messages[i].id <= receipt.lastReadMessageId) {
          const msgId = messages[i].id
          if (!readersByMessageId[msgId]) readersByMessageId[msgId] = []
          readersByMessageId[msgId].push(receipt.username)
          break
        }
      }
    }
  }

  const getDmStatus = (msgId) => {
    if (dmPeerStatus.lastReadMessageId >= msgId) return 'Read'
    if (dmPeerStatus.lastDeliveredMessageId >= msgId) return 'Delivered'
    return 'Sent'
  }

  const getRoomDeliveryStatus = (msgId) => {
    const others = roomReceipts.filter((r) => r.userId !== currentUser.id && memberIds.has(r.userId))
    if (others.some((r) => r.lastReadMessageId >= msgId)) return null // covered by "Read by ..."
    if (others.some((r) => r.lastDeliveredMessageId >= msgId)) return 'Delivered'
    return 'Sent'
  }

  return (
    <div className="Chat">
      <div id="messages" className="messages">
        {messages.length === 0 && (
          <div className="empty-chat">No messages in {label} yet.</div>
        )}
        {messages.map((message) => {
          const isMine = message.senderId === currentUser.id
          const isMyLatest = message.id === lastMyMessageId
          const dmStatus = activeChat.type === 'dm' && isMyLatest ? getDmStatus(message.id) : null
          const roomDelivery =
            activeChat.type === 'room' && isMyLatest ? getRoomDeliveryStatus(message.id) : null
          const readers = activeChat.type === 'room' ? readersByMessageId[message.id] : null

          return (
            <div key={message.id} className={`message-row ${isMine ? 'mine' : 'theirs'}`}>
              <div className="message-line">
                <Avatar
                  username={message.senderUsername}
                  avatarUrl={isMine ? currentUser.avatarUrl : message.senderAvatarUrl}
                  size={28}
                  onMouseEnter={(e) => onUserHover?.(message.senderId, e.currentTarget)}
                  onMouseLeave={() => onUserHoverEnd?.()}
                  onClick={(e) => onUserProfileClick?.(message.senderId, e.currentTarget)}
                  title={`View ${message.senderUsername}'s profile`}
                />
                <div className="message-bubble">
                  <strong>{message.senderUsername}:</strong> {message.text}
                </div>
              </div>
              {dmStatus && (
                <div className={`receipt-status ${dmStatus === 'Read' ? 'is-read' : ''}`}>
                  {dmStatus}
                </div>
              )}
              {roomDelivery && (
                <div className="receipt-status">{roomDelivery}</div>
              )}
              {readers && readers.length > 0 && (
                <div className="receipt-status is-read">
                  Read by {readers.join(', ')}
                </div>
              )}
            </div>
          )
        })}
      </div>
    </div>
  )
}
