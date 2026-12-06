import { useEffect, useState } from 'react'
import { api } from './api/client'
import type { Catalog } from './api/types'
import { errorText } from './lib/format'
import { href, useRoute } from './lib/router'
import { PeriodPage } from './pages/PeriodPage'
import { PeriodsPage } from './pages/PeriodsPage'
import { ReviewPage } from './pages/ReviewPage'
import { SystemPage } from './pages/SystemPage'

export default function App() {
  const route = useRoute()
  const [catalog, setCatalog] = useState<Catalog | null>(null)
  const [catalogError, setCatalogError] = useState<string | null>(null)
  const [version, setVersion] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    api
      .catalog(controller.signal)
      .then(setCatalog)
      .catch((error: unknown) => {
        if (!controller.signal.aborted) setCatalogError(errorText(error))
      })
    api
      .health(controller.signal)
      .then((status) => setVersion(status.version))
      .catch(() => undefined)
    return () => controller.abort()
  }, [])

  // Фигурные скобки нужны: в новых браузерах scrollTo возвращает Promise, а React ждёт от эффекта функцию очистки.
  useEffect(() => {
    window.scrollTo(0, 0)
  }, [route.name])

  return (
    <div className={route.name === 'review' ? 'page page-wide' : 'page'}>
      <header className="header">
        <h1>
          <a href={href.periods}>Учёт расходов по чекам</a>
        </h1>
        <nav className="nav">
          <a href={href.periods} className={route.name === 'system' ? '' : 'active'}>
            Отчётные периоды
          </a>
          <a href={href.system} className={route.name === 'system' ? 'active' : ''}>
            Состояние системы
          </a>
        </nav>
        <span className="version">{version ? `версия ${version}` : ''}</span>
      </header>

      <main>
        {route.name === 'periods' ? <PeriodsPage /> : null}
        {route.name === 'period' ? <PeriodPage key={route.id} id={route.id} catalog={catalog} /> : null}
        {route.name === 'review' ? (
          <ReviewPage
            key={route.periodId}
            periodId={route.periodId}
            documentId={route.documentId}
            queue={route.queue}
            catalog={catalog}
          />
        ) : null}
        {route.name === 'system' ? <SystemPage catalog={catalog} catalogError={catalogError} /> : null}
      </main>
    </div>
  )
}
