import { useEffect, useMemo, useRef, useState } from 'react'
import { ApiError, api, type UploadItem } from '../api/client'
import type {
  Catalog,
  DocEngineHealth,
  DocumentItem,
  ImportResult,
  Period,
  PeriodSummary,
} from '../api/types'
import { DocumentRow } from '../components/DocumentRow'
import { PeriodForm } from '../components/PeriodForm'
import { RecognitionPanel } from '../components/RecognitionPanel'
import { ReviewPanel } from '../components/ReviewPanel'
import { UploadZone } from '../components/UploadZone'
import { toBatches } from '../lib/collectFiles'
import { errorText, formatPeriodDates, formatSize, isAbort, plural } from '../lib/format'
import {
  compareDocuments,
  docEngineIncomplete,
  searchText,
  SETUP_HINT,
  type SortKey,
} from '../lib/recognition'
import { isConfirmed, needsAttention } from '../lib/review'
import { href, navigate } from '../lib/router'

const PAGE_SIZE = 100

/** Как часто обновлять страницу, пока документы распознаются. */
const RECOGNITION_POLL_MS = 2500

type Filter =
  | { kind: 'all' }
  | { kind: 'needs' }
  | { kind: 'review' }
  | { kind: 'unconfirmed' }
  | { kind: 'duplicates' }
  | { kind: 'category'; category: string }
  /** subcategory = null — документы категории без подкатегории. */
  | { kind: 'subcategory'; category: string; subcategory: string | null }

interface UploadProgress {
  fraction: number
  files: number
  batch: number
  batches: number
}

interface UploadOutcome {
  result: ImportResult
  /** Почему загрузка закончилась раньше: отмена или ошибка сервера. */
  stopped: string | null
}

const EMPTY_RESULT: ImportResult = {
  added: 0,
  alreadyImported: 0,
  duplicates: 0,
  needsCategory: 0,
  ignoredSystemFiles: 0,
  skipped: [],
}

function addResults(a: ImportResult, b: ImportResult): ImportResult {
  return {
    added: a.added + b.added,
    alreadyImported: a.alreadyImported + b.alreadyImported,
    duplicates: a.duplicates + b.duplicates,
    needsCategory: a.needsCategory + b.needsCategory,
    ignoredSystemFiles: a.ignoredSystemFiles + b.ignoredSystemFiles,
    skipped: [...a.skipped, ...b.skipped],
  }
}

function needsCategory(d: DocumentItem): boolean {
  return !d.categoryCode || !d.subcategoryCode
}

function matches(d: DocumentItem, filter: Filter, search: string, period: Period): boolean {
  if (search && !searchText(d).includes(search)) return false
  switch (filter.kind) {
    case 'all':
      return true
    case 'needs':
      return needsCategory(d)
    case 'review':
      return needsAttention(d, period)
    case 'unconfirmed':
      return d.duplicateOfId === null && !isConfirmed(d)
    case 'duplicates':
      return d.duplicateOfId !== null
    case 'category':
      return d.categoryCode === filter.category
    case 'subcategory':
      return d.categoryCode === filter.category && d.subcategoryCode === filter.subcategory
  }
}

function sameFilter(a: Filter, b: Filter): boolean {
  return JSON.stringify(a) === JSON.stringify(b)
}

export function PeriodPage({ id, catalog }: { id: string; catalog: Catalog | null }) {
  const [period, setPeriod] = useState<Period | null>(null)
  const [documents, setDocuments] = useState<DocumentItem[]>([])
  const [loadError, setLoadError] = useState<{ message: string; notFound: boolean } | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [editing, setEditing] = useState(false)
  const [progress, setProgress] = useState<UploadProgress | null>(null)
  const [outcome, setOutcome] = useState<UploadOutcome | null>(null)
  const [filter, setFilter] = useState<Filter>({ kind: 'all' })
  const [search, setSearch] = useState('')
  const [limit, setLimit] = useState(PAGE_SIZE)
  const [sort, setSort] = useState<SortKey>('path')
  const [busyId, setBusyId] = useState<string | null>(null)
  const [restarting, setRestarting] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const [docEngine, setDocEngine] = useState<DocEngineHealth | null>(null)
  const uploadAbort = useRef<AbortController | null>(null)
  const uploading = progress !== null
  const pendingCount = period?.summary.recognition.pendingCount ?? 0

  async function reload(signal?: AbortSignal) {
    const [p, docs] = await Promise.all([api.period(id, signal), api.documents(id, signal)])
    setPeriod(p)
    setDocuments(docs)
  }

  async function refreshSummary() {
    setPeriod(await api.period(id))
  }

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([api.period(id, controller.signal), api.documents(id, controller.signal)])
      .then(([p, docs]) => {
        setPeriod(p)
        setDocuments(docs)
      })
      .catch((e: unknown) => {
        if (isAbort(e)) return
        setLoadError({ message: errorText(e), notFound: e instanceof ApiError && e.status === 404 })
      })
    // Состояние DocEngine нужно сразу: если распознавание не установлено, об этом надо сказать до загрузки.
    api
      .health(controller.signal)
      .then((status) => setDocEngine(status.docEngine))
      .catch(() => {
        // Не критично: панель распознавания просто не покажет подсказку.
      })
    return () => controller.abort()
  }, [id])

  // Пока документы распознаются, обновляем сводку и таблицу. Опрос останавливается, когда очередь пуста.
  useEffect(() => {
    if (pendingCount === 0) return
    let controller: AbortController | null = null
    const timer = window.setInterval(() => {
      if (controller) return
      const current = new AbortController()
      controller = current
      Promise.all([
        api.period(id, current.signal),
        api.documents(id, current.signal),
        api.health(current.signal),
      ])
        .then(([p, docs, status]) => {
          setPeriod(p)
          setDocuments(docs)
          setDocEngine(status.docEngine)
        })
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
  }, [id, pendingCount])

  // Файл, брошенный мимо зоны загрузки, браузер открыл бы вместо приложения.
  useEffect(() => {
    const prevent = (event: DragEvent) => event.preventDefault()
    window.addEventListener('dragover', prevent)
    window.addEventListener('drop', prevent)
    return () => {
      window.removeEventListener('dragover', prevent)
      window.removeEventListener('drop', prevent)
    }
  }, [])

  // Предупреждаем, если закрыть вкладку посреди загрузки.
  useEffect(() => {
    if (!uploading) return
    const warn = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', warn)
    return () => window.removeEventListener('beforeunload', warn)
  }, [uploading])

  // При уходе со страницы незаконченная загрузка отменяется.
  useEffect(() => () => uploadAbort.current?.abort(), [])

  async function uploadItems(items: UploadItem[]) {
    const controller = new AbortController()
    uploadAbort.current = controller
    // Порядок, в котором браузер отдаёт файлы, случаен. Сортировка по пути делает итог предсказуемым:
    // из одинаковых файлов оригиналом считается тот, что лежит раньше по алфавиту («01_…» раньше «Разное»).
    const sorted = [...items].sort((a, b) => a.path.localeCompare(b.path, 'ru', { numeric: true }))
    const batches = toBatches(sorted)
    const totalBytes = Math.max(
      1,
      items.reduce((sum, item) => sum + item.file.size, 0),
    )
    let doneBytes = 0
    let result = EMPTY_RESULT
    let stopped: string | null = null

    setOutcome(null)
    setNotice(null)
    setProgress({ fraction: 0, files: items.length, batch: 1, batches: batches.length })
    try {
      for (const [index, batch] of batches.entries()) {
        const batchBytes = batch.reduce((sum, item) => sum + item.file.size, 0)
        const report = (fraction: number) =>
          setProgress({
            fraction: Math.min(1, (doneBytes + fraction * batchBytes) / totalBytes),
            files: items.length,
            batch: index + 1,
            batches: batches.length,
          })
        report(0)
        result = addResults(result, await api.upload(id, batch, report, controller.signal))
        doneBytes += batchBytes
      }
    } catch (e) {
      stopped = isAbort(e) ? 'Загрузка остановлена. Уже отправленные файлы сохранены.' : errorText(e)
    } finally {
      uploadAbort.current = null
      setProgress(null)
      setOutcome({ result, stopped })
    }

    try {
      await reload()
    } catch (e) {
      setNotice(errorText(e))
    }
  }

  async function classify(
    document: DocumentItem,
    categoryCode: string | null,
    subcategoryCode: string | null,
  ) {
    setBusyId(document.id)
    setNotice(null)
    try {
      const updated = await api.classifyDocument(document.id, categoryCode, subcategoryCode)
      setDocuments((current) => current.map((d) => (d.id === updated.id ? updated : d)))
      await refreshSummary()
    } catch (e) {
      setNotice(errorText(e))
    } finally {
      setBusyId(null)
    }
  }

  async function removeDocument(document: DocumentItem) {
    const question = `Убрать «${document.fileName}» из периода?\n\nОригинал на вашем диске не изменится.`
    if (!window.confirm(question)) return
    setBusyId(document.id)
    setNotice(null)
    try {
      await api.deleteDocument(document.id)
      await reload()
    } catch (e) {
      setNotice(errorText(e))
    } finally {
      setBusyId(null)
    }
  }

  async function restartRecognition(onlyProblems: boolean) {
    if (
      !onlyProblems &&
      !window.confirm(
        'Распознать заново все документы периода?\n\n' +
          'Подтверждённые строки и ручные правки не изменятся: обновятся только поля, которые вы не трогали.',
      )
    )
      return
    setRestarting(true)
    setNotice(null)
    try {
      const { queued } = await api.recognizePeriod(id, onlyProblems)
      if (queued === 0) setNotice('Нет документов для повторного распознавания.')
      await reload()
    } catch (e) {
      setNotice(errorText(e))
    } finally {
      setRestarting(false)
    }
  }

  async function confirmConfident(count: number) {
    const question =
      `Подтвердить ${plural(count, ['строку', 'строки', 'строк'])} без открытия документов?\n\n` +
      'Подтверждаются только строки, где дата и сумма распознаны уверенно, дата входит в период, ' +
      'заполнены детали платежа, категория и подкатегория. Возвраты и сомнительные документы ' +
      'нужно проверить вручную. Подтверждение можно снять на экране проверки.'
    if (!window.confirm(question)) return
    setConfirming(true)
    setNotice(null)
    try {
      const { confirmed } = await api.confirmConfident(id)
      if (confirmed === 0) setNotice('Подходящих строк не нашлось: возможно, их уже подтвердили.')
      await reload()
    } catch (e) {
      setNotice(errorText(e))
    } finally {
      setConfirming(false)
    }
  }

  async function removePeriod(current: Period) {
    const count = plural(current.summary.documentCount, ['документом', 'документами', 'документами'])
    const question =
      `Удалить период «${current.title}» вместе с ${count}?\n\n` +
      'Загруженные копии будут удалены из приложения. Оригиналы на вашем диске не изменятся.'
    if (!window.confirm(question)) return
    try {
      await api.deletePeriod(current.id)
      navigate(href.periods)
    } catch (e) {
      setNotice(errorText(e))
    }
  }

  const byId = useMemo(() => new Map(documents.map((d) => [d.id, d])), [documents])
  const normalizedSearch = search
    .trim()
    .toLocaleLowerCase('ru')
    .replace(/\u00a0|\u202f/g, ' ')
  const visible = useMemo(
    () =>
      period
        ? documents
            .filter((d) => matches(d, filter, normalizedSearch, period))
            .sort((a, b) => compareDocuments(a, b, sort))
        : [],
    [documents, filter, normalizedSearch, sort, period],
  )

  function applyFilter(next: Filter) {
    setFilter((current) => (sameFilter(current, next) ? { kind: 'all' } : next))
    setLimit(PAGE_SIZE)
  }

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

  if (!period) return <div className="muted">Загрузка…</div>

  const { summary } = period
  return (
    <>
      <section>
        <a href={href.periods} className="back-link">
          ← Все периоды
        </a>
        <div className="section-head period-head">
          <div>
            <h2>{period.title}</h2>
            <div className="hint">
              {formatPeriodDates(period.startDate, period.endDate)} · комплект «{period.defaultName}»
            </div>
          </div>
          <div className="actions">
            <button type="button" onClick={() => setEditing((v) => !v)} disabled={uploading}>
              Изменить
            </button>
            <button
              type="button"
              className="danger"
              onClick={() => removePeriod(period)}
              disabled={uploading}
            >
              Удалить период
            </button>
          </div>
        </div>
        {editing ? (
          <PeriodForm
            initial={{ title: period.title, startDate: period.startDate, endDate: period.endDate }}
            submitLabel="Сохранить"
            onCancel={() => setEditing(false)}
            onSubmit={async (input) => {
              setPeriod(await api.updatePeriod(period.id, input))
              setEditing(false)
            }}
          />
        ) : null}
      </section>

      <section>
        {docEngineIncomplete(docEngine) ? (
          <div className="card notice-error" role="alert">
            <span>
              <b>Распознавание не работает:</b> на этом компьютере не установлены компоненты DocEngine
              (QR-коды, текст PDF, OCR). {SETUP_HINT}
            </span>
          </div>
        ) : null}
        <UploadZone disabled={uploading} onFiles={(items) => void uploadItems(items)} />
        {progress ? (
          <ProgressPanel progress={progress} onCancel={() => uploadAbort.current?.abort()} />
        ) : null}
        {outcome ? <OutcomePanel outcome={outcome} onClose={() => setOutcome(null)} /> : null}
        {notice ? <div className="card error notice">{notice}</div> : null}
      </section>

      <section>
        <div className="section-head">
          <h2>Документы</h2>
          <span className="muted">
            {plural(summary.documentCount, ['файл', 'файла', 'файлов'])} ·{' '}
            {formatSize(summary.totalSizeBytes)}
          </span>
        </div>
        <RecognitionPanel
          recognition={summary.recognition}
          documentCount={summary.documentCount}
          docEngine={docEngine}
          busy={restarting || uploading}
          onRestart={(onlyProblems) => void restartRecognition(onlyProblems)}
        />
        <ReviewPanel
          periodId={period.id}
          review={summary.review}
          attentionCount={summary.recognition.needsReviewCount}
          busy={confirming || uploading}
          onConfirmConfident={(count) => void confirmConfident(count)}
        />
        <Counters summary={summary} filter={filter} onFilter={applyFilter} />
      </section>

      {summary.documentCount > 0 ? (
        <section>
          <div className="table-tools">
            <input
              type="search"
              className="search"
              placeholder="Поиск: файл, продавец, ИНН, сумма, дата, комментарий"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value)
                setLimit(PAGE_SIZE)
              }}
            />
            <label className="sort">
              <span className="muted">Порядок</span>
              <select value={sort} onChange={(e) => setSort(e.target.value as SortKey)}>
                <option value="path">по папкам</option>
                <option value="date">по дате</option>
                <option value="amount">по сумме</option>
              </select>
            </label>
            <span className="muted">
              {visible.length === documents.length
                ? 'Показаны все'
                : `Найдено ${visible.length} из ${documents.length}`}
            </span>
            {filter.kind !== 'all' ? (
              <button type="button" onClick={() => applyFilter({ kind: 'all' })}>
                Сбросить фильтр
              </button>
            ) : null}
          </div>
          {visible.length === 0 ? (
            <div className="card empty-state">Под выбранный фильтр документов нет.</div>
          ) : (
            <div className="table-wrap">
              <table className="documents">
                <thead>
                  <tr>
                    <th>Файл</th>
                    <th className="col-date">Дата</th>
                    <th className="col-amount">Сумма</th>
                    <th className="col-seller">Детали платежа</th>
                    <th className="col-category">Категория и подкатегория</th>
                    <th className="col-actions" aria-label="Действия" />
                  </tr>
                </thead>
                <tbody>
                  {visible.slice(0, limit).map((d) => (
                    <DocumentRow
                      key={d.id}
                      document={d}
                      original={d.duplicateOfId ? byId.get(d.duplicateOfId) : undefined}
                      catalog={catalog}
                      period={period}
                      reviewHref={href.review(period.id, d.id, 'all')}
                      busy={busyId === d.id || uploading}
                      onClassify={(category, subcategory) => void classify(d, category, subcategory)}
                      onDelete={() => void removeDocument(d)}
                    />
                  ))}
                </tbody>
              </table>
            </div>
          )}
          {visible.length > limit ? (
            <div className="more">
              <button type="button" onClick={() => setLimit((v) => v + PAGE_SIZE)}>
                Показать ещё {Math.min(PAGE_SIZE, visible.length - limit)} из {visible.length - limit}
              </button>
            </div>
          ) : null}
        </section>
      ) : (
        <section>
          <div className="card empty-state">
            В периоде пока нет документов. Перетащите папку с чеками в поле выше — структура папок подскажет
            категории.
          </div>
        </section>
      )}
    </>
  )
}

function ProgressPanel({ progress, onCancel }: { progress: UploadProgress; onCancel: () => void }) {
  const percent = Math.round(progress.fraction * 100)
  return (
    <div className="card upload-progress">
      <div className="progress-head">
        <span>
          Загрузка {plural(progress.files, ['файла', 'файлов', 'файлов'])}
          {progress.batches > 1 ? ` · часть ${progress.batch} из ${progress.batches}` : ''} · {percent}%
        </span>
        <button type="button" onClick={onCancel}>
          Остановить
        </button>
      </div>
      <div
        className="progress"
        role="progressbar"
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={percent}
      >
        <div className="progress-bar" style={{ width: `${percent}%` }} />
      </div>
    </div>
  )
}

function OutcomePanel({ outcome, onClose }: { outcome: UploadOutcome; onClose: () => void }) {
  const { result, stopped } = outcome
  const lines = [
    result.added > 0 ? `Добавлено: ${plural(result.added, ['документ', 'документа', 'документов'])}.` : null,
    result.needsCategory > 0 ? `Требуют выбора категории: ${result.needsCategory}.` : null,
    result.duplicates > 0
      ? `Дубликаты: ${result.duplicates} — тот же файл уже есть в периоде под другим именем или в другой папке.`
      : null,
    result.alreadyImported > 0 ? `Уже были загружены раньше и пропущены: ${result.alreadyImported}.` : null,
    result.ignoredSystemFiles > 0
      ? `Служебные файлы проигнорированы: ${result.ignoredSystemFiles} (Thumbs.db, desktop.ini и т. п.).`
      : null,
  ].filter((line): line is string => line !== null)

  const tone = stopped ? 'error' : result.skipped.length > 0 || result.needsCategory > 0 ? 'warn' : 'ok'
  return (
    <div className={`card outcome outcome-${tone}`}>
      <div className="progress-head">
        <span className="card-title">{stopped ? 'Загрузка прервана' : 'Загрузка завершена'}</span>
        <button type="button" onClick={onClose} aria-label="Скрыть итог загрузки">
          Скрыть
        </button>
      </div>
      {stopped ? <div className="outcome-stopped">{stopped}</div> : null}
      {lines.length > 0 ? (
        <ul>
          {lines.map((line) => (
            <li key={line}>{line}</li>
          ))}
        </ul>
      ) : (
        <div className="hint">Новых документов нет.</div>
      )}
      {result.skipped.length > 0 ? (
        <details>
          <summary>Не загружено: {plural(result.skipped.length, ['файл', 'файла', 'файлов'])}</summary>
          <ul className="skipped">
            {result.skipped.map((issue, index) => (
              <li key={`${issue.path}-${index}`}>
                <code>{issue.path}</code> — {issue.reason}
              </li>
            ))}
          </ul>
        </details>
      ) : null}
    </div>
  )
}

interface CountersProps {
  summary: PeriodSummary
  filter: Filter
  onFilter: (filter: Filter) => void
}

function Counters({ summary, filter, onFilter }: CountersProps) {
  const active = (f: Filter) => (sameFilter(filter, f) ? ' active' : '')
  const unconfirmed = summary.review.lineCount - summary.review.confirmedCount
  return (
    <div className="counters">
      <div className="counters-row">
        <button
          type="button"
          className={`counter${active({ kind: 'all' })}`}
          onClick={() => onFilter({ kind: 'all' })}
        >
          <span className="counter-value">{summary.documentCount}</span>
          <span className="counter-label">Всего документов</span>
        </button>
        <button
          type="button"
          className={`counter${summary.needsCategoryCount > 0 ? ' warn' : ''}${active({ kind: 'needs' })}`}
          disabled={summary.needsCategoryCount === 0}
          onClick={() => onFilter({ kind: 'needs' })}
        >
          <span className="counter-value">{summary.needsCategoryCount}</span>
          <span className="counter-label">Требуют категории</span>
        </button>
        <button
          type="button"
          className={`counter${summary.recognition.needsReviewCount > 0 ? ' warn' : ''}${active({ kind: 'review' })}`}
          disabled={summary.recognition.needsReviewCount === 0}
          onClick={() => onFilter({ kind: 'review' })}
          title="Не распознаны, распознаны с сомнениями (расхождение источников, нет даты или суммы, возврат) или дата вне периода"
        >
          <span className="counter-value">{summary.recognition.needsReviewCount}</span>
          <span className="counter-label">Требуют внимания</span>
        </button>
        <button
          type="button"
          className={`counter${active({ kind: 'unconfirmed' })}`}
          disabled={unconfirmed === 0}
          onClick={() => onFilter({ kind: 'unconfirmed' })}
          title="Строки, которые ещё не сверили с документом"
        >
          <span className="counter-value">{unconfirmed}</span>
          <span className="counter-label">Не проверены</span>
        </button>
        <button
          type="button"
          className={`counter${summary.duplicateCount > 0 ? ' warn' : ''}${active({ kind: 'duplicates' })}`}
          disabled={summary.duplicateCount === 0}
          onClick={() => onFilter({ kind: 'duplicates' })}
        >
          <span className="counter-value">{summary.duplicateCount}</span>
          <span className="counter-label">Дубликаты</span>
        </button>
      </div>

      <div className="category-grid">
        {summary.categories.map((c) => (
          <div className="card category-card" key={c.code}>
            <button
              type="button"
              className={`category-head${active({ kind: 'category', category: c.code })}`}
              disabled={c.count === 0}
              onClick={() => onFilter({ kind: 'category', category: c.code })}
            >
              <span>{c.reportName}</span>
              <span className="category-count">{c.count}</span>
            </button>
            <div className="chips">
              {c.subcategories
                .filter((s) => s.count > 0)
                .map((s) => (
                  <button
                    type="button"
                    key={s.code}
                    className={`chip${active({ kind: 'subcategory', category: c.code, subcategory: s.code })}`}
                    onClick={() => onFilter({ kind: 'subcategory', category: c.code, subcategory: s.code })}
                  >
                    {s.name} <b>{s.count}</b>
                  </button>
                ))}
              {c.withoutSubcategoryCount > 0 ? (
                <button
                  type="button"
                  className={`chip warn${active({ kind: 'subcategory', category: c.code, subcategory: null })}`}
                  onClick={() => onFilter({ kind: 'subcategory', category: c.code, subcategory: null })}
                >
                  без подкатегории <b>{c.withoutSubcategoryCount}</b>
                </button>
              ) : null}
              {c.count === 0 ? <span className="hint">документов нет</span> : null}
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
