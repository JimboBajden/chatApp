export default function Chat({ messages }) {
  return (
    <>
    <div className="Chat">
      <div id="messages" className="messages">
        {
          messages.map((message, index) => (
          <div key={index}>{message}</div>
        ))
        }
      </div>
    </div>
    </>
  )
}