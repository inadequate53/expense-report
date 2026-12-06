import type { DocEngineHealth, RecognitionSummary } from '../api/types'
import { plural } from '../lib/format'
import { docEngineIncomplete, formatMoney } from '../lib/recognition'

interface Props {
  recognition: RecognitionSummary
  documentCount: number
  /** Состояние DocEngine — проверяется при открытии страницы и пока есть документы в очереди. */
  docEngine: DocEngineHealth | null
  busy: boolean
  onRestart: (onlyProblems: boolean) => void
}

export function RecognitionPanel({ recognition: r, documentCount, docEngine, busy, onRestart }: Props) {
  if (documentCount === 0) return null
  const processed = r.doneCount + r.failedCount
  const percent = Math.round((processed / Math.max(1, documentCount)) * 100)
  const incomplete = docEngineIncomplete(docEngine)
  const waiting = r.pendingCount > 0 && docEngine !== null && (docEngine.status !== 'running' || incomplete)

  return (
    <div className="card recognition-panel">
      <div className="progress-head">
        <div>
          <div className="card-title">
            {r.pendingCount > 0
              ? `Распознано ${processed} из ${documentCount}`
              : `Распознавание завершено: ${plural(processed, ['документ', 'документа', 'документов'])}`}
          </div>
          <div className="hint">
            {waiting && incomplete
              ? 'Документы ждут в очереди: не установлены компоненты DocEngine (см. сообщение выше).'
              : waiting
                ? `DocEngine ${docEngine.status === 'starting' ? 'запускается' : 'недоступен'} — распознавание продолжится, когда он заработает. Подробности на странице «Состояние системы».`
                : r.pendingCount > 0
                  ? 'Распознавание идёт в фоне: можно продолжать разбирать категории.'
                  : r.failedCount > 0
                    ? `Не распознаны: ${r.failedCount}. Проверьте их вручную или распознайте заново.`
                    : 'Дата, сумма и продавец взяты из QR-кода, текста PDF или распознанного изображения.'}
          </div>
        </div>
        <div className="recognition-total">
          <div className="recognition-amount">{formatMoney(r.amountKopecks)}</div>
          <div className="hint">сумма без дубликатов, возвраты вычтены</div>
        </div>
      </div>
      {r.pendingCount > 0 ? (
        <div
          className={`progress${waiting ? ' paused' : ''}`}
          role="progressbar"
          aria-label="Ход распознавания"
          aria-valuemin={0}
          aria-valuemax={100}
          aria-valuenow={percent}
        >
          <div className="progress-bar" style={{ width: `${percent}%` }} />
        </div>
      ) : null}
      <div className="actions">
        <button
          type="button"
          onClick={() => onRestart(true)}
          disabled={busy || r.needsReviewCount === 0}
          title="Документы с ошибкой распознавания или пометкой «проверить»"
        >
          Распознать проблемные заново
        </button>
        <button type="button" onClick={() => onRestart(false)} disabled={busy}>
          Распознать все заново
        </button>
      </div>
    </div>
  )
}
