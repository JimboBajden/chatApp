export default function Hubs({groups,selectUser}) {
  return (
    <>
    <div className="Hubs">
      {
      groups.map((group) => (
        <div key={group} onClick={() => selectUser(group)} className="group">
          {group}
        </div>
      ))}
    </div>
    </>
  )
}