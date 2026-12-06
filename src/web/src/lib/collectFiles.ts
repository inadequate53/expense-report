import type { UploadItem } from '../api/client'

function readFile(entry: FileSystemFileEntry): Promise<File> {
  return new Promise((resolve, reject) => entry.file(resolve, reject))
}

function readBatch(reader: FileSystemDirectoryReader): Promise<FileSystemEntry[]> {
  return new Promise((resolve, reject) => reader.readEntries(resolve, reject))
}

async function walk(entry: FileSystemEntry, out: UploadItem[]): Promise<void> {
  if (entry.isFile) {
    const file = await readFile(entry as FileSystemFileEntry)
    out.push({ file, path: entry.fullPath.replace(/^\/+/, '') })
    return
  }

  if (entry.isDirectory) {
    const reader = (entry as FileSystemDirectoryEntry).createReader()
    // readEntries отдаёт содержимое папки частями, пока не вернёт пустой список.
    for (;;) {
      const batch = await readBatch(reader)
      if (batch.length === 0) break
      for (const child of batch) await walk(child, out)
    }
  }
}

/**
 * Файлы из перетаскивания с сохранением путей папок. Записи нужно получить синхронно,
 * до первого await: после выхода из обработчика события браузер очищает DataTransfer.
 */
export function collectDropped(dataTransfer: DataTransfer): Promise<UploadItem[]> {
  const entries: FileSystemEntry[] = []
  const looseFiles: File[] = []
  for (const item of Array.from(dataTransfer.items)) {
    if (item.kind !== 'file') continue
    const entry = item.webkitGetAsEntry()
    if (entry) entries.push(entry)
    else {
      const file = item.getAsFile()
      if (file) looseFiles.push(file)
    }
  }

  return (async () => {
    const out: UploadItem[] = looseFiles.map((file) => ({ file, path: file.name }))
    for (const entry of entries) await walk(entry, out)
    return out
  })()
}

/** Файлы из диалога выбора. Для папки браузер заполняет webkitRelativePath. */
export function collectPicked(files: FileList): UploadItem[] {
  return Array.from(files).map((file) => ({ file, path: file.webkitRelativePath || file.name }))
}

/** Делит загрузку на части, чтобы один запрос не был слишком большим и прогресс был плавным. */
export function toBatches(items: UploadItem[], maxBytes = 64 * 1024 * 1024, maxFiles = 50): UploadItem[][] {
  const batches: UploadItem[][] = []
  let current: UploadItem[] = []
  let currentBytes = 0
  for (const item of items) {
    if (current.length > 0 && (current.length >= maxFiles || currentBytes + item.file.size > maxBytes)) {
      batches.push(current)
      current = []
      currentBytes = 0
    }
    current.push(item)
    currentBytes += item.file.size
  }
  if (current.length > 0) batches.push(current)
  return batches
}
