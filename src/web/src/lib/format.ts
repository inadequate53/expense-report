export function plural(n: number, forms: [string, string, string]): string {
  const mod10 = n % 10
  const mod100 = n % 100
  const form =
    mod10 === 1 && mod100 !== 11 ? 0 : mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14) ? 1 : 2
  return `${n} ${forms[form]}`
}

export function errorText(error: unknown): string {
  return error instanceof Error ? error.message : 'Неизвестная ошибка'
}

export function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError'
}

/** «2026-07-01» → «01.07.2026». */
export function formatDate(isoDate: string): string {
  const [year, month, day] = isoDate.split('-')
  return year && month && day ? `${day}.${month}.${year}` : isoDate
}

export function formatPeriodDates(startDate: string, endDate: string): string {
  return `${formatDate(startDate)} – ${formatDate(endDate)}`
}

export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} Б`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} КБ`
  if (bytes < 1024 * 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(1).replace('.', ',')} МБ`
  return `${(bytes / 1024 / 1024 / 1024).toFixed(2).replace('.', ',')} ГБ`
}

const MONTHS = [
  'январь',
  'февраль',
  'март',
  'апрель',
  'май',
  'июнь',
  'июль',
  'август',
  'сентябрь',
  'октябрь',
  'ноябрь',
  'декабрь',
]

function capitalize(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1)
}

/** Название по датам, как в шаблоне заказчика: «Июль 2026», «Июль - август 2026». */
export function suggestTitle(startDate: string, endDate: string): string {
  const [startYear, startMonth] = startDate.split('-').map(Number)
  const [endYear, endMonth] = endDate.split('-').map(Number)
  if (!startYear || !startMonth || !endYear || !endMonth) return ''

  const start = MONTHS[startMonth - 1]
  const end = MONTHS[endMonth - 1]
  if (startYear === endYear && startMonth === endMonth) return `${capitalize(start)} ${startYear}`
  if (startYear === endYear) return `${capitalize(start)} - ${end} ${startYear}`
  return `${capitalize(start)} ${startYear} - ${end} ${endYear}`
}

function toIsoDate(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return `${date.getFullYear()}-${month}-${day}`
}

/** Отчёт обычно собирают за прошлый месяц. */
export function previousMonth(today = new Date()): { startDate: string; endDate: string } {
  const start = new Date(today.getFullYear(), today.getMonth() - 1, 1)
  const end = new Date(today.getFullYear(), today.getMonth(), 0)
  return { startDate: toIsoDate(start), endDate: toIsoDate(end) }
}
