import { useState,useEffect } from 'react'
import './App.css'
import Chat from './components/Chat'
import Hubs from './components/Hubs'

import * as signalR from '@microsoft/signalr'

function App() {
  const [messages, setMessages] = useState([])
  const [newMessage, setNewMessage] = useState('')
  const [connection, setConnection] = useState(null)
  const [username, setUsername] = useState('')
  const [users,setUsers] = useState([])
  const [selectedUser, setSelectedUser] = useState(null)
  useEffect(() => {
    const newConnection = new signalR.HubConnectionBuilder()
      .withUrl('http://localhost:5090/chatHub')
      .withAutomaticReconnect()
      .build()

    newConnection.on('ReceiveMessage', (user, message) => {
      setMessages((prevMessages) => [...prevMessages, `${user}: ${message}`])
    })
    newConnection.on('UserConnected', (user) => {
      setUsers(user)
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
  }, [])

  const sendMessage = async () => {
      try {
        await connection.invoke('SendMessage', username, newMessage)
        setNewMessage('')
      } catch (error) {
        console.error('Error sending message:', error)
      }
    }
  const sendDirectMessage = async () => {
    try {
      await connection.invoke('SendDirectMessage', selectedUser, newMessage)
      setNewMessage('')
    } catch (error) {
      console.error('Error sending direct message:', error)
    }
  }

  return (
    <div className="App">
      <Hubs groups={users} selectUser={setSelectedUser} className="Hubs" />
      <div className="chat-container">
        <Chat messages={messages} className="chat" />
        <div className="input-container">
          <input
            type="text"
            placeholder="Type a message..."
            value={newMessage}
            onChange={(e) => setNewMessage(e.target.value)}
          />
          <input
            type="text"
            placeholder="Username..."
            value={username}
            onChange={(e) => setUsername(e.target.value)}
          />
          <button onClick={sendMessage}>Send</button>
          <button onClick={sendDirectMessage}>{selectedUser ? `DM ${selectedUser}` : 'Select a user'}</button>
        </div>
      </div>
    </div>
  )
}

export default App
