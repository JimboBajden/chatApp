export default function Chat({ messages, activeChat }) {
  if (!activeChat) {
    return (
      <div className="Chat">
        <div className="messages empty-chat">Select a room or user on the left to start chatting.</div>
      </div>
    )
  }

  const label = activeChat.type === 'room' ? `# ${activeChat.room.name}` : activeChat.user.username

  return (
    <div className="Chat">
      <div id="messages" className="messages">
        {messages.length === 0 && (
          <div className="empty-chat">No messages in {label} yet.</div>
        )}
        {messages.map((message) => (
          <div key={message.id} className="message-row">
            <strong>{message.senderUsername}:</strong> {message.text}
          </div>
        ))}
      </div>
    </div>
  )
}
