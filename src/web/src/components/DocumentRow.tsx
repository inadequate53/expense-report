import type { ReactNode } from 'react'
import type { Catalog, DocumentItem, LineField, Period, RecognizedValue } from '../api/types'
import { formatDate, formatSize } from '../lib/format'
import { formatMoney, isReturn } from '../lib/recognition'
import { isConfirmed, isOutOfPeriod, needsAttention } from '../lib/review'
import { CategoryPicker } from './CategoryPicker'
import { EditedIcon, Missing, Value } from './Value'

/**
 * Значение строки расхода. Исправленное вручную помечено карандашом, распознанное — точкой уверенности.
 * suggested — что было распознано, для подсказки при наведении.
 */
function LineValue({
  edited,
  evidence,
  suggested,
  children,
}: {
  edited: boolean
  evidence: RecognizedValue<unknown> | null
  suggested: string | null
  children: ReactNode
}) {
  if (edited) {
    return (
      <span className="value" title={`Исправлено вручную. Распознано: ${suggested ?? 'ничего'}.`}>
        <span className="edited-mark">
          <EditedIcon label="исправлено вручную" />
        </span>
        {children}
      </span>
    )
  }
  return evidence ? <Value field={evidence}>{children}</Value> : <span className="value">{children}</span>
}

interface RowProps {
  document: DocumentItem
  original: DocumentItem | undefined
  catalog: Catalog | null
  period: Pick<Period, 'startDate' | 'endDate'>
  reviewHref: string
  busy: boolean
  onClassify: (categoryCode: string | null, subcategoryCode: string | null) => void
  onDelete: () => void
}

export function DocumentRow(props: RowProps) {
  const { document: d, original, catalog, period, busy } = props
  const r = d.recognition
  const { line } = d
  const edited = (field: LineField) => line.editedFields.includes(field)
  const attention = needsAttention(d, period)
  const confirmed = isConfirmed(d)
  const rowClass = [
    attention ? 'review' : '',
    confirmed ? 'confirmed' : '',
    !d.categoryCode || !d.subcategoryCode ? 'needs' : '',
  ]
    .filter(Boolean)
    .join(' ')
  const hasLine = line.date !== null || line.amountKopecks !== null || line.details !== null
  const suggestedAmount = line.suggested.amountKopecks
  const refund = line.amountKopecks !== null && line.amountKopecks < 0

  return (
    <tr className={rowClass}>
      <td className="col-file">
        <a href={props.reviewHref} title="Открыть на экране проверки">
          {d.fileName}
        </a>
        {d.folder ? <div className="hint">{d.folder}</div> : null}
        <div className="hint">
          <span className="kind">{d.kind.toUpperCase()}</span> · {formatSize(d.sizeBytes)}
          {r.pageCount > 1 ? ` · ${r.pageCount} стр.` : ''} ·{' '}
          <a href={d.contentUrl} target="_blank" rel="noreferrer" title="Оригинал в новой вкладке">
            оригинал ↗
          </a>
        </div>
        {confirmed ? (
          <div className="hint">
            <span className="badge ok">✓ проверен</span>
          </div>
        ) : null}
        {d.duplicateOfId ? (
          <div className="hint">
            <span className="badge warn">дубликат</span> того же файла:{' '}
            {original ? <code>{original.sourcePath}</code> : 'оригинал в этом периоде'}
          </div>
        ) : null}
        {attention && r.status === 'done' ? (
          <div className="hint review-note" title={r.warnings.join('\n')}>
            <span className="badge review">проверить</span>{' '}
            {isOutOfPeriod(line.date, period)
              ? 'дата вне периода'
              : (r.warnings[0] ?? 'низкая уверенность распознавания')}
          </div>
        ) : null}
      </td>
      {r.status === 'pending' && !hasLine ? (
        <td colSpan={3} className="col-recognition">
          <span className="muted">
            <span className="spinner" aria-hidden="true" /> распознаётся…
          </span>
        </td>
      ) : r.status === 'failed' && !hasLine ? (
        <td colSpan={3} className="col-recognition">
          <span className="badge bad">не распознан</span> <span className="hint">{r.error}</span>
        </td>
      ) : (
        <>
          <td className={`col-date${isOutOfPeriod(line.date, period) ? ' out-of-period' : ''}`}>
            {line.date ? (
              <LineValue
                edited={edited('date')}
                evidence={r.date}
                suggested={line.suggested.date ? formatDate(line.suggested.date) : null}
              >
                {formatDate(line.date)}
              </LineValue>
            ) : (
              <Missing title="Дата не указана" />
            )}
            {r.time && !edited('date') ? <div className="hint">{r.time.value.slice(0, 5)}</div> : null}
          </td>
          <td className="col-amount">
            {line.amountKopecks !== null ? (
              <LineValue
                edited={edited('amountKopecks')}
                evidence={r.amountKopecks}
                suggested={suggestedAmount !== null ? formatMoney(suggestedAmount) : null}
              >
                {formatMoney(line.amountKopecks)}
              </LineValue>
            ) : (
              <Missing title="Сумма не указана" />
            )}
            {refund || isReturn(r) ? (
              <div className="hint">
                <span className="badge warn">возврат</span>
              </div>
            ) : null}
            {r.feeKopecks ? <div className="hint">комиссия {formatMoney(r.feeKopecks)}</div> : null}
          </td>
          <td className="col-seller">
            {line.details ? (
              <LineValue edited={edited('details')} evidence={r.seller} suggested={line.suggested.details}>
                {line.details}
              </LineValue>
            ) : (
              <Missing title="Детали платежа не указаны" />
            )}
            {line.comment ? <div className="hint line-comment">{line.comment}</div> : null}
            {!line.comment && r.sellerInn ? <div className="hint">ИНН {r.sellerInn.value}</div> : null}
          </td>
        </>
      )}
      <td className="col-category">
        {catalog ? (
          <CategoryPicker
            catalog={catalog}
            categoryCode={d.categoryCode}
            subcategoryCode={d.subcategoryCode}
            disabled={busy}
            onChange={props.onClassify}
          />
        ) : (
          <span className="muted">справочник загружается…</span>
        )}
        <div className="hint">
          {d.classificationSource === 'folder' ? <span className="badge">по папке</span> : null}
          {d.classificationSource === 'manual' ? <span className="badge ok">вручную</span> : null}{' '}
          {d.classificationNote}
        </div>
      </td>
      <td className="col-actions">
        <a className="button" href={props.reviewHref} title="Сверить строку с документом">
          {confirmed ? 'Открыть' : 'Проверить'}
        </a>
        <button
          type="button"
          className="icon danger"
          onClick={props.onDelete}
          disabled={busy}
          title="Убрать из периода"
        >
          Убрать
        </button>
      </td>
    </tr>
  )
}
