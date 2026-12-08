import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { isAxiosError } from 'axios'
import { toast } from 'sonner'
import { api, apiErrorMessage } from '../../lib/api'
import { Modal } from '../../components/Modal'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { Pagination } from '../../components/Pagination'
import { schoolDateTime, schoolToday, schoolTime } from '../../lib/schoolTime'
import { useDebouncedValue } from '../../lib/useDebouncedValue'
import { FilterPanel } from '../../components/FilterPanel'
import { QueryState } from '../../components/QueryState'
import type { Recipe } from './operationsApi'

function normalizeRecipeQuantity(value: string) {
  const normalizedInput = value.replace(',', '.').replace(/[^\d.]/g, '')
  if (!normalizedInput) return ''

  const decimalIndex = normalizedInput.indexOf('.')
  const integerPart =
    decimalIndex === -1
      ? normalizedInput
      : normalizedInput.slice(0, decimalIndex)
  const decimalPart =
    decimalIndex === -1
      ? ''
      : normalizedInput.slice(decimalIndex + 1).replaceAll('.', '')
  const normalizedInteger = integerPart.replace(/^0+(?=\d)/, '')

  return decimalIndex === -1
    ? normalizedInteger
    : `${normalizedInteger || '0'}.${decimalPart}`
}

type Ingredient = {
  id: string
  name: string
  unit: string
  nutrition?: {
    versionId: string
    version: number
    energyKcalPer100G: number
    proteinGPer100G: number
    fatGPer100G?: number
    carbGPer100G?: number
    source?: string
  } | null
}
type NutritionTotals = {
  kcal: number
  proteinG: number
  fatG: number | null
  carbG: number | null
}
type NutritionLine = {
  ingredientId: string
  ingredientName: string
  gramsPerPortion: number
  contribution: NutritionTotals
  changedFromPinned?: boolean
  input?: {
    quantity: number | null
    unit: string | null
    weightBasis: string
    servingBasis: number
  } | null
  conversion?: {
    gramsPerMl: number | null
    edibleFractionApplied: number | null
    edibleGramsPerPortion: number
  } | null
  source?: string | null
  sourceRef?: string | null
}
type Nutrition = {
  perServing: NutritionTotals
  lines: NutritionLine[]
  mode?: string
  pinnedPerServing?: NutritionTotals | null
  deltaFromPinned?: NutritionTotals | null
  incompleteData?: {
    ingredientId: string
    ingredientName: string
    nutrientVersionId: string
    missingFields: string[]
  }[] | null
  unverifiedConversions?: {
    ingredientId: string
    name: string
  }[] | null
  inputs?: {
    recipeVersion: number
    recipeVersionRecordedAt: string
    servingBasis: number
    validAt: string | null
    knownAt: string | null
  } | null
}

const nutritionMetrics = [
  { key: 'kcal', label: 'Năng lượng', unit: 'kcal' },
  { key: 'proteinG', label: 'Đạm', unit: 'g' },
  { key: 'fatG', label: 'Béo', unit: 'g' },
  { key: 'carbG', label: 'Carbohydrate', unit: 'g' },
] as const

type NutritionMetricKey = (typeof nutritionMetrics)[number]['key']

function hasInvalidRecipeLines(lines: ReadonlyArray<{ quantity: string }>) {
  return lines.some(({ quantity }) => {
    const parsedQuantity = Number(quantity)
    return !quantity || !Number.isFinite(parsedQuantity) || parsedQuantity <= 0
  })
}

function nutrientNumber(value: number | null | undefined): string {
  if (value === null || value === undefined) return 'Chưa đủ dữ liệu'
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(value)
}

function signedNutrientNumber(value: number | null | undefined): string {
  if (value === null || value === undefined) return 'Chưa đủ dữ liệu'
  if (value > 0) return `+${nutrientNumber(value)}`
  if (value < 0) return `−${nutrientNumber(Math.abs(value))}`
  return nutrientNumber(value)
}

function nutritionValue(totals: NutritionTotals, key: NutritionMetricKey) {
  return totals[key]
}

function NutritionResults({ result }: Readonly<{ result: Nutrition }>) {
  const missingFields: Record<string, string> = {
    energyKcal: 'năng lượng',
    proteinG: 'đạm',
    fatG: 'béo',
    carbG: 'carbohydrate',
  }
  const incomplete = result.incompleteData ?? []
  const unverified = result.unverifiedConversions ?? []
  const modeLabel =
    result.mode === 'pinned' ? 'Theo phiên bản đã lưu' : 'Theo dữ liệu hiện hành'

  return (
    <section className="nutrition-result" aria-live="polite">
      <header className="nutrition-result-head">
        <div>
          <p className="nutrition-result-kicker">Kết quả tính</p>
          <h3>Dinh dưỡng mỗi suất</h3>
          {result.inputs && (
            <p className="nutrition-result-context">
              Phiên bản {result.inputs.recipeVersion} · {result.inputs.servingBasis} suất
            </p>
          )}
        </div>
        <span className="nutrition-mode">{modeLabel}</span>
      </header>

      <div className="nutrition-metrics">
        {nutritionMetrics.map((metric) => (
          <article className="nutrition-metric" key={metric.key}>
            <span>{metric.label}</span>
            <strong>{nutrientNumber(nutritionValue(result.perServing, metric.key))}</strong>
            <small>{metric.unit} / suất</small>
          </article>
        ))}
      </div>

      {result.mode !== 'pinned' && result.pinnedPerServing && result.deltaFromPinned && (
        <section className="nutrition-comparison" aria-label="So sánh với phiên bản đã lưu">
          <h4>So với phiên bản đã lưu</h4>
          <p className="nutrition-comparison-note">
            Chênh lệch dinh dưỡng mỗi suất theo dữ liệu hiện hành
          </p>
          <div className="nutrition-comparison-grid">
            {nutritionMetrics.map((metric) => (
              <div key={metric.key}>
                <span>{metric.label}</span>
                <strong>
                  {signedNutrientNumber(nutritionValue(result.deltaFromPinned!, metric.key))}{' '}
                  {metric.unit}
                </strong>
              </div>
            ))}
          </div>
        </section>
      )}

      {(incomplete.length > 0 || unverified.length > 0) && (
        <div className="nutrition-warning" aria-live="polite">
          <strong>Có dữ liệu cần kiểm tra</strong>
          {incomplete.length > 0 && (
            <ul>
              {incomplete.map((item) => (
                <li key={item.nutrientVersionId ?? item.ingredientId}>
                  {item.ingredientName}: thiếu{' '}
                  {item.missingFields.map((field) => missingFields[field] ?? field).join(', ')}.
                </li>
              ))}
            </ul>
          )}
          {unverified.length > 0 && (
            <p>
              Chưa xác minh được quy đổi ml sang g cho:{' '}
              {unverified.map((item) => item.name).join(', ')}.
            </p>
          )}
        </div>
      )}

      <details className="nutrition-breakdown">
        <summary>Chi tiết thành phần ({result.lines.length})</summary>
        <div className="nutrition-line-list">
          {result.lines.map((line) => (
            <article className="nutrition-line-card" key={line.ingredientId}>
              <header>
                <div>
                  <h4>{line.ingredientName}</h4>
                  {line.input?.quantity !== null && line.input?.quantity !== undefined && (
                    <p className="nutrition-line-quantity">
                      {nutrientNumber(line.input.quantity)} {line.input.unit ?? ''} cho{' '}
                      {line.input.servingBasis} suất
                    </p>
                  )}
                </div>
                {line.changedFromPinned && (
                  <span className="nutrition-changed">Dữ liệu đã cập nhật</span>
                )}
              </header>
              <p className="nutrition-line-subtitle">
                Đóng góp dinh dưỡng mỗi suất
              </p>
              <dl className="nutrition-line-metrics">
                {nutritionMetrics.map((metric) => (
                  <div key={metric.key}>
                    <dt>{metric.label}</dt>
                    <dd>
                      {nutrientNumber(nutritionValue(line.contribution, metric.key))}{' '}
                      {metric.unit}
                    </dd>
                  </div>
                ))}
              </dl>
              <dl className="nutrition-line-meta">
                <div>
                  <dt>Lượng quy đổi mỗi suất</dt>
                  <dd>{nutrientNumber(line.gramsPerPortion)} g</dd>
                </div>
                {line.input?.weightBasis && (
                  <div>
                    <dt>Cách tính lượng</dt>
                    <dd>
                      {line.input.weightBasis === 'edible'
                        ? 'Phần ăn được'
                        : 'Nguyên liệu chưa sơ chế'}
                    </dd>
                  </div>
                )}
                {line.source && (
                  <div>
                    <dt>Nguồn dinh dưỡng</dt>
                    <dd>{line.source}</dd>
                  </div>
                )}
                {line.sourceRef && (
                  <div>
                    <dt>Tài liệu tham chiếu</dt>
                    <dd>{line.sourceRef}</dd>
                  </div>
                )}
                {line.conversion?.gramsPerMl != null && (
                  <div>
                    <dt>Mật độ quy đổi</dt>
                    <dd>{nutrientNumber(line.conversion.gramsPerMl)} g/ml</dd>
                  </div>
                )}
              </dl>
            </article>
          ))}
          {result.lines.length === 0 && (
            <p className="empty-state">Phiên bản này chưa có thành phần.</p>
          )}
        </div>

        <details className="nutrition-inputs">
          <summary>Mốc dữ liệu và phiên bản</summary>
          <dl className="nutrition-input-grid">
            {result.inputs && (
              <>
                <div>
                  <dt>Phiên bản công thức</dt>
                  <dd>{result.inputs.recipeVersion}</dd>
                </div>
                <div>
                  <dt>Số suất của công thức</dt>
                  <dd>{result.inputs.servingBasis}</dd>
                </div>
                <div>
                  <dt>Phiên bản được ghi nhận</dt>
                  <dd>{schoolDateTime(result.inputs.recipeVersionRecordedAt)}</dd>
                </div>
                {result.inputs.validAt && (
                  <div>
                    <dt>Dữ liệu có hiệu lực tại</dt>
                    <dd>{schoolDateTime(result.inputs.validAt)}</dd>
                  </div>
                )}
                {result.inputs.knownAt && (
                  <div>
                    <dt>Dữ liệu được ghi nhận đến</dt>
                    <dd>{schoolDateTime(result.inputs.knownAt)}</dd>
                  </div>
                )}
              </>
            )}
          </dl>
        </details>
      </details>
    </section>
  )
}

function missingNutrientMessage(error: unknown): string | null {
  if (!isAxiosError(error)) return null
  const data = error.response?.data as
    | { code?: unknown; missingIngredients?: unknown }
    | undefined
  if (data?.code !== 'NUTRIENT_DATA_MISSING') return null

  const names = Array.isArray(data.missingIngredients)
    ? data.missingIngredients
        .map((item) => {
          if (typeof item !== 'object' || item === null || !('name' in item))
            return ''
          return typeof item.name === 'string' ? item.name.trim() : ''
        })
        .filter(Boolean)
    : []
  const ingredients = names.length > 0 ? `: ${names.join(', ')}` : ''
  return `Chưa có dữ liệu dinh dưỡng hiệu lực hiện tại cho nguyên liệu${ingredients}. Hãy cập nhật dinh dưỡng rồi lưu công thức.`
}

export function KitchenWorkspace() {
  const [search, setSearch] = useState(''),
    [page, setPage] = useState(1)
  const [edit, setEdit] = useState<Ingredient | 'new' | 'recipe' | null>(null),
    [busy, setBusy] = useState(false)
  const [recipeId, setRecipeId] = useState(''),
    [version, setVersion] = useState(1),
    [nutrition, setNutrition] = useState<Nutrition | null>(null)
  const [mode, setMode] = useState('recompute'),
    [lines, setLines] = useState<
      {
        ingredientId: string
        name: string
        unit: string
        quantity: string
        weightBasis: 'gross' | 'edible'
      }[]
    >([])
  const [recipeEditing, setRecipeEditing] = useState(false)
  const [pickerSearch, setPickerSearch] = useState('')
  const pickerTerm = useDebouncedValue(pickerSearch)
  const picker = useQuery({
    queryKey: ['ingredient-picker', pickerTerm],
    enabled: edit === 'recipe',
    queryFn: async () =>
      (
        await api.get<{ items: Ingredient[]; total: number }>(
          '/kitchen/ingredients',
          { params: { search: pickerTerm, pageSize: 25, page: 1 } },
        )
      ).data,
  })
  const [recipeSearch, setRecipeSearch] = useState('')
  const [recipePage, setRecipePage] = useState(1)
  const recipeSearchTerm = useDebouncedValue(recipeSearch)
  const recipes = useQuery({
    queryKey: ['recipe-catalog', recipeSearchTerm, recipePage],
    queryFn: async () =>
      (
        await api.get<{ items: Recipe[]; total: number }>(
          '/kitchen/recipes',
          {
            params: {
              search: recipeSearchTerm,
              page: recipePage,
              pageSize: 25,
            },
          },
        )
      ).data,
  })
  const searchTerm = useDebouncedValue(search)
  const ingredients = useQuery({
    queryKey: ['ingredient-catalog', searchTerm, page],
    queryFn: async () =>
      (
        await api.get<{ items: Ingredient[]; total: number }>(
          '/kitchen/ingredients',
          { params: { search: searchTerm, page, pageSize: 25 } },
        )
      ).data,
  })
  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const values = new FormData(event.currentTarget),
      text = (key: string) => {
        const value = values.get(key)
        return typeof value === 'string' ? value.trim() : ''
      },
      number = (key: string) => Number(text(key))
    if (edit === 'recipe' && hasInvalidRecipeLines(lines)) {
      toast.error('Tổng lượng phải lớn hơn 0.', { toasterId: 'edit-modal' })
      return
    }
    setBusy(true)
    try {
      if (edit === 'new')
        await api.post('/kitchen/ingredients', {
          name: text('name'),
          unit: text('unit'),
        })
      else if (edit === 'recipe') {
        const common = {
          servingBasis: number('servingBasis'),
          lines: lines.map(({ ingredientId, quantity, unit, weightBasis }) => ({
            ingredientId,
            quantity: Number(quantity),
            unit,
            weightBasis,
          })),
        }
        const isVersion = recipeEditing
        const payload = isVersion
          ? {
              ...common,
              expectedVersion: number('expectedVersion'),
              reason: text('reason') || undefined,
            }
          : { ...common, name: text('name') }
        const response = await api.post<{ recipeId: string; version: number }>(
          isVersion
            ? `/kitchen/recipes/${encodeURIComponent(text('existing'))}/versions`
            : '/kitchen/recipes',
          payload,
        )
        setRecipeId(response.data.recipeId)
        setVersion(response.data.version)
        setNutrition(null)
        await recipes.refetch()
      } else if (edit)
        await api.post(`/kitchen/ingredients/${edit.id}/ingredient-versions`, {
          validFrom: `${text('validFrom')}:00+07:00`,
          supersedesId: values.has('supersede')
            ? edit.nutrition?.versionId
            : undefined,
          ediblePercent: number('ediblePercent'),
          energyKcal: number('energyKcal'),
          proteinG: number('proteinG'),
          fatG: number('fatG'),
          carbG: number('carbG'),
          source: text('source'),
          sourceRef: text('sourceRef') || null,
          gramsPerMl: text('gramsPerMl') ? number('gramsPerMl') : null,
        })
      setEdit(null)
      toast.success('Đã lưu dữ liệu.')
      await ingredients.refetch()
    } catch (error) {
      const message = edit === 'recipe' ? missingNutrientMessage(error) : null
      toast.error(message ?? apiErrorMessage(error), { toasterId: 'edit-modal' })
    } finally {
      setBusy(false)
    }
  }
  async function lookup() {
    if (busy) return
    setBusy(true)
    setNutrition(null)
    try {
      setNutrition(
        (
          await api.get<Nutrition>(
            `/kitchen/recipes/${encodeURIComponent(recipeId)}/versions/${version}/nutrition`,
            { params: { mode } },
          )
        ).data,
      )
    } catch (error) {
      toast.error(apiErrorMessage(error))
    } finally {
      setBusy(false)
    }
  }
  const field = (
    key: string,
    label: string,
    type = 'text',
    initial = '',
    required = true,
  ) => (
    <label className="field" key={key}>
      {label}
      <input
        name={key}
        type={type}
        defaultValue={initial}
        required={required}
        disabled={busy}
        maxLength={type === 'text' ? 500 : undefined}
        min={type === 'number' ? 0 : undefined}
        step={type === 'number' ? 'any' : undefined}
      />
    </label>
  )
  function editorTitle() {
    if (edit === 'new') return 'Thêm nguyên liệu'
    if (edit === 'recipe') return 'Công thức'
    return edit ? `Dinh dưỡng: ${edit.name}` : ''
  }
  function editorFields() {
    if (edit === 'new')
      return (
        <>
          {field('name', 'Tên nguyên liệu')}
          <label className="field">
            <span>Đơn vị</span>
            <select name="unit">
              <option value="g">g</option>
              <option value="ml">ml</option>
            </select>
          </label>
        </>
      )
    if (edit === 'recipe')
      return (
        <>
          <label className="field">
            <span>Thao tác công thức</span>
            <select
              value={recipeEditing ? 'version' : 'new'}
              disabled={busy}
              onChange={(e) => setRecipeEditing(e.target.value === 'version')}
            >
              <option value="new">Tạo công thức mới</option>
              <option value="version">Thêm phiên bản công thức</option>
            </select>
          </label>
          {recipeEditing ? (
            <>
              {field('existing', 'Mã công thức', 'text', recipeId)}
              {field(
                'expectedVersion',
                'Phiên bản đối chiếu',
                'number',
                String(version),
              )}
            </>
          ) : (
            field('name', 'Tên công thức')
          )}
          {field('servingBasis', 'Số suất', 'number', '1')}
          {recipeEditing &&
            field('reason', 'Lý do phiên bản mới', 'text', '', false)}
          <label className="field">
            <span>Tìm thành phần</span>
            <input
              value={pickerSearch}
              onChange={(e) => setPickerSearch(e.target.value)}
              disabled={busy}
            />
          </label>
          <QueryState
            loading={picker.isPending}
            error={picker.isError}
            loadingMessage="Đang tìm nguyên liệu…"
            errorMessage="Không tải được nguyên liệu."
            onRetry={() => {
              void picker.refetch()
            }}
          >
            {null}
          </QueryState>
          <label className="field">
            <span>Thêm thành phần</span>
            <p className="muted">
              Chỉ chọn được nguyên liệu có dữ liệu dinh dưỡng đang hiệu lực. Hãy
              cập nhật nguyên liệu ở danh sách trước nếu đang thiếu.
            </p>
            <select
              value=""
              onChange={(e) => {
                const item = picker.data?.items.find(
                  (x) => x.id === e.target.value,
                )
                if (item && !lines.some((x) => x.ingredientId === item.id))
                  setLines([
                    ...lines,
                    {
                      ingredientId: item.id,
                      name: item.name,
                      unit: item.unit,
                      quantity: '1',
                      weightBasis: 'gross',
                    },
                  ])
              }}
            >
              <option value="">Chọn nguyên liệu</option>
              {picker.data?.items.map((x) => (
                <option
                  value={x.id}
                  key={x.id}
                  disabled={!x.nutrition?.versionId}
                >
                  {x.name} ({x.unit})
                  {!x.nutrition?.versionId && ' · Chưa có dữ liệu dinh dưỡng'}
                </option>
              ))}
            </select>
          </label>
          {lines.map((line, index) => (
            <div key={line.ingredientId}>
              <label className="field">
                <span>Cách tính định lượng</span>
                <select
                  value={line.weightBasis}
                  disabled={busy}
                  onChange={(e) =>
                    setLines(
                      lines.map((item, i) =>
                        i === index
                          ? {
                              ...item,
                              weightBasis: e.target.value as 'gross' | 'edible',
                            }
                          : item,
                      ),
                    )
                  }
                >
                  <option value="gross">Nguyên liệu chưa sơ chế</option>
                  <option value="edible">Phần ăn được</option>
                </select>
              </label>
              <label className="field">
                <span>
                  {line.name} — tổng lượng ({line.unit})
                </span>
                <input
                  required
                  type="text"
                  inputMode="decimal"
                  value={line.quantity}
                  onChange={(e) =>
                    setLines(
                      lines.map((x, i) =>
                        i === index
                          ? {
                              ...x,
                              quantity: normalizeRecipeQuantity(
                                e.target.value,
                              ),
                            }
                          : x,
                      ),
                    )
                  }
                />
              </label>
              <button
                type="button"
                className="button secondary"
                onClick={() => setLines(lines.filter((_, i) => i !== index))}
              >
                Bỏ thành phần
              </button>
            </div>
          ))}
        </>
      )
    if (edit)
      return (
        <>
          {field(
            'validFrom',
            'Ngày bắt đầu áp dụng',
            'datetime-local',
            `${schoolToday()}T${schoolTime(new Date().toISOString())}`,
          )}
          {field('ediblePercent', 'Tỷ lệ ăn được (%)', 'number', '100')}
          {field('energyKcal', 'Năng lượng / 100g (kcal)', 'number')}
          {field('proteinG', 'Đạm / 100g (g)', 'number')}
          {field('fatG', 'Béo / 100g (g)', 'number')}
          {field('carbG', 'Carbohydrate / 100g (g)', 'number')}
          {field('source', 'Nguồn dữ liệu')}
          {edit.nutrition?.versionId && (
            <label className="checkbox-field">
              <input type="checkbox" name="supersede" disabled={busy} />
              <span>Thay thế bản dinh dưỡng đang áp dụng</span>
            </label>
          )}
          {field('sourceRef', 'Tài liệu tham chiếu', 'text', '', false)}
          {field(
            'gramsPerMl',
            'Khối lượng g/ml (nguyên liệu lỏng)',
            'number',
            '',
            false,
          )}
        </>
      )
    return null
  }
  return (
    <>
      <h1>Nguyên liệu & công thức</h1>
      <section className="panel workflow-lists">
        <div className="panel-head">
          <h2>Nguyên liệu</h2>
          <button
            type="button"
            className="button primary"
            onClick={() => setEdit('new')}
          >
            Thêm nguyên liệu
          </button>
        </div>
        <FilterPanel activeCount={search ? 1 : 0}>
          <div className="list-toolbar">
            <label className="field">
              <span>Tìm nguyên liệu</span>
              <input
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value)
                  setPage(1)
                }}
              />
            </label>
          </div>
        </FilterPanel>
        <QueryState
          loading={ingredients.isPending}
          error={ingredients.isError}
          loadingMessage="Đang tải…"
          errorMessage="Không tải được nguyên liệu."
        >
          <div className="table-wrap">
            <ResponsiveTable>
              <thead>
                <tr>
                  <th>Tên</th>
                  <th>Đơn vị</th>
                  <th>Phiên bản</th>
                  <th>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {ingredients.data?.items.map((item) => (
                  <tr key={item.id}>
                    <td>{item.name}</td>
                    <td>{item.unit}</td>
                    <td>{item.nutrition?.version ?? 'Chưa có dinh dưỡng'}</td>
                    <td>
                      <button
                        type="button"
                        className="button secondary"
                        onClick={() => setEdit(item)}
                      >
                        Dinh dưỡng
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </ResponsiveTable>
            {ingredients.data?.items.length === 0 && (
              <p className="empty-state">Không có nguyên liệu phù hợp.</p>
            )}
          </div>
        </QueryState>
        <Pagination
          page={page}
          total={ingredients.data?.total ?? 0}
          pageSize={25}
          onChange={setPage}
        />
      </section>
      <section className="panel workflow-lists">
        <div className="panel-head">
          <h2>Công thức</h2>
          <button
            type="button"
            className="button primary"
            onClick={() => {
              setLines([])
              setRecipeEditing(Boolean(recipeId))
              setEdit('recipe')
            }}
          >
            Tạo / thêm phiên bản
          </button>
        </div>
        <div className="recipe-catalog">
          <h3 className="recipe-catalog-title">Danh sách công thức</h3>
          <FilterPanel activeCount={recipeSearch ? 1 : 0}>
            <div className="list-toolbar">
              <label className="field">
                <span>Tìm theo tên hoặc mã công thức</span>
                <input
                  value={recipeSearch}
                  onChange={(e) => {
                    setRecipeSearch(e.target.value)
                    setRecipePage(1)
                  }}
                />
              </label>
            </div>
          </FilterPanel>
          <QueryState
            loading={recipes.isPending}
            error={recipes.isError}
            loadingMessage="Đang tải danh sách công thức…"
            errorMessage="Không tải được danh sách công thức."
            onRetry={() => void recipes.refetch()}
          >
            <div className="table-wrap">
              <ResponsiveTable>
                <thead>
                  <tr>
                    <th>Tên công thức</th>
                    <th>Mã công thức</th>
                    <th>Phiên bản</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {recipes.data?.items.map((item) => (
                    <tr key={item.recipeId}>
                      <td>{item.name}</td>
                      <td>{item.recipeId}</td>
                      <td>{item.version}</td>
                      <td>
                        <button
                          type="button"
                          className="button secondary"
                          aria-label={`Chọn công thức ${item.name}`}
                          onClick={() => {
                            setRecipeId(item.recipeId)
                            setVersion(item.version)
                            setNutrition(null)
                          }}
                        >
                          Chọn
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </ResponsiveTable>
              {recipes.data?.items.length === 0 && (
                <p className="empty-state">Chưa có công thức phù hợp.</p>
              )}
            </div>
          </QueryState>
          <Pagination
            page={recipePage}
            total={recipes.data?.total ?? 0}
            pageSize={25}
            busy={recipes.isFetching}
            onChange={setRecipePage}
          />
        </div>
        <form
          className="workflow-form"
          onSubmit={(e) => {
            e.preventDefault()
            void lookup()
          }}
        >
          <label className="field">
            <span>Mã công thức</span>
            <input
              required
              value={recipeId}
              onChange={(e) => {
                setRecipeId(e.target.value)
                setNutrition(null)
              }}
            />
          </label>
          <label className="field">
            <span>Phiên bản</span>
            <input
              required
              type="number"
              min="1"
              value={version}
              onChange={(e) => {
                setVersion(Number(e.target.value))
                setNutrition(null)
              }}
            />
          </label>
          <label className="field">
            <span>Dữ liệu tính</span>
            <select
              value={mode}
              onChange={(e) => {
                setMode(e.target.value)
                setNutrition(null)
              }}
            >
              <option value="recompute">Tính theo dữ liệu hiện hành</option>
              <option value="pinned">Theo phiên bản đã lưu</option>
            </select>
          </label>
          <button className="button secondary" type="submit" disabled={busy}>
            Xem dinh dưỡng
          </button>
          {nutrition && (
            <NutritionResults result={nutrition} />
          )}
        </form>
      </section>
      {edit && (
        <Modal title={editorTitle()} busy={busy} onClose={() => setEdit(null)}>
          <form className="workflow-form" onSubmit={save}>
            {editorFields()}
            <button
              type="submit"
              className="button primary"
              disabled={busy || (edit === 'recipe' && !lines.length)}
            >
              Lưu
            </button>
          </form>
        </Modal>
      )}
    </>
  )
}
