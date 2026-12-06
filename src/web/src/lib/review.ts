import type { Catalog, DocumentItem, LineField, Period } from '../api/types'
import type { ReviewQueue } from './router'

/** Значения формы строки расхода — как их видит пользователь, до разбора. */
export interface LineDraft {
  id: string
  /** yyyy-MM-dd или пустая строка. */
  date: string
  /** «1234,50», «-500» или пустая строка. */
  amount: string
  details: string
  comment: string
  categoryCode: string | null
  subcategoryCode: string | null
}

export function toDraft(d: DocumentItem): LineDraft {
  const { line } = d
  return {
    id: d.id,
    date: line.date ?? '',
    amount: line.amountKopecks === null ? '' : formatAmountInput(line.amountKopecks),
    details: line.details ?? '',
    comment: line.comment ?? '',
    categoryCode: d.categoryCode,
    subcategoryCode: d.subcategoryCode,
  }
}

export function sameDraft(a: LineDraft | null, b: LineDraft | null): boolean {
  if (a === b) return true
  if (!a || !b) return false
  return (
    a.id === b.id &&
    a.date === b.date &&
    a.amount.trim() === b.amount.trim() &&
    a.details.trim() === b.details.trim() &&
    a.comment.trim() === b.comment.trim() &&
    a.categoryCode === b.categoryCode &&
    a.subcategoryCode === b.subcategoryCode
  )
}

/** 123450 → «1234,50»; −50000 → «-500,00». Без разделителей разрядов — так удобнее править. */
export function formatAmountInput(kopecks: number): string {
  const sign = kopecks < 0 ? '-' : ''
  return `${sign}${(Math.abs(kopecks) / 100).toFixed(2).replace('.', ',')}`
}

/** Не больше миллиарда рублей — так же проверяет сервер. */
const MAX_KOPECKS = 100_000_000_000

export type ParsedAmount = { ok: true; kopecks: number | null } | { ok: false; error: string }

/**
 * Сумма из поля ввода: «1 234,50», «1234.5», «-500», «−500 ₽». Пустое поле — суммы нет.
 * Минус означает возврат: такая сумма вычитается из итога.
 */
export function parseAmount(text: string): ParsedAmount {
  const cleaned = text
    .replace(/[\s\u00a0\u202f]/g, '')
    .replace(/₽|руб\.?|р\.?$/giu, '')
    .replace(/[\u2212\u2012\u2013\u2014]/g, '-')
  if (cleaned === '') return { ok: true, kopecks: null }
  const match = /^([+-]?)(\d+)(?:[.,](\d{1,2}))?$/.exec(cleaned)
  if (!match) return { ok: false, error: 'Введите сумму числом, например 1234,50. Для возврата — со знаком минус.' }
  const [, sign, rubles, fraction = ''] = match
  const kopecks = Number(rubles) * 100 + Number(fraction.padEnd(2, '0'))
  if (kopecks > MAX_KOPECKS) return { ok: false, error: 'Слишком большая сумма.' }
  return { ok: true, kopecks: sign === '-' ? -kopecks : kopecks }
}

export function isOutOfPeriod(date: string | null, period: Pick<Period, 'startDate' | 'endDate'>): boolean {
  return date !== null && date !== '' && (date < period.startDate || date > period.endDate)
}

export function isConfirmed(d: DocumentItem): boolean {
  return d.line.status === 'confirmed'
}

/**
 * Строке нужно внимание человека: распознавание не удалось или сомнительно, либо дата вне периода.
 * Подтверждённые строки и дубликаты не считаются — так же считает сервер.
 */
export function needsAttention(d: DocumentItem, period: Pick<Period, 'startDate' | 'endDate'>): boolean {
  if (d.duplicateOfId !== null || isConfirmed(d) || d.recognition.status === 'pending') return false
  return d.recognition.status === 'failed' || d.recognition.needsReview || isOutOfPeriod(d.line.date, period)
}

export function inQueue(d: DocumentItem, queue: ReviewQueue, period: Pick<Period, 'startDate' | 'endDate'>): boolean {
  if (d.duplicateOfId !== null) return false
  if (queue === 'attention') return needsAttention(d, period)
  if (queue === 'new') return !isConfirmed(d)
  return true
}

export const queueLabels: Record<ReviewQueue, string> = {
  attention: 'Требуют внимания',
  new: 'Не проверены',
  all: 'Все строки',
}

/** Порядок очереди — как в таблице периода по папкам: документы одной подкатегории идут подряд. */
export function compareByPath(a: DocumentItem, b: DocumentItem): number {
  return a.sourcePath.localeCompare(b.sourcePath, 'ru', { numeric: true })
}

export interface LineProblem {
  field: LineField | 'categoryCode' | 'subcategoryCode' | ''
  message: string
}

/** Чего не хватает, чтобы подтвердить строку. Повторяет проверку сервера, чтобы подсказать заранее. */
export function draftProblems(draft: LineDraft, catalog: Catalog | null, duplicate: boolean): LineProblem[] {
  const problems: LineProblem[] = []
  if (duplicate) problems.push({ field: '', message: 'Это дубликат: в отчёт попадёт оригинал того же файла.' })
  if (!draft.date) problems.push({ field: 'date', message: 'Укажите дату.' })
  const amount = parseAmount(draft.amount)
  if (!amount.ok) problems.push({ field: 'amountKopecks', message: amount.error })
  else if (amount.kopecks === null) problems.push({ field: 'amountKopecks', message: 'Укажите сумму.' })
  else if (amount.kopecks === 0) problems.push({ field: 'amountKopecks', message: 'Сумма не может быть нулевой.' })
  if (!draft.details.trim()) {
    problems.push({ field: 'details', message: 'Укажите детали платежа: продавца или назначение.' })
  }
  const category = catalog?.categories.find((c) => c.code === draft.categoryCode)
  if (!category) problems.push({ field: 'categoryCode', message: 'Выберите категорию.' })
  else if (!category.subcategories.some((s) => s.code === draft.subcategoryCode)) {
    problems.push({ field: 'subcategoryCode', message: 'Выберите подкатегорию.' })
  }
  return problems
}
