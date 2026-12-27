import { api } from '../../lib/api'
import type { KitchenDiff } from './kitchenApi'

export const reviewAgain = 'Dữ liệu đã thay đổi hoặc chưa thể kiểm tra đủ phiếu. Hãy đối chiếu lại phạm vi chế biến.'

export function reviewKey(data: KitchenDiff, classId: string | null) {
  const rooms = data.classDiffs.filter(r => classId === null || r.classId === classId)
    .sort((a, b) => a.classId.localeCompare(b.classId))
    .map(r => [r.classId, r.className, r.currentVersion, r.appliedCount, !!r.isPreparationLocked, !!r.hasServing])
  return JSON.stringify([data.mealDayId, data.date, data.snapshotToken, data.isAcknowledged, !!data.isPreparationLocked,
    data.pendingAmendmentCount, data.publishedMenu?.version, classId, rooms])
}

type AmendmentPage = {
  classId: string; page: number; pageSize: number; total: number; items: { id: string; status: string }[]
}

async function pendingInClass(dayId: string, classId: string) {
  const ids = new Set<string>()
  const pending: string[] = []
  let total: number | undefined
  for (let page = 1; ; page++) {
    const { data } = await api.get<AmendmentPage>(`/meal-days/${dayId}/amendments`, { params: { classId, page } })
    total ??= data.total
    if (data.classId !== classId || data.page !== page || data.total !== total || !Number.isSafeInteger(total) ||
      total < 0 || data.pageSize !== 25 || data.items.length !== Math.min(25, total - ids.size)) throw new Error(reviewAgain)
    for (const row of data.items) {
      if (!row.id || !row.status || ids.has(row.id)) throw new Error(reviewAgain)
      ids.add(row.id)
      if (row.status === 'PENDING') pending.push(classId + '/' + row.id)
    }
    if (ids.size === total) return pending
  }
}

// Only fetch amendment pages for a pending conflict. Limit concurrent class reads.
export async function pendingKey(dayId: string, data: KitchenDiff, classId: string | null, expected: number) {
  if (!Number.isSafeInteger(expected) || expected < 1 ||
      (classId === null ? expected !== data.pendingAmendmentCount : expected > data.pendingAmendmentCount)) throw new Error(reviewAgain)
  const rooms = classId === null ? data.classDiffs.map(r => r.classId) : [classId]
  const ids: string[] = []
  for (let offset = 0; offset < rooms.length; offset += 3) {
    const batch = await Promise.all(rooms.slice(offset, offset + 3).map(id => pendingInClass(dayId, id)))
    ids.push(...batch.flat())
  }
  if (ids.length !== expected) throw new Error(reviewAgain)
  ids.sort((a, b) => a.localeCompare(b))
  return { key: JSON.stringify(ids), values: ids.map(pair => pair.slice(pair.indexOf('/') + 1)) }
}
