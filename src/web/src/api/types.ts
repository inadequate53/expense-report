export type DocEngineStatus = 'disabled' | 'starting' | 'running' | 'unavailable'

/** Что умеет DocEngine на этом компьютере: qr, pdf_text, ocr, heic. */
export type DocEngineCapability = 'qr' | 'pdf_text' | 'ocr' | 'heic'

export interface DocEngineHealth {
  status: DocEngineStatus
  version: string | null
  message: string | null
  /** null, если DocEngine не запущен. */
  capabilities: DocEngineCapability[] | null
}

export interface SystemStatus {
  api: string
  version: string
  docEngine: DocEngineHealth
}

export interface Subcategory {
  code: string
  name: string
}

export interface Category {
  code: string
  order: number
  name: string
  shortName: string
  /** Название в таблице, как в шаблоне: «1. Обеспечение офисов». */
  reportName: string
  /** Имя листа категории в Excel. */
  sheetName: string
  folderName: string
  subcategories: Subcategory[]
}

export interface Catalog {
  categories: Category[]
}

export interface PeriodInput {
  title: string
  /** Дата в формате yyyy-MM-dd. */
  startDate: string
  endDate: string
}

export interface PeriodListItem extends PeriodInput {
  id: string
  /** Имя комплекта по умолчанию: «Отчет_2026-07». */
  defaultName: string
  documentCount: number
  needsCategoryCount: number
  duplicateCount: number
  /** Строки расхода — документы без дубликатов. */
  lineCount: number
  confirmedCount: number
}

export interface SubcategoryCount {
  code: string
  name: string
  count: number
}

export interface CategoryCount {
  code: string
  reportName: string
  count: number
  withoutSubcategoryCount: number
  subcategories: SubcategoryCount[]
}

export interface PeriodSummary {
  documentCount: number
  totalSizeBytes: number
  duplicateCount: number
  /** Документы без категории или без подкатегории. */
  needsCategoryCount: number
  withoutCategoryCount: number
  categories: CategoryCount[]
  recognition: RecognitionSummary
  review: ReviewSummary
}

/** Ход проверки строк расхода. */
export interface ReviewSummary {
  lineCount: number
  confirmedCount: number
  /** Сколько строк можно подтвердить разом: распознаны уверенно и заполнены полностью. */
  autoConfirmableCount: number
  /** Строки с датой вне периода. */
  outOfPeriodCount: number
  confirmedAmountKopecks: number
}

export interface RecognitionSummary {
  pendingCount: number
  doneCount: number
  failedCount: number
  /** Неподтверждённые строки, которым нужно внимание: ошибка, сомнения, дата вне периода. */
  needsReviewCount: number
  /** Сумма строк без дубликатов; возвраты вычтены. */
  amountKopecks: number
}

export interface Period extends PeriodInput {
  id: string
  defaultName: string
  createdAt: string
  summary: PeriodSummary
}

export type FileKind = 'pdf' | 'jpeg' | 'png' | 'heic' | 'webp' | 'tiff' | 'bmp' | 'gif'

export type ClassificationSource = 'none' | 'folder' | 'manual'

export type RecognitionStatus = 'pending' | 'done' | 'failed'

export type ReceiptType = 'other' | 'fiscalReceipt' | 'bankTransfer'

export type SettlementType = 'income' | 'incomeReturn' | 'expense' | 'expenseReturn'

/** Откуда взято значение: QR-код, текстовый слой PDF, OCR или имя файла. */
export type FieldSource = 'qr' | 'pdfText' | 'ocr' | 'fileName'

export type FieldConfidence = 'low' | 'medium' | 'high'

export interface RecognizedValue<T> {
  value: T
  source: FieldSource
  confidence: FieldConfidence
}

export interface Recognition {
  status: RecognitionStatus
  error: string | null
  completedAt: string | null
  type: ReceiptType
  /** yyyy-MM-dd */
  date: RecognizedValue<string> | null
  /** HH:mm:ss */
  time: RecognizedValue<string> | null
  amountKopecks: RecognizedValue<number> | null
  seller: RecognizedValue<string> | null
  sellerInn: RecognizedValue<string> | null
  fn: RecognizedValue<string> | null
  fd: RecognizedValue<string> | null
  fp: RecognizedValue<string> | null
  operation: RecognizedValue<SettlementType> | null
  /** Комиссия банка — отдельно от суммы. */
  feeKopecks: number | null
  needsReview: boolean
  warnings: string[]
  pageCount: number
  engine: string | null
}

export interface RecognitionText {
  documentId: string
  text: string | null
  engine: string | null
}

export type LineStatus = 'new' | 'confirmed'

/** Поля строки расхода, которые может предложить распознавание. */
export type LineField = 'date' | 'amountKopecks' | 'details'

/** Поворот документа по часовой стрелке. */
export type Rotation = 0 | 90 | 180 | 270

export interface LineSuggestion {
  date: string | null
  amountKopecks: number | null
  details: string | null
}

/** Строка расхода для листа «Траты». Сумма со знаком: у возврата отрицательная. */
export interface ExpenseLine {
  /** yyyy-MM-dd */
  date: string | null
  amountKopecks: number | null
  details: string | null
  comment: string | null
  status: LineStatus
  confirmedAt: string | null
  /** Поля, исправленные вручную (отличаются от распознанных). */
  editedFields: LineField[]
  /** Что предлагает распознавание — для кнопки «Как распознано». */
  suggested: LineSuggestion
}

/** Строка целиком, как на экране проверки. confirm: true — подтвердить, false — снять, null — не менять. */
export interface LineInput {
  date: string | null
  amountKopecks: number | null
  details: string | null
  comment: string | null
  categoryCode: string | null
  subcategoryCode: string | null
  confirm: boolean | null
}

export interface DocumentItem {
  id: string
  fileName: string
  sourcePath: string
  folder: string
  kind: FileKind
  sizeBytes: number
  sha256: string
  categoryCode: string | null
  subcategoryCode: string | null
  classificationSource: ClassificationSource
  classificationNote: string | null
  duplicateOfId: string | null
  importedAt: string
  contentUrl: string
  rotation: Rotation
  recognition: Recognition
  line: ExpenseLine
}

export interface ImportIssue {
  path: string
  reason: string
}

export interface ImportResult {
  added: number
  alreadyImported: number
  duplicates: number
  needsCategory: number
  ignoredSystemFiles: number
  skipped: ImportIssue[]
}
