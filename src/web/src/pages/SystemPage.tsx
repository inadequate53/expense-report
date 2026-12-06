import { useCallback, useEffect, useState } from 'react'
import { api } from '../api/client'
import type { Catalog, DocEngineCapability, DocEngineStatus, SystemStatus } from '../api/types'
import { StatusCard, type Tone } from '../components/StatusCard'
import { errorText, plural } from '../lib/format'
import { docEngineIncomplete, SETUP_HINT } from '../lib/recognition'

const docEngineLabels: Record<DocEngineStatus, string> = {
  disabled: 'Отключён',
  starting: 'Запускается…',
  running: 'Работает',
  unavailable: 'Недоступен',
}

const docEngineTones: Record<DocEngineStatus, Tone> = {
  disabled: 'off',
  starting: 'wait',
  running: 'ok',
  unavailable: 'bad',
}

const capabilityLabels: [DocEngineCapability, string, string][] = [
  ['qr', 'QR-коды чеков', 'дата, сумма и фискальные признаки — самый точный источник'],
  ['pdf_text', 'Текст PDF', 'чеки ОФД и банковские квитанции'],
  ['ocr', 'Распознавание изображений (OCR)', 'фото, сканы и скриншоты'],
  ['heic', 'Фото iPhone (HEIC)', 'снимки с iPhone без конвертации'],
]

interface Props {
  catalog: Catalog | null
  catalogError: string | null
}

export function SystemPage({ catalog, catalogError }: Props) {
  const [status, setStatus] = useState<SystemStatus | null>(null)
  const [statusError, setStatusError] = useState<string | null>(null)

  const loadStatus = useCallback((signal?: AbortSignal) => {
    api
      .health(signal)
      .then((data) => {
        setStatus(data)
        setStatusError(null)
      })
      .catch((error: unknown) => {
        if (signal?.aborted) return
        setStatus(null)
        setStatusError(errorText(error))
      })
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    loadStatus(controller.signal)
    return () => controller.abort()
  }, [loadStatus])

  // Пока DocEngine запускается или сервер недоступен, опрашиваем состояние раз в 3 секунды.
  const shouldPoll = statusError !== null || status?.docEngine.status === 'starting'
  useEffect(() => {
    if (!shouldPoll) return
    const timer = window.setInterval(() => loadStatus(), 3000)
    return () => window.clearInterval(timer)
  }, [shouldPoll, loadStatus])

  const docEngine = status?.docEngine
  const incomplete = docEngineIncomplete(docEngine ?? null)
  const subcategoryCount = catalog?.categories.reduce((sum, c) => sum + c.subcategories.length, 0) ?? 0

  return (
    <>
      <section>
        <div className="section-head">
          <h2>Состояние системы</h2>
          <button type="button" onClick={() => loadStatus()}>
            Обновить
          </button>
        </div>
        <div className="grid">
          <StatusCard
            title="Сервер приложения"
            value={statusError ? 'Недоступен' : status ? 'Работает' : 'Проверка…'}
            tone={statusError ? 'bad' : status ? 'ok' : 'wait'}
            hint={statusError}
          />
          <StatusCard
            title="Обработка документов (DocEngine)"
            value={
              incomplete ? 'Работает, но не распознаёт' : docEngine ? docEngineLabels[docEngine.status] : '—'
            }
            tone={incomplete ? 'bad' : docEngine ? docEngineTones[docEngine.status] : 'off'}
            hint={
              incomplete
                ? (docEngine?.message ?? `Не установлены компоненты распознавания. ${SETUP_HINT}`)
                : (docEngine?.message ?? (docEngine?.version ? `версия ${docEngine.version}` : null))
            }
          />
          {docEngine?.status === 'running' && docEngine.capabilities ? (
            <div className="card">
              <div className="card-title">Распознавание</div>
              <ul className="capabilities">
                {capabilityLabels.map(([code, label, hint]) => {
                  const available = docEngine.capabilities?.includes(code) ?? false
                  return (
                    <li key={code} className={available ? 'on' : 'off'}>
                      <span aria-hidden="true">{available ? '✓' : '✕'}</span>
                      <div>
                        {label}
                        {available ? '' : ' — недоступно'}
                        <div className="hint">{available ? hint : 'не установлено — см. выше'}</div>
                      </div>
                    </li>
                  )
                })}
              </ul>
            </div>
          ) : null}
        </div>
      </section>

      <section>
        <div className="section-head">
          <h2>Справочник категорий</h2>
          {catalog ? (
            <span className="muted">
              {plural(catalog.categories.length, ['категория', 'категории', 'категорий'])},{' '}
              {plural(subcategoryCount, ['подкатегория', 'подкатегории', 'подкатегорий'])}
            </span>
          ) : null}
        </div>
        {catalogError ? <div className="card error">{catalogError}</div> : null}
        {!catalog && !catalogError ? <div className="muted">Загрузка…</div> : null}
        <div className="grid">
          {catalog?.categories.map((category) => (
            <div className="card" key={category.code}>
              <div className="card-title">{category.reportName}</div>
              <div className="hint">
                Лист <code>{category.sheetName}</code> · папка <code>{category.folderName}</code>
              </div>
              <ul>
                {category.subcategories.map((sub) => (
                  <li key={sub.code}>{sub.name}</li>
                ))}
              </ul>
            </div>
          ))}
        </div>
      </section>
    </>
  )
}
