import type {
  Catalog,
  DocumentItem,
  ImportResult,
  LineInput,
  Period,
  PeriodInput,
  PeriodListItem,
  RecognitionText,
  Rotation,
  SystemStatus,
} from './types'

/** Без этого заголовка API не принимает изменяющие запросы (защита от CSRF). */
const CLIENT_HEADER = { name: 'X-Requested-With', value: 'ExpenseReport' }

const OFFLINE_MESSAGE = 'Сервер приложения не отвечает. Проверьте, что он запущен.'

interface ProblemDetails {
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

export class ApiError extends Error {
  readonly status: number
  /** Ошибки по полям формы: { title: ['Укажите название периода.'] }. */
  readonly errors: Record<string, string[]>

  constructor(status: number, message: string, errors: Record<string, string[]> = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.errors = errors
  }
}

function toApiError(status: number, body: string): ApiError {
  let message = `Ошибка сервера (${status})`
  try {
    const problem = JSON.parse(body) as ProblemDetails
    return new ApiError(status, problem.detail ?? problem.title ?? message, problem.errors ?? {})
  } catch {
    if (status === 413) message = 'Слишком большая загрузка. Загрузите файлы частями.'
    return new ApiError(status, message)
  }
}

async function request<T>(method: string, path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (method !== 'GET') headers[CLIENT_HEADER.name] = CLIENT_HEADER.value
  if (body !== undefined) headers['Content-Type'] = 'application/json'

  let response: Response
  try {
    response = await fetch(path, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
      signal,
    })
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error
    throw new ApiError(0, OFFLINE_MESSAGE)
  }

  if (!response.ok) throw toApiError(response.status, await response.text())
  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

export interface UploadItem {
  file: File
  /** Путь внутри выбранной папки: «Июль/01_Обеспечение/Интернет/чек.pdf». */
  path: string
}

/**
 * Загрузка через XMLHttpRequest: в отличие от fetch, он сообщает, сколько байтов уже отправлено.
 * onProgress получает долю от 0 до 1.
 */
function upload(
  periodId: string,
  items: UploadItem[],
  onProgress: (fraction: number) => void,
  signal?: AbortSignal,
): Promise<ImportResult> {
  return new Promise((resolve, reject) => {
    const form = new FormData()
    for (const item of items) {
      form.append('paths', item.path)
      form.append('files', item.file, item.file.name)
    }

    const xhr = new XMLHttpRequest()
    xhr.open('POST', `/api/periods/${periodId}/documents`)
    xhr.setRequestHeader('Accept', 'application/json')
    xhr.setRequestHeader(CLIENT_HEADER.name, CLIENT_HEADER.value)
    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable && event.total > 0) onProgress(event.loaded / event.total)
    }
    xhr.onload = () => {
      if (xhr.status >= 200 && xhr.status < 300) resolve(JSON.parse(xhr.responseText) as ImportResult)
      else reject(toApiError(xhr.status, xhr.responseText))
    }
    xhr.onerror = () => reject(new ApiError(0, OFFLINE_MESSAGE))
    xhr.onabort = () => reject(new DOMException('Загрузка отменена', 'AbortError'))
    signal?.addEventListener('abort', () => xhr.abort(), { once: true })
    xhr.send(form)
  })
}

const PAGE_WIDTHS = [800, 1200, 1600, 2400, 3200]

function snapWidth(width: number): number {
  return PAGE_WIDTHS.find((w) => w >= width) ?? PAGE_WIDTHS[PAGE_WIDTHS.length - 1]
}

export const api = {
  health: (signal?: AbortSignal) => request<SystemStatus>('GET', '/api/health', undefined, signal),
  catalog: (signal?: AbortSignal) => request<Catalog>('GET', '/api/catalog', undefined, signal),

  periods: (signal?: AbortSignal) => request<PeriodListItem[]>('GET', '/api/periods', undefined, signal),
  period: (id: string, signal?: AbortSignal) =>
    request<Period>('GET', `/api/periods/${id}`, undefined, signal),
  createPeriod: (input: PeriodInput) => request<Period>('POST', '/api/periods', input),
  updatePeriod: (id: string, input: PeriodInput) => request<Period>('PUT', `/api/periods/${id}`, input),
  deletePeriod: (id: string) => request<void>('DELETE', `/api/periods/${id}`),

  documents: (periodId: string, signal?: AbortSignal) =>
    request<DocumentItem[]>('GET', `/api/periods/${periodId}/documents`, undefined, signal),
  upload,
  classifyDocument: (id: string, categoryCode: string | null, subcategoryCode: string | null) =>
    request<DocumentItem>('PATCH', `/api/documents/${id}`, { categoryCode, subcategoryCode }),
  deleteDocument: (id: string) => request<void>('DELETE', `/api/documents/${id}`),
  updateLine: (id: string, input: LineInput) => request<DocumentItem>('PUT', `/api/documents/${id}/line`, input),
  rotateDocument: (id: string, degrees: Rotation) =>
    request<DocumentItem>('PUT', `/api/documents/${id}/rotation`, { degrees }),
  /** Подтвердить строки, распознанные уверенно и заполненные полностью. */
  confirmConfident: (periodId: string) =>
    request<{ confirmed: number }>('POST', `/api/periods/${periodId}/confirm`),
  /**
   * Картинка страницы от DocEngine. Поворот в адресе делает картинку неизменной — браузер берёт её из кэша.
   * Ширина округляется до нескольких значений, чтобы не плодить варианты.
   */
  pageUrl: (id: string, page: number, width: number, rotation: Rotation) =>
    `/api/documents/${id}/pages/${page}?width=${snapWidth(width)}&rotation=${rotation}`,

  /** Распознать документы периода заново: все или только с ошибками и пометкой «проверить». */
  recognizePeriod: (periodId: string, onlyProblems: boolean) =>
    request<{ queued: number }>('POST', `/api/periods/${periodId}/recognize`, { onlyProblems }),
  recognizeDocument: (id: string) => request<{ queued: number }>('POST', `/api/documents/${id}/recognize`),
  recognitionText: (id: string, signal?: AbortSignal) =>
    request<RecognitionText>('GET', `/api/documents/${id}/recognition`, undefined, signal),
}
