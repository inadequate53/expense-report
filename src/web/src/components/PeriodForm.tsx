import { useState, type FormEvent } from 'react'
import { ApiError } from '../api/client'
import type { PeriodInput } from '../api/types'
import { errorText, previousMonth, suggestTitle } from '../lib/format'

interface Props {
  /** Для изменения существующего периода. Без него — новый период за прошлый месяц. */
  initial?: PeriodInput
  submitLabel: string
  onSubmit: (input: PeriodInput) => Promise<void>
  onCancel?: () => void
}

export function PeriodForm({ initial, submitLabel, onSubmit, onCancel }: Props) {
  const defaults = initial ?? previousMonth()
  const [startDate, setStartDate] = useState(defaults.startDate)
  const [endDate, setEndDate] = useState(defaults.endDate)
  const [title, setTitle] = useState(initial?.title ?? suggestTitle(defaults.startDate, defaults.endDate))
  // Пока пользователь сам не изменил название, оно подстраивается под даты.
  const [titleEdited, setTitleEdited] = useState(Boolean(initial))
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [formError, setFormError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  function changeDates(start: string, end: string) {
    setStartDate(start)
    setEndDate(end)
    if (!titleEdited) setTitle(suggestTitle(start, end))
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setErrors({})
    setFormError(null)
    try {
      await onSubmit({ title: title.trim(), startDate, endDate })
    } catch (error) {
      if (error instanceof ApiError && Object.keys(error.errors).length > 0) setErrors(error.errors)
      else setFormError(errorText(error))
    } finally {
      setSaving(false)
    }
  }

  return (
    <form className="card period-form" onSubmit={submit} noValidate>
      <label className="field field-wide">
        <span>Название</span>
        <input
          value={title}
          maxLength={120}
          placeholder="Например, Июль - август 2026"
          onChange={(e) => {
            setTitle(e.target.value)
            setTitleEdited(true)
          }}
        />
        <FieldError messages={errors.title} />
      </label>
      <label className="field">
        <span>Начало</span>
        <input type="date" value={startDate} onChange={(e) => changeDates(e.target.value, endDate)} />
        <FieldError messages={errors.startDate} />
      </label>
      <label className="field">
        <span>Конец</span>
        <input type="date" value={endDate} onChange={(e) => changeDates(startDate, e.target.value)} />
        <FieldError messages={errors.endDate} />
      </label>
      <div className="form-actions">
        <button type="submit" className="primary" disabled={saving}>
          {saving ? 'Сохранение…' : submitLabel}
        </button>
        {onCancel ? (
          <button type="button" onClick={onCancel} disabled={saving}>
            Отмена
          </button>
        ) : null}
      </div>
      {formError ? <div className="form-error">{formError}</div> : null}
      <div className="hint field-wide">
        Название попадёт в заголовок листа «Траты». Даты любые, не обязательно границы месяца.
      </div>
    </form>
  )
}

function FieldError({ messages }: { messages?: string[] }) {
  return messages?.length ? <span className="field-error">{messages[0]}</span> : null
}
