import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { QueryState } from '../../components/QueryState'
import { apiErrorMessage } from '../../lib/api'
import { schoolDateTime } from '../../lib/schoolTime'
import { operationsApi } from './operationsApi'
import { cookingPreparation, servingCounts, type KitchenDiff } from './kitchenApi'

function ServingSummary({ mealDayId, room }: Readonly<{
  mealDayId: string
  room: KitchenDiff['classDiffs'][number]
}>) {
  const counts = useQuery({
    queryKey: ['serving-counts', mealDayId, room.classId],
    queryFn: ({ signal }) => servingCounts(mealDayId, room.classId, signal),
    retry: false,
  })
  const serving = counts.data
  return <QueryState loading={counts.isPending} loadingMessage="Đang tải số suất…"
    error={counts.isError} errorMessage={apiErrorMessage(counts.error)} onRetry={() => void counts.refetch()}>
    {serving && <article className="entry">
      <strong>Chốt {room.appliedCount} · Nấu {serving.cookedPortions ?? '—'} · Thực phục vụ {serving.mealServedPortions ?? '—'} suất</strong>
      {serving.varianceReason && <p>Lý do chênh lệch · {serving.varianceReason}</p>}
    </article>}
  </QueryState>
}

// The preparation endpoint only resolves the actual recipe. Match planned names
// by the saved menu version, including when a newer menu has since been published.
async function plannedNames(mealDayId: string, date: string, versionId: string, signal: AbortSignal): Promise<Record<string, string>> {
  const result = await operationsApi.menus({ from: date, to: date }, 1, signal)
  const menu = result.items.find(row => row.mealDayId === mealDayId)
  if (!menu) return {}
  const version = menu.latest.versionId === versionId ? menu.latest :
    (await operationsApi.menuHistory(menu.id, signal)).items.find(row => row.versionId === versionId)
  return Object.fromEntries(version?.dishes.map(dish => [dish.recipeVersionId, dish.recipeName]) ?? [])
}

export function CookingSources({ mealDayId, date, rooms }: Readonly<{
  mealDayId: string
  date: string
  rooms: KitchenDiff['classDiffs']
}>) {
  const [selected, setSelected] = useState('')
  const room = rooms.find(item => item.classId === selected)
  const classId = room?.classId ?? ''
  const query = useQuery({
    queryKey: ['cooking-sources', mealDayId, classId],
    queryFn: () => cookingPreparation(mealDayId, classId),
    enabled: !!classId,
  })
  const record = query.data
  const versionId = record?.menuVersionId ?? ''
  const planned = useQuery({
    queryKey: ['cooking-planned', mealDayId, date, versionId],
    enabled: !!versionId && record?.dishes.some(dish => dish.plannedRecipeVersionId !== dish.actualRecipeVersionId),
    queryFn: ({ signal }) => plannedNames(mealDayId, date, versionId, signal),
    retry: false,
  })
  return <section className="entry workflow-form">
    <label className="field">
      <span>Nguồn nguyên liệu khi chế biến</span>
      <select value={classId} onChange={event => setSelected(event.target.value)}>
        <option value="">Chọn lớp để xem suất và nguồn</option>
        {rooms.map(room => <option key={room.classId} value={room.classId}>{room.className}</option>)}
      </select>
    </label>
    {classId && <>
      {room?.hasServing && <ServingSummary mealDayId={mealDayId} room={room} />}
      <button type="button" className="button secondary" disabled={query.isFetching}
        onClick={() => void query.refetch()}>Tải lại nguồn</button>
      <QueryState loadingMessage="Đang tải nguồn…" loading={query.isPending} error={query.isError}
        errorMessage={apiErrorMessage(query.error)} onRetry={() => void query.refetch()}>
        {record === null && <p>Bếp chưa lưu bản chế biến cho lớp này.</p>}
        {record && <>
          <p>Bản chế biến {record.revision} · {record.staffName} · {schoolDateTime(record.recordedAt)}</p>
          {record.dishes.map(dish => <article className="entry" key={dish.plannedRecipeVersionId}>
            <strong>{record.recipeNames[dish.actualRecipeVersionId] || 'Món thực tế'}</strong>
            {dish.actualRecipeVersionId !== dish.plannedRecipeVersionId &&
              <p>Món dự kiến · {record.recipeNames[dish.plannedRecipeVersionId] || planned.data?.[dish.plannedRecipeVersionId] ||
                (planned.isFetching ? 'Đang tải…' : 'Chưa có tên món trong bản thực đơn này')}</p>}
            {dish.substitutionReason && <p>Lý do đổi món · {dish.substitutionReason}</p>}
            {dish.ingredients.map(item => <div key={item.ingredientId}>
              <p>{record.ingredientNames[item.ingredientId] || 'Nguyên liệu'} · {item.quantity} {item.unit} · {item.weightBasis === 'edible' ? 'Phần ăn được' : 'Trước sơ chế'}</p>
              <ul>
                {item.allocations.map(line => <li key={line.sourceEntryVersionId}>
                  {line.quantity} {line.unit} · {record.sourceLabels[line.sourceEntryVersionId] || 'Chưa có tên phiếu'}
                </li>)}
                {item.sourceGap && <li>Thiếu nguồn {item.sourceGap.missingQuantity} {item.sourceGap.unit} · {item.sourceGap.reason}</li>}
              </ul>
            </div>)}
          </article>)}
        </>}
      </QueryState>
    </>}
  </section>
}
