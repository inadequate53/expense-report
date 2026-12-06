import type { ReactNode } from 'react'
import type { RecognizedValue } from '../api/types'
import { evidenceTitle } from '../lib/recognition'

/** Значение с цветной точкой уверенности; при наведении — откуда оно взято. */
export function Value({ field, children }: { field: RecognizedValue<unknown>; children: ReactNode }) {
  return (
    <span className="value" title={evidenceTitle(field)}>
      <span className={`conf conf-${field.confidence}`} aria-hidden="true" />
      {children}
    </span>
  )
}

export function Missing({ title = 'Не найдено в документе' }: { title?: string }) {
  return (
    <span className="muted" title={title}>
      —
    </span>
  )
}

/** Карандаш — значение исправлено вручную. */
export function EditedIcon({ label }: { label?: string }) {
  return (
    <svg
      className="edited-icon"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2.2"
      strokeLinecap="round"
      strokeLinejoin="round"
      role={label ? 'img' : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
    >
      <path d="M12 20h9" />
      <path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L7 19l-4 1 1-4Z" />
    </svg>
  )
}
