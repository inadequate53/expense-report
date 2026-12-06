import { useSyncExternalStore } from 'react'

/** Очереди экрана проверки: требуют внимания, не проверены, все строки периода. */
export type ReviewQueue = 'attention' | 'new' | 'all'

const QUEUES: ReviewQueue[] = ['attention', 'new', 'all']

/** Простая маршрутизация по адресу после «#»: так работают кнопки «Назад» и закладки. */
export type Route =
  | { name: 'periods' }
  | { name: 'period'; id: string }
  | { name: 'review'; periodId: string; documentId: string | null; queue: ReviewQueue }
  | { name: 'system' }

export const href = {
  periods: '#/',
  period: (id: string) => `#/periods/${id}`,
  review: (periodId: string, documentId: string | null = null, queue: ReviewQueue = 'new') =>
    `#/periods/${periodId}/review${documentId ? `/${documentId}` : ''}?queue=${queue}`,
  system: '#/system',
}

const GUID = '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'

export function parseRoute(hash: string): Route {
  const [path, query = ''] = hash.replace(/^#/, '').split('?')
  const period = new RegExp(`^/periods/(${GUID})$`, 'i').exec(path)
  if (period) return { name: 'period', id: period[1] }
  const review = new RegExp(`^/periods/(${GUID})/review(?:/(${GUID}))?$`, 'i').exec(path)
  if (review) {
    const queue = new URLSearchParams(query).get('queue')
    return {
      name: 'review',
      periodId: review[1],
      documentId: review[2] ?? null,
      queue: QUEUES.find((q) => q === queue) ?? 'new',
    }
  }
  if (path === '/system') return { name: 'system' }
  return { name: 'periods' }
}

function subscribe(onChange: () => void): () => void {
  window.addEventListener('hashchange', onChange)
  return () => window.removeEventListener('hashchange', onChange)
}

export function useRoute(): Route {
  const hash = useSyncExternalStore(subscribe, () => window.location.hash)
  return parseRoute(hash)
}

export function navigate(to: string): void {
  window.location.hash = to
}

/** Сменить адрес без новой записи в истории — для переходов между документами очереди. */
export function replace(to: string): void {
  const url = new URL(window.location.href)
  url.hash = to
  window.location.replace(url.toString())
}
