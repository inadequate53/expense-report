import { useEffect, useRef, useState, type ChangeEvent, type DragEvent } from 'react'
import type { UploadItem } from '../api/client'
import { collectDropped, collectPicked } from '../lib/collectFiles'

const ACCEPT =
  '.pdf,.jpg,.jpeg,.png,.heic,.heif,.webp,.tif,.tiff,.bmp,.gif,.zip,application/pdf,image/*,application/zip'

interface Props {
  disabled: boolean
  onFiles: (items: UploadItem[]) => void
}

export function UploadZone({ disabled, onFiles }: Props) {
  const [dragging, setDragging] = useState(false)
  const [reading, setReading] = useState(false)
  const fileInput = useRef<HTMLInputElement>(null)
  const folderInput = useRef<HTMLInputElement>(null)

  useEffect(() => {
    // Атрибута webkitdirectory нет в типах React, ставим его напрямую.
    if (folderInput.current) folderInput.current.webkitdirectory = true
  }, [])

  function deliver(items: UploadItem[]) {
    if (items.length > 0) onFiles(items)
  }

  function onDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    setDragging(false)
    if (disabled) return
    setReading(true)
    collectDropped(event.dataTransfer)
      .then(deliver)
      .finally(() => setReading(false))
  }

  function onDragOver(event: DragEvent<HTMLDivElement>) {
    event.preventDefault()
    event.dataTransfer.dropEffect = disabled ? 'none' : 'copy'
    if (!disabled) setDragging(true)
  }

  function onDragLeave(event: DragEvent<HTMLDivElement>) {
    if (event.currentTarget.contains(event.relatedTarget as Node | null)) return
    setDragging(false)
  }

  function onPicked(event: ChangeEvent<HTMLInputElement>) {
    if (event.target.files) deliver(collectPicked(event.target.files))
    event.target.value = ''
  }

  const className = ['dropzone', dragging ? 'dragging' : '', disabled ? 'disabled' : ''].join(' ')
  return (
    <div className={className} onDragOver={onDragOver} onDragLeave={onDragLeave} onDrop={onDrop}>
      <div className="dropzone-title">
        {reading ? 'Читаю содержимое папок…' : 'Перетащите сюда папки, файлы или ZIP-архивы с чеками'}
      </div>
      <div className="hint">
        Категория и подкатегория берутся из названий папок, например{' '}
        <code>01_Обеспечение/Интернет/чек.pdf</code>. Подходят PDF и изображения: JPG, PNG, HEIC, WEBP, TIFF.
        Оригиналы на вашем диске не изменяются.
      </div>
      <div className="dropzone-actions">
        <button type="button" disabled={disabled} onClick={() => fileInput.current?.click()}>
          Выбрать файлы или ZIP
        </button>
        <button type="button" disabled={disabled} onClick={() => folderInput.current?.click()}>
          Выбрать папку
        </button>
      </div>
      <input ref={fileInput} type="file" multiple hidden accept={ACCEPT} onChange={onPicked} />
      <input ref={folderInput} type="file" multiple hidden onChange={onPicked} />
    </div>
  )
}
