import type { ReviewSummary } from '../api/types'
import { plural } from '../lib/format'
import { formatMoney } from '../lib/recognition'
import { href } from '../lib/router'

interface Props {
  periodId: string
  review: ReviewSummary
  /** Неподтверждённые строки, которым нужно внимание. */
  attentionCount: number
  busy: boolean
  onConfirmConfident: (count: number) => void
}

/** Ход проверки строк расхода и вход на экран проверки. */
export function ReviewPanel({ periodId, review: r, attentionCount, busy, onConfirmConfident }: Props) {
  if (r.lineCount === 0) return null
  const left = r.lineCount - r.confirmedCount
  const percent = Math.round((r.confirmedCount / r.lineCount) * 100)
  const done = left === 0
  const started = r.confirmedCount > 0
  const queue = attentionCount > 0 ? 'attention' : done ? 'all' : 'new'

  return (
    <div className={`card review-panel${done ? ' done' : ''}`}>
      <div className="progress-head">
        <div>
          <div className="card-title">
            {done
              ? `Все строки проверены: ${r.confirmedCount}`
              : `Проверено ${r.confirmedCount} из ${plural(r.lineCount, ['строки', 'строк', 'строк'])}`}
          </div>
          <div className="hint">
            {done
              ? 'Подтверждённые строки попадут в отчёт как есть. Правки по-прежнему можно внести на экране проверки.'
              : 'На экране проверки документ открыт рядом со строкой расхода: сверьте дату, сумму, детали и категорию.'}
            {r.outOfPeriodCount > 0
              ? ` Дата вне периода: ${plural(r.outOfPeriodCount, ['строка', 'строки', 'строк'])}.`
              : ''}
          </div>
        </div>
        <div className="recognition-total">
          <div className="recognition-amount">{formatMoney(r.confirmedAmountKopecks)}</div>
          <div className="hint">сумма подтверждённых строк</div>
        </div>
      </div>
      <div className="progress" role="progressbar" aria-label="Ход проверки" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
        <div className="progress-bar ok" style={{ width: `${percent}%` }} />
      </div>
      <div className="actions">
        <button
          type="button"
          onClick={() => onConfirmConfident(r.autoConfirmableCount)}
          disabled={busy || r.autoConfirmableCount === 0}
          title="Строки, где дата и сумма распознаны уверенно, дата в периоде, заполнены детали и категория"
        >
          Подтвердить уверенные ({r.autoConfirmableCount})
        </button>
        <a className="button primary" href={href.review(periodId, null, queue)}>
          {done ? 'Открыть проверку' : started ? 'Продолжить проверку' : 'Начать проверку'}
          {!done && attentionCount > 0 ? ` · требуют внимания: ${attentionCount}` : ''}
        </a>
      </div>
    </div>
  )
}
