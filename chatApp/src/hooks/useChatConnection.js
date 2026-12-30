import { useState, useEffect, useRef } from 'react'
import * as signalR from '@microsoft/signalr'
import { API_URL } from '../api'

export function useChatConnection(currentUser, handlers) {
  const [connection, setConnection] = useState(null)
  const handlersRef = useRef(handlers)
  handlersRef.current = handlers

  useEffect(() => {
    if (!currentUser) {
      setConnection(null)
      return
    }

    const conn = new signalR.HubConnectionBuilder()
      .withUrl(`${API_URL}/chatHub`, { withCredentials: true })
      .withAutomaticReconnect()
      .build()

    conn.on('ReceiveDirectMessage', (msg) => handlersRef.current.onDirectMessage(msg, conn))
    conn.on('ReceiveRoomMessage', (msg) => handlersRef.current.onRoomMessage(msg, conn))
    conn.on('ChatStatusUpdated', (status) => handlersRef.current.onStatusUpdated(status))
    conn.on('OnlineUsersChanged', (ids) => handlersRef.current.onOnlineUsersChanged(ids))
    conn.on('RoomsChanged', () => handlersRef.current.onRoomsChanged())
    conn.on('RoomMembersChanged', (roomId, members) =>
      handlersRef.current.onRoomMembersChanged(roomId, members))

    conn.start()
      .then(() => {
        console.log('Connected to SignalR hub')
        setConnection(conn)
      })
      .catch((error) => console.error(error))

    return () => {
      conn.stop().catch(() => {})
    }
  }, [currentUser])

  return connection
}
