import { useState } from 'react'
import { Pagination } from '../../components/Pagination'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { schoolDate } from '../../lib/schoolTime'
import { mealTypeLabel } from '../../lib/mealTypes'
import type { Comparison, IngredientUse, Issue, ReportMeal, ReportPayload, ReportPreview } from './monthlyReportApi'

export const mealTypes = [
  ['Breakfast', 'Bữa sáng'], ['Lunch', 'Bữa trưa'], ['Snack', 'Bữa phụ'],
] as const
export const mealName = mealTypeLabel
export const stateName = (value: string) => ({
  DRAFT: 'Bản nháp', REJECTED: 'Đã từ chối', APPROVED: 'Đã duyệt',
  COMPLETE: 'Đầy đủ', INCOMPLETE: 'Thiếu dữ liệu', UNCALCULATED: 'Chưa tính',
  EXPLICIT_GAP: 'Có lượng thiếu nguồn', UNSUPPORTED: 'Không tính được',
} as Record<string, string>)[value] ?? value
const numbers = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 6 })
export const metric = (value: number | null | undefined) => value == null ? 'Chưa có đủ dữ liệu' : numbers.format(value)
export const day = schoolDate
export type ClassNames = ReadonlyMap<string, string>
export const className = (names: ClassNames, id: string) => names.get(id) ?? id
const nutrientNames: Record<string, string> = { kcal: 'Năng lượng (kcal)', proteinG: 'Đạm (g)', fatG: 'Chất béo (g)', carbG: 'Carbohydrate (g)' }
const issueNames: Record<string, string> = {
  NO_APPLICABLE_MEALS: 'Không có bữa ăn phù hợp trong kỳ và lớp đã chọn.',
  MISSING_NUTRIENT_VERSION: 'Thiếu phiên bản dinh dưỡng của nguyên liệu.',
  MISSING_SERVING: 'Thiếu bản ghi phục vụ thực tế.',
  MISSING_SETTLEMENT: 'Thiếu dữ liệu chốt suất.',
  MISSING_PINNED_SETTLEMENT: 'Thiếu bản chốt đã dùng khi phục vụ.',
  STALE_PINNED_SETTLEMENT: 'Bản chốt đã dùng khi phục vụ khác với bản hiện hành.',
  MISSING_SERVED_DISH: 'Thiếu món thực phục vụ.',
  MISSING_ACTUAL_USE: 'Thiếu nguyên liệu thực tế của món.',
  UNSUPPORTED_UNIT: 'Đơn vị nguyên liệu không được hỗ trợ.',
  MISSING_SOURCE: 'Thiếu thông tin phiếu nguồn.',
  SOURCE_INGREDIENT_MISMATCH: 'Phiếu nguồn không khớp với nguyên liệu đã dùng.',
  UNIT_FAMILY_MISMATCH: 'Đơn vị nguyên liệu và phiếu nguồn không cùng nhóm.',
  MISSING_GAP_REASON: 'Thiếu lý do cho lượng nguyên liệu chưa có nguồn.',
  SOURCE_BALANCE: 'Tổng lượng đã phân bổ và lượng thiếu nguồn không khớp với lượng đã dùng.',
  SOURCE_ALLOCATION_INCOMPLETE: 'Một phần nguyên liệu chưa có nguồn.',
  NUTRIENT_INGREDIENT_MISMATCH: 'Phiên bản dinh dưỡng không khớp với nguyên liệu.',
  INVALID_QUANTITY: 'Lượng nguyên liệu không hợp lệ.',
  INVALID_WEIGHT_BASIS: 'Cách xác định khối lượng không hợp lệ.',
  INVALID_EDIBLE_FRACTION: 'Tỷ lệ phần ăn được không hợp lệ.',
  MISSING_DENSITY: 'Thiếu hệ số quy đổi thể tích sang khối lượng.',
  UNKNOWN_FAT: 'Thiếu dữ liệu chất béo.',
  UNKNOWN_CARBOHYDRATE: 'Thiếu dữ liệu carbohydrate.',
}
const inputNames: Record<string, string> = {
  MEAL: 'Bữa ăn', SERVING_VERSION: 'Phiên bản phục vụ', SETTLEMENT: 'Bản chốt suất',
  INPUT_ID: 'Nguyên liệu thực tế', NUTRIENT_VERSION: 'Phiên bản dinh dưỡng', SOURCE_VERSION: 'Phiên bản phiếu nguồn',
  SUPPLIER_REVISION: 'Phiên bản nhà cung cấp', SUPPLIER_NAME: 'Tên nhà cung cấp',
}

export function ReportIssues({ issues }: Readonly<{ issues: Issue[] }>) {
  const messages = [...new Set(issues.map(item => issueNames[item.code] ?? 'Có dữ liệu cần kiểm tra.'))]
  return messages.length > 0 && <ul className="report-issues">{messages.map(message => <li key={message}>{message}</li>)}</ul>
}

function served(meal: ReportMeal) {
  if (meal.mealLevelServedPortionsStatus === 'UNAVAILABLE') return null
  return meal.serving?.mealServedPortions ?? meal.mealLevelServedPortions
}

function totalOf(meals: ReportMeal[], read: (meal: ReportMeal) => number | null | undefined) {
  let total = 0
  for (const meal of meals) {
    const value = read(meal)
    if (value == null) return 'Chưa có đủ dữ liệu'
    total += value
  }
  return metric(total)
}

export function ReportData({ payload, names }: Readonly<{ payload: ReportPayload; names: ClassNames }>) {
  const { totals, projection } = payload
  const hasMeals = projection.meals.length > 0
  return <div className="report-stack">
    <div className="report-meta">
      <span className={`status ${payload.completenessStatus === 'COMPLETE' ? 'active' : 'suspended'}`}>{stateName(payload.completenessStatus)}</span>
      <span>{day(projection.scope.periodStart)} – {day(projection.scope.periodEnd)}</span>
      <span>{projection.scope.classIds.map(id => className(names, id)).join(', ')}</span>
    </div>
    {hasMeals && <dl className="report-metrics">
      <div><dt>Suất đã chốt</dt><dd>{metric(totals.settledPortions)}</dd></div>
      <div><dt>Suất đã nấu</dt><dd>{totalOf(projection.meals, meal => meal.serving?.cookedPortions)}</dd></div>
      <div><dt>Suất đã phục vụ theo bữa</dt><dd>{totalOf(projection.meals, served)}</dd></div>
      <div><dt>Tổng suất từng món (không dùng để đếm trẻ)</dt><dd>{metric(totals.servedDishPortions)}</dd></div>
      {(['kcal', 'proteinG', 'fatG', 'carbG'] as const).map(key => <div key={key}>
        <dt>{nutrientNames[key]}</dt><dd>{metric(totals[key].unknownUses > 0 ? null : totals[key].roundedTotalIfKnown)}</dd>
        {totals[key].unknownUses > 0 && <small>Thiếu {totals[key].unknownUses} lượt dùng</small>}
      </div>)}
    </dl>}
    {totals.missingSettlementMeals > 0 && <p>Thiếu chốt suất ở {totals.missingSettlementMeals} bữa.</p>}
    {totals.missingServingMeals > 0 && <p>Thiếu bản ghi phục vụ ở {totals.missingServingMeals} bữa.</p>}
    <ReportIssues issues={payload.issues} />
    {(hasMeals || !payload.issues.some(issue => issue.code === 'NO_APPLICABLE_MEALS')) && <MealProjection projection={projection} names={names} />}
  </div>
}

export function MealProjection({ projection, names, trace = false }: Readonly<{
  projection: ReportPreview; names: ClassNames; trace?: boolean
}>) {
  const [page, setPage] = useState(1)
  const size = 12
  const visiblePage = Math.min(page, Math.max(1, Math.ceil(projection.meals.length / size)))
  if (!projection.meals.length) return <p className="empty compact">Không có bữa ăn trong phạm vi đã chọn.</p>
  return <div className="report-stack">
    {projection.meals.slice((visiblePage - 1) * size, visiblePage * size).map(meal => <MealLine
      key={`${meal.mealDayId}-${meal.classId}`} meal={meal} names={names} trace={trace} />)}
    {projection.meals.length > size && <Pagination page={visiblePage} pageSize={size} total={projection.meals.length} onChange={setPage} />}
  </div>
}

function MealLine({ meal, names, trace }: Readonly<{
  meal: ReportMeal; names: ClassNames; trace: boolean
}>) {
  const [open, setOpen] = useState(false)
  return <details className="report-line" onToggle={event => setOpen(event.currentTarget.open)}>
    <summary>{day(meal.date)} · {mealName(meal.mealType)} · {className(names, meal.classId)}</summary>
    {open && <div className="report-stack">
      <p>Suất chốt hiện hành {metric(meal.latestSettlement?.count)} · Suất đã nấu {metric(meal.serving?.cookedPortions)} · Suất đã phục vụ {metric(served(meal))}</p>
      {meal.serving?.varianceReason?.trim() && <p>Lý do chênh lệch · {meal.serving.varianceReason}</p>}
      {meal.pinnedSettlement && <p>Bản chốt dùng khi phục vụ {meal.pinnedSettlement.version} · {meal.pinnedSettlement.count} suất</p>}
      <ReportIssues issues={meal.issues} />
      {!meal.serving && <p>Chưa có bản ghi phục vụ.</p>}
      {meal.serving && <>
        <p>Phục vụ phiên bản {meal.serving.version}</p>
        {trace && <details className="report-code-details"><summary>Mã phục vụ</summary><div className="report-code-list">
          <p className="report-id">Bản phục vụ · {meal.serving.servingId}</p>
          <p className="report-id">Phiên bản thực đơn · {meal.serving.menuVersionId}</p>
          <p className="report-id">Nhân sự phụ trách · {meal.serving.responsibleStaffId || 'Chưa có mã nhân sự'}</p>
        </div></details>}
      </>}
      {meal.serving?.dishes.map((dish, index) => <div key={dish.id} className="report-line">
        <strong>Món {index + 1} · Nấu {metric(dish.dishCookedPortions)} · Phục vụ {metric(dish.servedPortions)}</strong>
        {dish.substitutionReason && <p>Đổi món · {dish.substitutionReason}</p>}
        {trace && <details className="report-code-details"><summary>Mã phiên bản công thức</summary><p className="report-id">{dish.actualRecipeVersionId}</p></details>}
        <ReportIssues issues={dish.issues} />
        {dish.ingredientUses.map(use => <UseDetails key={use.id} use={use} trace={trace} />)}
      </div>)}
    </div>}
  </details>
}

function UseDetails({ use, trace }: Readonly<{
  use: IngredientUse; trace: boolean
}>) {
  return <div className="report-use">
    <p><strong>{metric(use.quantity)} {use.unit}</strong> · Nguồn {stateName(use.sourceStatus)} · Dinh dưỡng {stateName(use.nutritionStatus)}</p>
    {trace && <>
      <p><strong>Nguyên liệu · {use.ingredientName?.trim() || 'Chưa có tên trong bản ghi'}</strong></p>
      <details className="report-code-details"><summary>Mã đối chiếu</summary><div className="report-code-list">
        <p className="report-id">Mã nguyên liệu · {use.ingredientId}</p>
        <p className="report-id">Bản dinh dưỡng · {use.nutrientVersionId ?? 'Chưa có'}</p>
        {use.allocations.map(allocation => <div key={allocation.id}>
          <p className="report-id">Bản phiếu nguồn · {allocation.sourceEntryVersionId}</p>
          {allocation.source && <p className="report-id">Bản nhà cung cấp · {allocation.source.supplierRevisionId}</p>}
        </div>)}
      </div></details>
    </>}
    {use.missingQuantity != null && use.missingQuantity > 0 && <p>Thiếu {metric(use.missingQuantity)} {use.unit} · {use.missingReason ?? 'Chưa có lý do'}</p>}
    {use.allocations.map(allocation => <div key={allocation.id}>
      <span>{metric(allocation.quantity)} {allocation.unit} · {allocation.source?.supplierName ?? 'Chưa có thông tin nhà cung cấp'}</span>
      {allocation.source && <small> · {day(allocation.source.referenceDate)}{allocation.source.deliveryRef && ` · Phiếu ${allocation.source.deliveryRef}`}{allocation.source.lotRef && ` · Lô ${allocation.source.lotRef}`}</small>}
    </div>)}
    <ReportIssues issues={use.issues} />
  </div>
}

export function ReportComparison({ comparison }: Readonly<{ comparison: Comparison }>) {
  return <div className="report-stack">
    <h3>So sánh với bản đã duyệt</h3>
    {comparison.nutrientDeltas.length ? <div className="table-wrap"><ResponsiveTable><thead><tr><th>Chỉ số</th><th>Đã duyệt</th><th>Tính lại</th><th>Chênh lệch</th></tr></thead><tbody>
      {comparison.nutrientDeltas.map(row => <tr key={row.nutrient}><td>{nutrientNames[row.nutrient] ?? row.nutrient}</td><td>{metric(row.approved)}</td><td>{metric(row.recomputed)}</td><td>{row.delta > 0 ? '+' : ''}{metric(row.delta)}</td></tr>)}
    </tbody></ResponsiveTable></div> : <p>Không có chênh lệch dinh dưỡng được ghi nhận.</p>}
    <h3>Đầu vào thay đổi</h3>
    {!comparison.inputDifferences.length && <p>Không ghi nhận thay đổi đầu vào.</p>}
    {comparison.inputDifferences.map((row, index) => <details key={`${row.inputId}-${row.kind}-${index}`} className="report-line">
      <summary>{inputNames[row.kind] ?? 'Thay đổi dữ liệu đầu vào'}</summary><div className="report-stack">
        <p className="report-id">Mã đầu vào {row.inputId}</p>
        <p className="report-id">Đã duyệt · {row.approvedValue ?? 'Không có'}</p>
        <p className="report-id">Tính lại · {row.recomputedValue ?? 'Không có'}</p>
        {row.reason && <p>{row.reason}</p>}
      </div>
    </details>)}
  </div>
}
