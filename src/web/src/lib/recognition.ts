import type {
  DocEngineCapability,
  DocEngineHealth,
  DocumentItem,
  FieldConfidence,
  FieldSource,
  Recognition,
  RecognizedValue,
  SettlementType,
} from '../api/types'
import { formatDate } from './format'

export const sourceLabels: Record<FieldSource, string> = {
  qr: 'QR-код чека',
  pdfText: 'текст PDF',
  ocr: 'распознанный текст (OCR)',
  fileName: 'имя файла',
}

export const confidenceLabels: Record<FieldConfidence, string> = {
  high: 'высокая',
  medium: 'средняя',
  low: 'низкая',
}

export const operationLabels: Record<SettlementType, string> = {
  income: 'приход',
  incomeReturn: 'возврат прихода',
  expense: 'расход',
  expenseReturn: 'возврат расхода',
}

/** Подсказка к значению: откуда взято и насколько можно доверять. */
export function evidenceTitle(field: RecognizedValue<unknown>): string {
  return `Источник: ${sourceLabels[field.source]}. Уверенность: ${confidenceLabels[field.confidence]}.`
}

const money = new Intl.NumberFormat('ru-RU', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

/** 123450 → «1 234,50 ₽»; у возврата — «−1 234,50 ₽». */
/** Без этих возможностей DocEngine не распознаёт чеки: значит, в его окружение не установлены пакеты. */
const REQUIRED_CAPABILITIES: DocEngineCapability[] = ['qr', 'pdf_text', 'ocr']

export const SETUP_HINT =
  'Закройте приложение и выполните scripts\\setup.ps1 — документы распознаются после запуска.'

/** DocEngine запущен, но распознавание работать не будет: не хватает пакетов Python. */
export function docEngineIncomplete(health: DocEngineHealth | null): boolean {
  if (health?.status !== 'running' || health.capabilities === null) return false
  return REQUIRED_CAPABILITIES.some((code) => !health.capabilities?.includes(code))
}

export function formatMoney(kopecks: number): string {
  return `${kopecks < 0 ? '−' : ''}${money.format(Math.abs(kopecks) / 100)} ₽`
}

export function isReturn(recognition: Recognition): boolean {
  const operation = recognition.operation?.value
  return operation === 'incomeReturn' || operation === 'expenseReturn'
}

/**
 * Текст, по которому ищет строка поиска: путь, детали платежа, комментарий, продавец, ИНН,
 * сумма и дата строки в разных написаниях.
 */
export function searchText(d: DocumentItem): string {
  const r = d.recognition
  const { line } = d
  const parts = [
    d.sourcePath,
    line.details,
    line.comment,
    r.seller?.value,
    r.sellerInn?.value,
    r.fn?.value,
    r.fd?.value,
  ]
  if (line.amountKopecks !== null) {
    const rubles = Math.abs(line.amountKopecks) / 100
    parts.push(formatMoney(line.amountKopecks), rubles.toFixed(2), rubles.toFixed(2).replace('.', ','))
  }
  if (line.date) parts.push(line.date, formatDate(line.date))
  return parts
    .filter((part): part is string => Boolean(part))
    .join('\n')
    .toLocaleLowerCase('ru')
    .replace(/\u00a0|\u202f/g, ' ')
}

export type SortKey = 'path' | 'date' | 'amount'

export function compareDocuments(a: DocumentItem, b: DocumentItem, key: SortKey): number {
  if (key === 'date') {
    const left = `${a.line.date ?? '9999'}${a.recognition.time?.value ?? ''}`
    const right = `${b.line.date ?? '9999'}${b.recognition.time?.value ?? ''}`
    if (left !== right) return left < right ? -1 : 1
  }
  if (key === 'amount') {
    const left = a.line.amountKopecks ?? Number.MIN_SAFE_INTEGER
    const right = b.line.amountKopecks ?? Number.MIN_SAFE_INTEGER
    if (left !== right) return right - left
  }
  return a.sourcePath.localeCompare(b.sourcePath, 'ru', { numeric: true })
}
