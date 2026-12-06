import type { ReactNode } from 'react'
import type { Catalog, DocumentItem, Period, RecognizedValue } from '../api/types'
import { formatDate, formatPeriodDates } from '../lib/format'
import { confidenceLabels, formatMoney, sourceLabels } from '../lib/recognition'
import { formatAmountInput, isOutOfPeriod, parseAmount, type LineDraft } from '../lib/review'
import { CategoryPicker } from './CategoryPicker'
import { RecognitionDetails } from './RecognitionDetails'
import { EditedIcon } from './Value'

interface Props {
  document: DocumentItem
  original: DocumentItem | undefined
  originalHref: string | null
  period: Period
  catalog: Catalog | null
  draft: LineDraft
  errors: Record<string, string[]>
  dirty: boolean
  busy: boolean
  hasNext: boolean
  onChange: (draft: LineDraft) => void
  onConfirm: () => void
  onSave: () => void
  onNext: () => void
  onUnconfirm: () => void
  onRecognize: () => void
  onDelete: () => void
}

function normalize(text: string): string {
  return text.trim().replace(/\s+/g, ' ')
}

/** Подсказка под полем: откуда значение или что было распознано до правки. */
function FieldHint({
  edited,
  suggested,
  evidence,
  recognized,
  empty,
  onRevert,
}: {
  edited: boolean
  suggested: string | null
  evidence: RecognizedValue<unknown> | null
  recognized: boolean
  empty: boolean
  onRevert: () => void
}) {
  if (edited) {
    return (
      <div className="field-hint edited">
        <EditedIcon /> {suggested !== null ? 'изменено вручную' : 'введено вручную'}
        {suggested !== null ? (
          <>
            {' '}
            · распознано: <b>{suggested}</b>{' '}
            <button type="button" className="link" onClick={onRevert}>
              Как распознано
            </button>
          </>
        ) : null}
      </div>
    )
  }
  if (evidence && !empty) {
    return (
      <div className="field-hint">
        <span className={`conf conf-${evidence.confidence}`} aria-hidden="true" /> {sourceLabels[evidence.source]},
        уверенность {confidenceLabels[evidence.confidence]}
      </div>
    )
  }
  if (recognized && empty) return <div className="field-hint missing">не найдено в документе — заполните вручную</div>
  return null
}

function Field({
  label,
  error,
  children,
  htmlFor,
}: {
  label: string
  error: string[] | undefined
  children: ReactNode
  htmlFor?: string
}) {
  return (
    <div className={`line-field${error ? ' invalid' : ''}`}>
      <label className="line-label" htmlFor={htmlFor}>
        {label}
      </label>
      {children}
      {error ? <div className="form-error">{error.join(' ')}</div> : null}
    </div>
  )
}

/** Строка расхода рядом с документом: поля, подсказки распознавания, предупреждения и действия. */
export function LineForm(props: Props) {
  const { document: d, draft, errors, period, catalog, busy, dirty } = props
  const r = d.recognition
  const { suggested } = d.line
  const recognized = r.status === 'done'
  const confirmed = d.line.status === 'confirmed'
  const duplicate = d.duplicateOfId !== null
  const amount = parseAmount(draft.amount)
  const amountEdited = !amount.ok || amount.kopecks !== suggested.amountKopecks
  const dateEdited = draft.date !== (suggested.date ?? '')
  const detailsEdited = normalize(draft.details) !== (suggested.details ?? '')
  const outOfPeriod = isOutOfPeriod(draft.date, period)
  const refund = amount.ok && amount.kopecks !== null && amount.kopecks < 0
  const set = (patch: Partial<LineDraft>) => props.onChange({ ...draft, ...patch })
  const disabled = busy || duplicate

  return (
    <div className="line-form">
      <div className="line-status">
        {confirmed ? (
          <span className="badge ok">✓ проверен</span>
        ) : (
          <span className="badge">не проверен</span>
        )}
        {confirmed && d.line.confirmedAt ? (
          <span className="hint">{new Date(d.line.confirmedAt).toLocaleString('ru-RU')}</span>
        ) : null}
        {dirty ? <span className="badge warn">есть несохранённые изменения</span> : null}
      </div>

      <div className="alerts">
        {duplicate ? (
          <div className="alert info">
            Дубликат: тот же файл уже есть в периоде
            {props.original ? (
              <>
                {' '}
                как <code>{props.original.sourcePath}</code>
              </>
            ) : null}
            . В отчёт попадёт оригинал.{' '}
            {props.originalHref ? <a href={props.originalHref}>Открыть оригинал</a> : null}
          </div>
        ) : null}
        {r.status === 'pending' ? (
          <div className="alert info">
            <span className="spinner" aria-hidden="true" /> Документ распознаётся — пустые поля заполнятся сами.
          </div>
        ) : null}
        {r.status === 'failed' ? (
          <div className="alert bad">Не удалось распознать: {r.error} Заполните строку по документу.</div>
        ) : null}
        {outOfPeriod ? (
          <div className="alert warn">
            Дата вне периода {formatPeriodDates(period.startDate, period.endDate)}. Проверьте дату или уберите
            документ из периода.
          </div>
        ) : null}
        {refund && !r.warnings.some((w) => /возврат/i.test(w)) ? (
          <div className="alert info">Возврат: сумма будет вычтена из итога.</div>
        ) : null}
        {recognized && r.warnings.length > 0 && !confirmed ? (
          <ul className="alert warn warnings">
            {r.warnings.map((warning) => (
              <li key={warning}>{warning}</li>
            ))}
          </ul>
        ) : null}
        {confirmed ? (
          <div className="alert ok">
            Строка подтверждена: повторное распознавание периода её не изменит.
          </div>
        ) : null}
      </div>

      <div className="line-grid">
        <Field label="Дата" error={errors.date} htmlFor="line-date">
          <input
            id="line-date"
            type="date"
            min="2000-01-01"
            max="2099-12-31"
            value={draft.date}
            disabled={disabled}
            onChange={(e) => set({ date: e.target.value })}
          />
          <FieldHint
            edited={dateEdited}
            suggested={suggested.date ? formatDate(suggested.date) : null}
            evidence={r.date}
            recognized={recognized}
            empty={!draft.date}
            onRevert={() => set({ date: suggested.date ?? '' })}
          />
        </Field>

        <Field label="Сумма, ₽" error={errors.amountKopecks} htmlFor="line-amount">
          <input
            id="line-amount"
            className="amount-input"
            inputMode="decimal"
            autoComplete="off"
            placeholder="0,00"
            value={draft.amount}
            disabled={disabled}
            onChange={(e) => set({ amount: e.target.value })}
            onBlur={() => {
              if (amount.ok && amount.kopecks !== null) set({ amount: formatAmountInput(amount.kopecks) })
            }}
          />
          <FieldHint
            edited={amountEdited}
            suggested={suggested.amountKopecks !== null ? formatMoney(suggested.amountKopecks) : null}
            evidence={r.amountKopecks}
            recognized={recognized}
            empty={draft.amount.trim() === ''}
            onRevert={() =>
              set({ amount: suggested.amountKopecks === null ? '' : formatAmountInput(suggested.amountKopecks) })
            }
          />
          {r.feeKopecks ? (
            <div className="field-hint">комиссия банка {formatMoney(r.feeKopecks)} — в сумму не входит</div>
          ) : null}
        </Field>
      </div>

      <Field label="Детали платежа" error={errors.details} htmlFor="line-details">
        <input
          id="line-details"
          maxLength={300}
          autoComplete="off"
          placeholder="Продавец или назначение платежа"
          value={draft.details}
          disabled={disabled}
          onChange={(e) => set({ details: e.target.value })}
        />
        <FieldHint
          edited={detailsEdited}
          suggested={suggested.details}
          evidence={r.seller}
          recognized={recognized}
          empty={draft.details.trim() === ''}
          onRevert={() => set({ details: suggested.details ?? '' })}
        />
      </Field>

      <Field label="Категория и подкатегория" error={errors.categoryCode ?? errors.subcategoryCode}>
        {catalog ? (
          <CategoryPicker
            catalog={catalog}
            categoryCode={draft.categoryCode}
            subcategoryCode={draft.subcategoryCode}
            disabled={disabled}
            onChange={(categoryCode, subcategoryCode) => set({ categoryCode, subcategoryCode })}
          />
        ) : (
          <span className="muted">справочник загружается…</span>
        )}
        <div className="field-hint">
          {d.classificationSource === 'folder' ? `по папке «${d.folder}»` : null}
          {d.classificationSource === 'manual' ? 'выбрано вручную' : null}
          {d.classificationNote ? ` · ${d.classificationNote}` : null}
        </div>
      </Field>

      <Field label="Комментарий" error={errors.comment} htmlFor="line-comment">
        <textarea
          id="line-comment"
          rows={2}
          maxLength={500}
          placeholder="Необязательно: для кого, зачем, номер договора"
          value={draft.comment}
          disabled={disabled}
          onChange={(e) => set({ comment: e.target.value })}
        />
      </Field>

      {errors[''] ? <div className="form-error">{errors[''].join(' ')}</div> : null}

      <div className="line-actions">
        {confirmed ? (
          <>
            <button
              type="button"
              className="primary"
              onClick={props.onConfirm}
              disabled={busy || (!dirty && !props.hasNext)}
              title="Ctrl+Enter"
            >
              {dirty ? (props.hasNext ? 'Сохранить и дальше' : 'Сохранить') : 'Дальше'}
            </button>
            <button type="button" onClick={props.onUnconfirm} disabled={busy}>
              Снять подтверждение
            </button>
          </>
        ) : (
          <>
            <button
              type="button"
              className="primary"
              onClick={props.onConfirm}
              disabled={disabled}
              title="Ctrl+Enter"
            >
              {props.hasNext ? 'Подтвердить и дальше' : 'Подтвердить'}
            </button>
            <button type="button" onClick={props.onSave} disabled={disabled || !dirty} title="Ctrl+S">
              Сохранить
            </button>
            <button type="button" onClick={props.onNext} disabled={busy || !props.hasNext} title="Ctrl+↓">
              Пропустить
            </button>
          </>
        )}
      </div>
      <div className="line-actions secondary">
        <button type="button" onClick={props.onRecognize} disabled={busy || r.status === 'pending'}>
          Распознать заново
        </button>
        <button type="button" className="danger" onClick={props.onDelete} disabled={busy}>
          Убрать из периода
        </button>
      </div>
      <div className="shortcuts hint">
        <kbd>Ctrl</kbd>+<kbd>Enter</kbd> подтвердить и дальше · <kbd>Ctrl</kbd>+<kbd>S</kbd> сохранить ·{' '}
        <kbd>Ctrl</kbd>+<kbd>↑</kbd>/<kbd>↓</kbd> предыдущий и следующий
      </div>

      <details className="line-details">
        <summary>Реквизиты распознавания и текст документа</summary>
        <RecognitionDetails document={d} />
      </details>
    </div>
  )
}
