import { api } from '../../lib/api'

export type PublishedMenu = { version: number; dishes: string[] }
type Preparation = { isPreparationLocked: boolean; pendingAmendmentCount: number }

export type KitchenClass = { classId: string; className: string; originalCount: number; appliedCount: number; diff: number; kitchenAdjustment: number; version: number }
export type KitchenSummary = Preparation & { mealDayId: string; date: string; sessionType: string; originalPortions: number; appliedPortions: number; diff: number; isAcknowledged: boolean; lastAcknowledgedAt: string | null; classes: KitchenClass[] }
export type KitchenDiff = Preparation & { mealDayId: string; date: string; publishedMenu: PublishedMenu | null; originalTotal: number; appliedTotal: number; totalDiff: number; snapshotToken: string; isAcknowledged: boolean; classDiffs: (Omit<KitchenClass, 'version'> & { currentVersion: number; isPreparationLocked: boolean; hasServing: boolean; hasCompleteRoster: boolean; addedStudents: {studentId: string; studentName: string}[]; removedStudents: {studentId: string; studentName: string}[] })[] }

export async function lockPreparation(id: string, snapshotToken: string, classId: string | null, confirmClosePendingAmendments: boolean) {
  const response = await api.post<{ expiredAmendmentCount: number }>(`/kitchen/settlements/${id}/preparation-lock`,
    { snapshotToken, classId, confirmClosePendingAmendments })
  return response.data
}
export type KitchenAcknowledgement = { id: string; acknowledgedAt: string; acknowledgedByName: string; portionsCount: number; note: string | null; snapshotToken: string | null }

export async function searchKitchenSettlements(date: string, page: number) {
  return (await api.get<{ items: KitchenSummary[]; total: number }>('/kitchen/settlements/search', { params: { date: date || undefined, page, pageSize: 20 } })).data
}
export async function kitchenDiff(id: string) { return (await api.get<KitchenDiff>(`/kitchen/settlements/${id}/diff`)).data }
export async function kitchenHistory(id: string) { return (await api.get<KitchenAcknowledgement[]>(`/kitchen/settlements/${id}/acknowledgements`)).data }
export function acknowledgeKitchen(id: string, snapshotToken: string, note: string) {
  return api.post(`/kitchen/settlements/${id}/acknowledge`, { snapshotToken, note: note.trim() || null })
}
