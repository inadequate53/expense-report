import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { PeriodListItem } from '../api/types'
import { PeriodForm } from '../components/PeriodForm'
import { errorText, formatPeriodDates, isAbort, plural } from '../lib/format'
import { href, navigate } from '../lib/router'

export function PeriodsPage() {
  const [periods, setPeriods] = useState<PeriodListItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    api
      .periods(controller.signal)
      .then(setPeriods)
      .catch((e: unknown) => {
        if (!isAbort(e)) setError(errorText(e))
      })
    return () => controller.abort()
  }, [])

  return (
    <>
      <section>
        <div className="section-head">
          <h2>Новый отчётный период</h2>
        </div>
        <PeriodForm
          submitLabel="Создать период"
          onSubmit={async (input) => {
            const period = await api.createPeriod(input)
            navigate(href.period(period.id))
          }}
        />
      </section>

      <section>
        <div className="section-head">
          <h2>Отчётные периоды</h2>
          {periods ? (
            <span className="muted">{plural(periods.length, ['период', 'периода', 'периодов'])}</span>
          ) : null}
        </div>
        {error ? <div className="card error">{error}</div> : null}
        {!periods && !error ? <div className="muted">Загрузка…</div> : null}
        {periods?.length === 0 ? (
          <div className="card empty-state">
            Периодов пока нет. Создайте первый — например, за прошлый месяц.
          </div>
        ) : null}
        <div className="grid">
          {periods?.map((p) => (
            <a className="card card-link" key={p.id} href={href.period(p.id)}>
              <div className="card-title">{p.title}</div>
              <div className="hint">{formatPeriodDates(p.startDate, p.endDate)}</div>
              <div className="period-stats">
                <span>{plural(p.documentCount, ['документ', 'документа', 'документов'])}</span>
                {p.lineCount > 0 ? (
                  <span className={`badge${p.confirmedCount === p.lineCount ? ' ok' : ''}`}>
                    проверено {p.confirmedCount} из {p.lineCount}
                  </span>
                ) : null}
                {p.needsCategoryCount > 0 ? (
                  <span className="badge warn">требуют категории: {p.needsCategoryCount}</span>
                ) : null}
                {p.duplicateCount > 0 ? (
                  <span className="badge warn">дубликаты: {p.duplicateCount}</span>
                ) : null}
              </div>
            </a>
          ))}
        </div>
      </section>
    </>
  )
}
