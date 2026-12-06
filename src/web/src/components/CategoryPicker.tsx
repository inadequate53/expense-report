import type { Catalog } from '../api/types'

interface Props {
  catalog: Catalog
  categoryCode: string | null
  subcategoryCode: string | null
  disabled?: boolean
  onChange: (categoryCode: string | null, subcategoryCode: string | null) => void
}

/** Подкатегории всегда из выбранной категории: недопустимую пару выбрать нельзя. */
export function CategoryPicker({ catalog, categoryCode, subcategoryCode, disabled, onChange }: Props) {
  const category = catalog.categories.find((c) => c.code === categoryCode) ?? null

  return (
    <div className="picker">
      <select
        aria-label="Категория"
        value={category?.code ?? ''}
        disabled={disabled}
        className={category ? '' : 'empty'}
        onChange={(e) => onChange(e.target.value || null, null)}
      >
        <option value="">— категория —</option>
        {catalog.categories.map((c) => (
          <option key={c.code} value={c.code}>
            {c.reportName}
          </option>
        ))}
      </select>
      <select
        aria-label="Подкатегория"
        value={category?.subcategories.some((s) => s.code === subcategoryCode) ? (subcategoryCode ?? '') : ''}
        disabled={disabled || !category}
        className={subcategoryCode ? '' : 'empty'}
        onChange={(e) => onChange(category?.code ?? null, e.target.value || null)}
      >
        <option value="">— подкатегория —</option>
        {category?.subcategories.map((s) => (
          <option key={s.code} value={s.code}>
            {s.name}
          </option>
        ))}
      </select>
    </div>
  )
}
