import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { QueryState } from '../../components/QueryState'
import { apiErrorMessage } from '../../lib/api'
import { schoolDateTime } from '../../lib/schoolTime'
import { cookingPreparation, type KitchenDiff } from './kitchenApi'

export function CookingSources({ mealDayId, rooms }: Readonly<{
  mealDayId: string
  rooms: KitchenDiff['classDiffs']
}>) {
  const [selected, setSelected] = useState('')
  const classId = rooms.some(room => room.classId === selected) ? selected : ''
  const query = useQuery({
    queryKey: ['cooking-sources', mealDayId, classId],
    queryFn: () => cookingPreparation(mealDayId, classId),
    enabled: !!classId,
  })
  const record = query.data
  return <section className="entry">
    <label className="field">Nguồn nguyên liệu khi chế biến
      <select value={classId} onChange={event => setSelected(event.target.value)}>
        <option value="">Chọn lớp để xem nguồn</option>
        {rooms.map(room => <option key={room.classId} value={room.classId}>{room.className}</option>)}
      </select>
    </label>
    {classId && <>
      <button type="button" className="button secondary" disabled={query.isFetching}
        onClick={() => void query.refetch()}>Tải lại nguồn</button>
      <QueryState loadingMessage="Đang tải nguồn…" loading={query.isPending} error={query.isError}
        errorMessage={apiErrorMessage(query.error)} onRetry={() => void query.refetch()}>
        {record === null && <p>Bếp chưa lưu bản chế biến cho lớp này.</p>}
        {record && <>
          <p>Bản chế biến {record.revision} · {record.staffName} · {schoolDateTime(record.recordedAt)}</p>
          {record.dishes.map(dish => <article className="entry" key={dish.plannedRecipeVersionId}>
            <strong>{record.recipeNames[dish.actualRecipeVersionId] || 'Món thực tế'}</strong>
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
