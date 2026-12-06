export type Tone = 'ok' | 'wait' | 'off' | 'bad'

export function StatusCard(props: { title: string; value: string; tone: Tone; hint?: string | null }) {
  return (
    <div className={`card status status-${props.tone}`}>
      <div className="card-title">{props.title}</div>
      <div className="status-value">
        <span className="dot" aria-hidden="true" />
        {props.value}
      </div>
      {props.hint ? <div className="hint">{props.hint}</div> : null}
    </div>
  )
}
