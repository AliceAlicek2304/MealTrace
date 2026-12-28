import { api } from '../../lib/api'

export type PublishedMenu = { version: number; dishes: string[] }
type Preparation = { isPreparationLocked: boolean; pendingAmendmentCount: number }

export type KitchenClass = { classId: string; className: string; originalCount: number; appliedCount: number; diff: number; kitchenAdjustment: number; version: number }
export type KitchenSummary = Preparation & { mealDayId: string; date: string; sessionType: string; originalPortions: number; appliedPortions: number; diff: number; isAcknowledged: boolean; lastAcknowledgedAt: string | null; classes: KitchenClass[] }
export type KitchenDiff = Preparation & { mealDayId: string; date: string; publishedMenu: PublishedMenu | null; originalTotal: number; appliedTotal: number; totalDiff: number; snapshotToken: string; isAcknowledged: boolean; classDiffs: (Omit<KitchenClass, 'version'> & { currentVersion: number; isPreparationLocked: boolean; hasServing: boolean; hasCompleteRoster: boolean; addedStudents: {studentId: string; studentName: string}[]; removedStudents: {studentId: string; studentName: string}[] })[] }

export async function lockPreparation(id: string, snapshotToken: string, classId: string | null, expectedPendingAmendmentIds?: string[]) {
  const response = await api.post<{ expiredAmendmentCount: number }>(`/kitchen/settlements/${id}/preparation-lock`,
    { snapshotToken, classId, confirmClosePendingAmendments: !!expectedPendingAmendmentIds, ...(expectedPendingAmendmentIds && { expectedPendingAmendmentIds }) })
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

export type CookingPreparation = {
  menuVersionId: string
  revision: number
  recordedAt: string
  staffName: string
  recipeNames: Record<string, string>
  ingredientNames: Record<string, string>
  sourceLabels: Record<string, string>
  dishes: {
    plannedRecipeVersionId: string
    actualRecipeVersionId: string
    substitutionReason?: string
    ingredients: {
      ingredientId: string
      quantity: number
      unit: string
      weightBasis: string
      allocations: { sourceEntryVersionId: string; quantity: number; unit: string }[]
      sourceGap?: { missingQuantity: number; unit: string; reason: string }
    }[]
  }[]
}

export async function cookingPreparation(mealDayId: string, classId: string) {
  const response = await api.get<CookingPreparation>('/kitchen/servings/preparation', {
    params: { mealDayId, classId },
    validateStatus: status => status === 200 || status === 404,
  })
  return response.status === 404 ? null : response.data
}

type ServingCounts = {
  cookedPortions: number | null
  mealServedPortions: number | null
  varianceReason: string | null
}

export async function servingCounts(mealDayId: string, classId: string, signal: AbortSignal) {
  const { data } = await api.get<{ id: string }>('/kitchen/servings/lookup', {
    params: { mealDayId, classId }, signal,
  })
  return (await api.get<ServingCounts>(`/kitchen/servings/${data.id}`, { signal })).data
}
