import { useEffect, useRef, useState } from 'react'
import { api } from '../api/client'
import type { DocumentItem, FileKind, Rotation } from '../api/types'

/** 'page' — страница целиком, число — доля ширины области просмотра (1 — по ширине). */
type Zoom = 'page' | number

const ZOOM_STEPS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3]
const ZOOM_KEY = 'review.zoom'

/** Форматы, которые браузер умеет показать сам, если DocEngine не нарисовал страницу. */
const NATIVE_IMAGES: FileKind[] = ['jpeg', 'png', 'webp', 'gif', 'bmp']

function loadZoom(): Zoom {
  const saved = window.localStorage.getItem(ZOOM_KEY)
  if (saved === 'page') return 'page'
  const value = Number(saved)
  return ZOOM_STEPS.includes(value) ? value : 'page'
}

function nextZoom(zoom: Zoom, direction: 1 | -1): Zoom {
  const current = zoom === 'page' ? (direction > 0 ? 0.75 : 1.25) : zoom
  const index = ZOOM_STEPS.indexOf(current)
  const next = ZOOM_STEPS[Math.min(ZOOM_STEPS.length - 1, Math.max(0, index + direction))]
  return next ?? 1
}

interface Props {
  document: DocumentItem
  onRotate: (rotation: Rotation) => void
}

/**
 * Просмотр документа: страницы рисует DocEngine (PDF, фото, HEIC — всё картинками, с учётом поворота).
 * Если DocEngine недоступен, показывается оригинал средствами браузера.
 */
export function DocumentViewer({ document: d, onRotate }: Props) {
  const [zoom, setZoom] = useState<Zoom>(loadZoom)
  const [fallback, setFallback] = useState(false)
  const [loaded, setLoaded] = useState<ReadonlySet<string>>(new Set())
  const [width, setWidth] = useState(0)
  const area = useRef<HTMLDivElement | null>(null)
  const pageCount = Math.max(1, d.recognition.pageCount)

  useEffect(() => {
    window.localStorage.setItem(ZOOM_KEY, String(zoom))
  }, [zoom])

  useEffect(() => {
    const element = area.current
    if (!element) return
    const observer = new ResizeObserver(([entry]) => {
      // Ширина округляется, чтобы мелкие изменения окна не перезапрашивали картинки.
      if (entry) setWidth(Math.ceil(entry.contentRect.width / 100) * 100)
    })
    observer.observe(element)
    return () => observer.disconnect()
  }, [])

  const scale = zoom === 'page' ? 1 : zoom
  const pixelWidth = Math.min(3200, Math.max(800, width * scale * (window.devicePixelRatio || 1)))
  const rotate = (delta: 90 | -90) => onRotate((((d.rotation + delta) % 360) + 360) % 360 as Rotation)

  return (
    <div className="viewer">
      <div className="viewer-tools">
        <div className="viewer-group" role="group" aria-label="Масштаб">
          <button
            type="button"
            className={zoom === 'page' ? 'active' : ''}
            onClick={() => setZoom('page')}
            title="Показать страницу целиком"
          >
            Целиком
          </button>
          <button
            type="button"
            className={zoom === 1 ? 'active' : ''}
            onClick={() => setZoom(1)}
            title="Растянуть по ширине"
          >
            По ширине
          </button>
          <button type="button" onClick={() => setZoom((z) => nextZoom(z, -1))} aria-label="Уменьшить">
            −
          </button>
          <span className="viewer-zoom">{zoom === 'page' ? 'целиком' : `${Math.round(zoom * 100)}%`}</span>
          <button type="button" onClick={() => setZoom((z) => nextZoom(z, 1))} aria-label="Увеличить">
            +
          </button>
        </div>
        <div className="viewer-group" role="group" aria-label="Поворот">
          <button
            type="button"
            onClick={() => rotate(-90)}
            title="Повернуть против часовой стрелки"
            aria-label="Повернуть против часовой стрелки"
          >
            <RotateIcon mirrored />
          </button>
          <button
            type="button"
            onClick={() => rotate(90)}
            title="Повернуть по часовой стрелке"
            aria-label="Повернуть по часовой стрелке"
          >
            <RotateIcon />
          </button>
        </div>
        <span className="viewer-meta">
          {pageCount > 1 ? `${pageCount} стр. · ` : ''}
          <a href={d.contentUrl} target="_blank" rel="noreferrer">
            Оригинал ↗
          </a>
        </span>
      </div>

      <div ref={area} className={`viewer-area${zoom === 'page' ? ' fit-page' : ''}`}>
        {fallback ? (
          <NativeView document={d} />
        ) : width === 0 ? null : (
          Array.from({ length: pageCount }, (_, index) => {
            const page = index + 1
            const src = api.pageUrl(d.id, page, pixelWidth, d.rotation)
            return (
              <div className={`viewer-page${loaded.has(src) ? '' : ' loading'}`} key={page}>
                <img
                  src={src}
                  alt={`${d.fileName}, страница ${page}`}
                  loading={page > 2 ? 'lazy' : 'eager'}
                  style={zoom === 'page' ? undefined : { width: `${Math.round(width * zoom)}px` }}
                  onLoad={() => setLoaded((current) => new Set(current).add(src))}
                  onError={() => setFallback(true)}
                />
                {pageCount > 1 ? <div className="viewer-page-number">{page}</div> : null}
              </div>
            )
          })
        )}
      </div>
    </div>
  )
}

/** Стрелка поворота по часовой стрелке; mirrored — против часовой. Своя картинка: значков ⟳ нет во многих шрифтах. */
function RotateIcon({ mirrored = false }: { mirrored?: boolean }) {
  return (
    <svg
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      style={mirrored ? { transform: 'scaleX(-1)' } : undefined}
    >
      <path d="M20 12a8 8 0 1 1-2.34-5.66" />
      <path d="M20 4v5h-5" />
    </svg>
  )
}

/** Оригинал без DocEngine: картинку показывает браузер, PDF — встроенный просмотрщик. */
function NativeView({ document: d }: { document: DocumentItem }) {
  const note = (
    <div className="viewer-note">
      Предпросмотр DocEngine недоступен — показан оригинал. Поворот сохранится и пригодится для PDF-комплекта.
    </div>
  )
  if (NATIVE_IMAGES.includes(d.kind)) {
    return (
      <>
        {note}
        <div className="viewer-page">
          <img src={d.contentUrl} alt={d.fileName} style={{ transform: `rotate(${d.rotation}deg)` }} />
        </div>
      </>
    )
  }
  if (d.kind === 'pdf') {
    return (
      <>
        {note}
        <iframe className="viewer-frame" src={d.contentUrl} title={d.fileName} />
      </>
    )
  }
  return (
    <div className="viewer-note">
      Браузер не умеет показывать {d.kind.toUpperCase()}, а DocEngine недоступен. Откройте{' '}
      <a href={d.contentUrl} target="_blank" rel="noreferrer">
        оригинал
      </a>{' '}
      или запустите DocEngine (страница «Состояние системы»).
    </div>
  )
}
