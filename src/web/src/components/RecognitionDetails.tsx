import { useState } from 'react'
import { api } from '../api/client'
import type { DocumentItem, ReceiptType, RecognizedValue } from '../api/types'
import { errorText, formatDate } from '../lib/format'
import { confidenceLabels, formatMoney, operationLabels, sourceLabels } from '../lib/recognition'
import { Missing, Value } from './Value'

const typeLabels: Record<ReceiptType, string> = {
  fiscalReceipt: 'Кассовый чек',
  bankTransfer: 'Банковский перевод',
  other: 'Документ без реквизитов чека',
}

function DetailValue({
  label,
  field,
  text,
}: {
  label: string
  field: RecognizedValue<unknown> | null
  text?: string
}) {
  return (
    <div className="detail">
      <div className="detail-label">{label}</div>
      {field ? (
        <div>
          <Value field={field}>{text ?? String(field.value)}</Value>
          <div className="hint">
            {sourceLabels[field.source]}, уверенность {confidenceLabels[field.confidence]}
          </div>
        </div>
      ) : (
        <Missing />
      )}
    </div>
  )
}

/** Всё, что нашло распознавание: тип документа, реквизиты, источники, предупреждения и текст. */
export function RecognitionDetails({ document: d }: { document: DocumentItem }) {
  const r = d.recognition
  const [text, setText] = useState<string | null>(null)
  const [textError, setTextError] = useState<string | null>(null)
  const [loadingText, setLoadingText] = useState(false)

  async function loadText() {
    setLoadingText(true)
    setTextError(null)
    try {
      const result = await api.recognitionText(d.id)
      setText(result.text?.trim() ? result.text : 'Текст в документе не найден.')
    } catch (e) {
      setTextError(errorText(e))
    } finally {
      setLoadingText(false)
    }
  }

  return (
    <div className="recognition-details">
      {r.status === 'pending' ? <div className="muted">Документ в очереди распознавания.</div> : null}
      {r.status === 'failed' ? <div className="outcome-stopped">Не удалось распознать: {r.error}</div> : null}
      {r.status === 'done' ? (
        <>
          <div className="detail-grid">
            <div className="detail">
              <div className="detail-label">Тип</div>
              <div>{typeLabels[r.type]}</div>
            </div>
            <DetailValue label="Дата" field={r.date} text={r.date ? formatDate(r.date.value) : undefined} />
            <DetailValue label="Время" field={r.time} text={r.time?.value.slice(0, 5)} />
            <DetailValue
              label="Сумма"
              field={r.amountKopecks}
              text={r.amountKopecks ? formatMoney(r.amountKopecks.value) : undefined}
            />
            <DetailValue
              label="Операция"
              field={r.operation}
              text={r.operation ? operationLabels[r.operation.value] : undefined}
            />
            <DetailValue label="Продавец" field={r.seller} />
            <DetailValue label="ИНН" field={r.sellerInn} />
            <DetailValue label="ФН" field={r.fn} />
            <DetailValue label="ФД" field={r.fd} />
            <DetailValue label="ФП" field={r.fp} />
            {r.feeKopecks ? (
              <div className="detail">
                <div className="detail-label">Комиссия банка</div>
                <div>{formatMoney(r.feeKopecks)}</div>
                <div className="hint">в сумму расхода не входит</div>
              </div>
            ) : null}
          </div>
          <div className="hint">
            Распознано: {r.engine ?? '—'}
            {r.completedAt ? ` · ${new Date(r.completedAt).toLocaleString('ru-RU')}` : ''}
          </div>
          <div className="actions details-actions">
            <button type="button" onClick={() => void loadText()} disabled={loadingText || text !== null}>
              {loadingText ? 'Загрузка…' : 'Показать текст документа'}
            </button>
          </div>
        </>
      ) : null}
      {textError ? <div className="form-error">{textError}</div> : null}
      {text !== null ? <pre className="recognized-text">{text}</pre> : null}
    </div>
  )
}
