import { useEffect, useMemo, useRef, useState } from 'react'
import { ApiError, api } from '../api/client'
import type { Catalog, DocumentItem, Period, Rotation } from '../api/types'
import { DocumentViewer } from '../components/DocumentViewer'
import { LineForm } from '../components/LineForm'
import { errorText, formatDate, isAbort, plural } from '../lib/format'
import { formatMoney } from '../lib/recognition'
import {
  compareByPath,
  draftProblems,
  inQueue,
  isConfirmed,
  needsAttention,
  parseAmount,
  queueLabels,
  sameDraft,
  toDraft,
  type LineDraft,
} from '../lib/review'
import { href, navigate, replace, type ReviewQueue } from '../lib/router'

const QUEUES: ReviewQueue[] = ['attention', 'new', 'all']

/** Как часто обновлять документы, пока часть из них распознаётся. */
const RECOGNITION_POLL_MS = 2500

interface Props {
  periodId: string
  documentId: string | null
  queue: ReviewQueue
  catalog: Catalog | null
}

interface Notice {
  tone: 'ok' | 'info' | 'error'
  text: string
}

/** Очередь фиксируется при входе: подтверждённый документ не пропадает из списка, пока по нему идёт работа. */
interface Snapshot {
  queue: ReviewQueue
  ids: string[]
}

function buildQueue(documents: DocumentItem[], queue: ReviewQueue, period: Period): string[] {
  return documents
    .filter((d) => inQueue(d, queue, period))
    .sort(compareByPath)
    .map((d) => d.id)
}

function groupErrors(problems: { field: string; message: string }[]): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  for (const problem of problems) (errors[problem.field] ??= []).push(problem.message)
  return errors
}

/** Экран проверки: документ слева, строка расхода справа, очередь документов сбоку. */
export function ReviewPage({ periodId, documentId, queue, catalog }: Props) {
  const [period, setPeriod] = useState<Period | null>(null)
  const [documents, setDocuments] = useState<DocumentItem[] | null>(null)
  const [loadError, setLoadError] = useState<{ message: string; notFound: boolean } | null>(null)
  const [snapshot, setSnapshot] = useState<Snapshot | null>(null)
  const [draft, setDraft] = useState<LineDraft | null>(null)
  const [shownBase, setShownBase] = useState<LineDraft | null>(null)
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([api.period(periodId, controller.signal), api.documents(periodId, controller.signal)])
      .then(([p, docs]) => {
        setPeriod(p)
        setDocuments(docs)
      })
      .catch((e: unknown) => {
        if (isAbort(e)) return
        setLoadError({ message: errorText(e), notFound: e instanceof ApiError && e.status === 404 })
      })
    return () => controller.abort()
  }, [periodId])

  const pending = documents?.some((d) => d.recognition.status === 'pending') ?? false

  // Пока документы распознаются, обновляем их: пустые поля строк заполнятся без перезагрузки страницы.
  useEffect(() => {
    if (!pending) return
    let controller: AbortController | null = null
    const timer = window.setInterval(() => {
      if (controller) return
      const current = new AbortController()
      controller = current
      api
        .documents(periodId, current.signal)
        .then(setDocuments)
        .catch(() => {
          // Сервер может быть временно недоступен — попробуем на следующем шаге.
        })
        .finally(() => {
          if (controller === current) controller = null
        })
    }, RECOGNITION_POLL_MS)
    return () => {
      window.clearInterval(timer)
      controller?.abort()
    }
  }, [periodId, pending])

  const byId = useMemo(() => new Map((documents ?? []).map((d) => [d.id, d])), [documents])

  // Очередь пересчитывается при входе и при смене вкладки.
  if (period && documents && snapshot?.queue !== queue) {
    setSnapshot({ queue, ids: buildQueue(documents, queue, period) })
  }

  const ids = snapshot?.ids.filter((id) => byId.has(id)) ?? []
  const currentId = documentId ?? ids[0] ?? null
  const current = currentId ? (byId.get(currentId) ?? null) : null
  const index = currentId ? ids.indexOf(currentId) : -1
  const nextId = index >= 0 ? (ids[index + 1] ?? null) : (ids[0] ?? null)
  const prevId = index > 0 ? ids[index - 1] : null

  // Форма следует за документом: при переходе — значения нового документа; если документ обновился
  // (например, распознался), а пользователь ничего не менял — свежие значения.
  const base = current ? toDraft(current) : null
  if (!sameDraft(base, shownBase)) {
    const switched = base?.id !== shownBase?.id
    setShownBase(base)
    if (switched || !draft || sameDraft(draft, shownBase)) setDraft(base)
    if (switched) setErrors({})
  }
  const dirty = draft !== null && base !== null && draft.id === base.id && !sameDraft(draft, base)

  // Несохранённые правки сохраняются при любом уходе с документа: кнопкой «Назад», по ссылке, закрытием экрана.
  const latest = useRef<{ draft: LineDraft | null; dirty: boolean }>({ draft: null, dirty: false })
  useEffect(() => {
    latest.current = { draft, dirty }
  })
  useEffect(
    () => () => {
      const { draft: unsaved, dirty: changed } = latest.current
      if (!unsaved || !changed) return
      latest.current = { draft: unsaved, dirty: false }
      const amount = parseAmount(unsaved.amount)
      if (!amount.ok) return
      api
        .updateLine(unsaved.id, toInput(unsaved, amount.kopecks, null))
        .then((updated) => setDocuments((docs) => docs?.map((d) => (d.id === updated.id ? updated : d)) ?? docs))
        .catch((e: unknown) => setNotice({ tone: 'error', text: `Правки не сохранены: ${errorText(e)}` }))
    },
    [currentId],
  )

  // Новый документ — форма с начала.
  const aside = useRef<HTMLElement | null>(null)
  useEffect(() => {
    aside.current?.scrollTo(0, 0)
  }, [currentId])

  // Адрес всегда указывает на открытый документ — его можно добавить в закладки или обновить страницу.
  useEffect(() => {
    if (!documentId && currentId) replace(href.review(periodId, currentId, queue))
  }, [documentId, currentId, periodId, queue])

  function applyUpdate(updated: DocumentItem) {
    setDocuments((docs) => docs?.map((d) => (d.id === updated.id ? updated : d)) ?? docs)
  }

  function open(id: string | null, nextQueue: ReviewQueue = queue) {
    replace(href.review(periodId, id, nextQueue))
  }

  /** Сохраняет форму. confirm: true — подтвердить, false — снять подтверждение, null — оставить как есть. */
  async function save(confirm: boolean | null): Promise<DocumentItem | null> {
    if (!draft || !current) return null
    const amount = parseAmount(draft.amount)
    if (!amount.ok) {
      setErrors({ amountKopecks: [amount.error] })
      return null
    }
    if (confirm === true) {
      const problems = draftProblems(draft, catalog, current.duplicateOfId !== null)
      if (problems.length > 0) {
        setErrors(groupErrors(problems))
        return null
      }
    }

    setBusy(true)
    setErrors({})
    setNotice(null)
    try {
      const updated = await api.updateLine(draft.id, toInput(draft, amount.kopecks, confirm))
      const saved = toDraft(updated)
      latest.current = { draft: saved, dirty: false }
      applyUpdate(updated)
      setDraft(saved)
      return updated
    } catch (e) {
      if (e instanceof ApiError && Object.keys(e.errors).length > 0) setErrors(e.errors)
      else setNotice({ tone: 'error', text: errorText(e) })
      return null
    } finally {
      setBusy(false)
    }
  }

  async function goTo(id: string | null) {
    if (!id || busy) return
    if (dirty && !(await save(null))) return
    open(id)
  }

  async function confirmAndNext() {
    if (!current || busy) return
    if (isConfirmed(current) && !dirty) {
      if (nextId) open(nextId)
      return
    }
    const saved = await save(isConfirmed(current) ? null : true)
    if (!saved) return
    if (nextId) {
      open(nextId)
      return
    }
    const left = (documents ?? []).filter(
      (d) => d.duplicateOfId === null && d.id !== saved.id && !isConfirmed(d),
    ).length
    setNotice({
      tone: 'ok',
      text:
        left > 0
          ? `Очередь «${queueLabels[queue]}» пройдена. Не проверено ещё: ${plural(left, ['строка', 'строки', 'строк'])}.`
          : 'Все строки периода проверены.',
    })
  }

  async function switchQueue(next: ReviewQueue) {
    if (!period || !documents || busy) return
    if (dirty && !(await save(null))) return
    const nextIds = buildQueue(documents, next, period)
    setSnapshot({ queue: next, ids: nextIds })
    setNotice(null)
    open(currentId && nextIds.includes(currentId) ? currentId : (nextIds[0] ?? null), next)
  }

  async function leave() {
    if (dirty && !(await save(null))) return
    navigate(href.period(periodId))
  }

  function rotate(rotation: Rotation) {
    if (!current) return
    const previous = current.rotation
    applyUpdate({ ...current, rotation })
    api.rotateDocument(current.id, rotation).catch((e: unknown) => {
      applyUpdate({ ...current, rotation: previous })
      setNotice({ tone: 'error', text: `Поворот не сохранён: ${errorText(e)}` })
    })
  }

  async function recognize() {
    if (!current || busy) return
    if (dirty && !(await save(null))) return
    if (
      isConfirmed(current) &&
      !window.confirm(
        'Распознать документ заново?\n\nПодтверждение будет снято. Поля, исправленные вручную, сохранятся.',
      )
    )
      return
    setBusy(true)
    setNotice(null)
    try {
      await api.recognizeDocument(current.id)
      setDocuments(await api.documents(periodId))
      setNotice({ tone: 'info', text: 'Документ отправлен на распознавание.' })
    } catch (e) {
      setNotice({ tone: 'error', text: errorText(e) })
    } finally {
      setBusy(false)
    }
  }

  async function remove() {
    if (!current || busy) return
    const question = `Убрать «${current.fileName}» из периода?\n\nОригинал на вашем диске не изменится.`
    if (!window.confirm(question)) return
    setBusy(true)
    setNotice(null)
    try {
      await api.deleteDocument(current.id)
      latest.current = { draft: null, dirty: false }
      const target = nextId ?? prevId
      setSnapshot((s) => s && { ...s, ids: s.ids.filter((id) => id !== current.id) })
      setDocuments(await api.documents(periodId))
      open(target)
    } catch (e) {
      setNotice({ tone: 'error', text: errorText(e) })
    } finally {
      setBusy(false)
    }
  }

  // Горячие клавиши: обработчики берутся из последней отрисовки.
  const keys = useRef({ confirmAndNext, save, goTo, nextId, prevId, dirty })
  useEffect(() => {
    keys.current = { confirmAndNext, save, goTo, nextId, prevId, dirty }
  })
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey) || event.altKey) return
      const k = keys.current
      if (event.key === 'Enter') {
        event.preventDefault()
        void k.confirmAndNext()
      } else if (event.code === 'KeyS') {
        event.preventDefault()
        if (k.dirty) void k.save(null)
      } else if (event.key === 'ArrowDown') {
        event.preventDefault()
        void k.goTo(k.nextId)
      } else if (event.key === 'ArrowUp') {
        event.preventDefault()
        void k.goTo(k.prevId)
      }
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  // Предупреждаем, если закрыть вкладку с несохранёнными правками.
  useEffect(() => {
    if (!dirty) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [dirty])

  if (loadError) {
    return (
      <section>
        <a href={href.periods} className="back-link">
          ← Все периоды
        </a>
        <div className="card error">
          {loadError.notFound ? 'Период не найден: возможно, его удалили.' : loadError.message}
        </div>
      </section>
    )
  }

  if (!period || !documents || !snapshot) return <div className="muted">Загрузка…</div>

  const lines = documents.filter((d) => d.duplicateOfId === null)
  const confirmedLines = lines.filter(isConfirmed)
  const confirmedAmount = confirmedLines.reduce((sum, d) => sum + (d.line.amountKopecks ?? 0), 0)
  const percent = Math.round((confirmedLines.length / Math.max(1, lines.length)) * 100)
  const counts = Object.fromEntries(
    QUEUES.map((q) => [q, documents.filter((d) => inQueue(d, q, period)).length]),
  ) as Record<ReviewQueue, number>

  return (
    <div className="review-page">
      <div className="review-bar">
        <a
          href={href.period(periodId)}
          className="back-link"
          onClick={(event) => {
            event.preventDefault()
            void leave()
          }}
        >
          ← {period.title}
        </a>
        <div className="queue-tabs" role="tablist" aria-label="Очередь проверки">
          {QUEUES.map((q) => (
            <button
              type="button"
              role="tab"
              key={q}
              aria-selected={q === queue}
              className={q === queue ? 'active' : ''}
              onClick={() => void switchQueue(q)}
              title={q === queue ? 'Обновить очередь' : undefined}
            >
              {queueLabels[q]} <b>{counts[q]}</b>
            </button>
          ))}
        </div>
        <div className="review-progress" title={`Сумма подтверждённых строк: ${formatMoney(confirmedAmount)}`}>
          <span>
            Проверено <b>{confirmedLines.length}</b> из {lines.length}
          </span>
          <div className="progress" role="progressbar" aria-valuemin={0} aria-valuemax={100} aria-valuenow={percent}>
            <div className="progress-bar ok" style={{ width: `${percent}%` }} />
          </div>
        </div>
        <div className="review-nav">
          <button type="button" onClick={() => void goTo(prevId)} disabled={!prevId || busy} title="Ctrl+↑">
            ‹ Назад
          </button>
          <span className="muted">
            {index >= 0 ? `${index + 1} из ${ids.length}` : ids.length > 0 ? 'вне очереди' : '—'}
          </span>
          <button type="button" onClick={() => void goTo(nextId)} disabled={!nextId || busy} title="Ctrl+↓">
            Далее ›
          </button>
        </div>
      </div>

      {notice ? (
        <div className={`card notice notice-${notice.tone}`}>
          <span>{notice.text}</span>
          {notice.tone === 'ok' ? (
            <span className="actions">
              {counts.new > 0 && queue !== 'new' ? (
                <button type="button" onClick={() => void switchQueue('new')}>
                  Непроверенные: {counts.new}
                </button>
              ) : null}
              <button type="button" onClick={() => void leave()}>
                К периоду
              </button>
            </span>
          ) : null}
          <button type="button" className="icon" onClick={() => setNotice(null)} aria-label="Скрыть">
            ×
          </button>
        </div>
      ) : null}

      {!current ? (
        <div className="card empty-state review-empty">
          {lines.length === 0 ? (
            <p>В периоде пока нет документов для проверки.</p>
          ) : confirmedLines.length === lines.length ? (
            <p>
              Все строки периода проверены: {plural(lines.length, ['строка', 'строки', 'строк'])} на{' '}
              {formatMoney(confirmedAmount)}.
            </p>
          ) : (
            <p>В очереди «{queueLabels[queue]}» документов нет.</p>
          )}
          <div className="actions">
            {QUEUES.filter((q) => q !== queue && counts[q] > 0).map((q) => (
              <button type="button" key={q} onClick={() => void switchQueue(q)}>
                {queueLabels[q]}: {counts[q]}
              </button>
            ))}
            <button type="button" className="primary" onClick={() => void leave()}>
              К периоду
            </button>
          </div>
        </div>
      ) : (
        <div className="review-layout">
          <nav className="queue" aria-label="Документы очереди">
            {ids.map((id) => {
              const d = byId.get(id)
              return d ? (
                <QueueItem key={id} document={d} period={period} current={id === currentId} onOpen={() => void goTo(id)} />
              ) : null
            })}
            {index < 0 ? (
              <div className="hint queue-outside">Открытый документ не входит в эту очередь.</div>
            ) : null}
          </nav>

          <div className="review-document">
            <div className="review-title">
              <div>
                <div className="card-title">{current.fileName}</div>
                <div className="hint">{current.folder || 'без папки'}</div>
              </div>
            </div>
            <DocumentViewer key={current.id} document={current} onRotate={rotate} />
          </div>

          <aside className="review-line" ref={aside}>
            {draft && draft.id === current.id ? (
              <LineForm
                document={current}
                original={current.duplicateOfId ? byId.get(current.duplicateOfId) : undefined}
                originalHref={current.duplicateOfId ? href.review(periodId, current.duplicateOfId, 'all') : null}
                period={period}
                catalog={catalog}
                draft={draft}
                errors={errors}
                dirty={dirty}
                busy={busy}
                hasNext={nextId !== null}
                onChange={setDraft}
                onConfirm={() => void confirmAndNext()}
                onSave={() => void save(null)}
                onNext={() => void goTo(nextId)}
                onUnconfirm={() => void save(false)}
                onRecognize={() => void recognize()}
                onDelete={() => void remove()}
              />
            ) : null}
          </aside>
        </div>
      )}
    </div>
  )
}

function toInput(draft: LineDraft, amountKopecks: number | null, confirm: boolean | null) {
  return {
    date: draft.date || null,
    amountKopecks,
    details: draft.details.trim() || null,
    comment: draft.comment.trim() || null,
    categoryCode: draft.categoryCode,
    subcategoryCode: draft.subcategoryCode,
    confirm,
  }
}

function QueueItem({
  document: d,
  period,
  current,
  onOpen,
}: {
  document: DocumentItem
  period: Period
  current: boolean
  onOpen: () => void
}) {
  const state = isConfirmed(d)
    ? { key: 'ok', icon: '✓', title: 'проверен' }
    : d.recognition.status === 'pending'
      ? { key: 'pending', icon: '…', title: 'распознаётся' }
      : needsAttention(d, period)
        ? { key: 'warn', icon: '!', title: 'требует внимания' }
        : { key: 'new', icon: '•', title: 'не проверен' }
  const { line } = d
  const item = useRef<HTMLButtonElement | null>(null)
  // Открытый документ всегда виден в списке.
  useEffect(() => {
    if (current) item.current?.scrollIntoView({ block: 'nearest' })
  }, [current])
  return (
    <button
      type="button"
      className={`queue-item${current ? ' current' : ''}`}
      onClick={onOpen}
      aria-current={current ? 'true' : undefined}
      ref={item}
    >
      <span className={`queue-state state-${state.key}`} title={state.title}>
        {state.icon}
      </span>
      <span className="queue-text">
        <span className="queue-name">{d.fileName}</span>
        <span className="queue-meta">
          {line.date ? formatDate(line.date) : 'без даты'} ·{' '}
          {line.amountKopecks !== null ? formatMoney(line.amountKopecks) : 'без суммы'}
        </span>
      </span>
    </button>
  )
}
