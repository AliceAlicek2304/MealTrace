import { isAxiosError } from 'axios'
import { api, apiErrorMessage } from '../../lib/api'

export type ReportState = 'DRAFT' | 'REJECTED' | 'APPROVED'
export type ReportScope = { periodStart: string; periodEnd: string; classIds: string[]; mealTypes: string[] }
export type ReportSummary = ReportScope & { id: string; version: number; state: ReportState; reportCreatedAt: string }
export type ReportFilters = { periodStart: string; periodEnd: string; classId: string; state: string }
export type Issue = { code: string; detail: string; entityId?: string | null }
type Source = {
  version: number; supplierName: string; supplierRevisionId: string; supplierReference?: string | null
  referenceDate: string; deliveryRef?: string | null; lotRef?: string | null
}
type Allocation = { id: string; sourceEntryVersionId: string; quantity: number; unit: string; source: Source | null }
export type IngredientUse = {
  id: string; ingredientId: string; nutrientVersionId: string | null; quantity: number; unit: string; weightBasis: string
  allocations: Allocation[]; missingQuantity: number | null; missingReason: string | null
  sourceStatus: string; nutritionStatus: string; issues: Issue[]
}
type IngredientNamesPage = { items: { id: string; name: string }[]; total: number; pageSize: number }
type Dish = { id: string; plannedRecipeVersionId: string; actualRecipeVersionId: string; servedPortions: number; substitutionReason: string | null; ingredientUses: IngredientUse[]; issues: Issue[] }
type Settlement = { id: string; version: number; count: number }
export type ReportMeal = {
  mealDayId: string; date: string; mealType: string; classId: string; issues: Issue[]
  pinnedSettlement: Settlement | null; latestSettlement: Settlement | null; mealLevelServedPortions: number | null
  serving: { servingId: string; version: number; menuVersionId: string; responsibleStaffId: string; dishes: Dish[] } | null
}
export type ReportPreview = { state: string; nutritionStatus: string; scope: ReportScope; meals: ReportMeal[]; issues: Issue[] }
type NutrientSum = { knownSum: number; unknownUses: number; roundedTotalIfKnown: number | null }
export type ReportPayload = {
  algorithmVersion: string; completenessStatus: 'COMPLETE' | 'INCOMPLETE'; issues: Issue[]; projection: ReportPreview
  totals: { settledPortions: number | null; servedDishPortions: number | null; missingSettlementMeals: number; missingServingMeals: number; kcal: NutrientSum; proteinG: NutrientSum; fatG: NutrientSum; carbG: NutrientSum }
}
export type ReportDraft = { id: string; version: number; state: ReportState; inputsHash: string; payloadHash: string; payload: ReportPayload; createdAt: string }
export type ApprovedReport = {
  state: 'APPROVED'; approvedHash: string
  document: { reportId: string; version: number; inputsHash: string; approvedByUserId: string; approvedAt: string; roundingVersion: string; algorithmVersion: string; reason: string; payload: ReportPayload }
}
export type Comparison = {
  nutrientDeltas: { nutrient: string; approved: number; recomputed: number; delta: number }[]
  inputDifferences: { inputId: string; kind: string; approvedValue: string | null; recomputedValue: string | null; reason: string | null }[]
}
export type FrozenReport = {
  view: 'AS_APPROVED' | 'RECOMPUTED'; sourceHash: string; approvedHash: string | null
  at: string; reason: string | null; payload: ReportPayload; comparison: Comparison | null
  validAt: string | null; knownAt: string | null; referenceStatus: string | null
}
type VersionGuard = { expectedVersion: number; inputsHash: string }
export type RecomputeInput = { expectedVersion: number; approvedHash: string; validAt: string; knownAt: string; reason: string }
export type ScopeGrant = { id: string; userId: string; classId: string; fromDate: string; throughDate: string }

export const validReportId = (id: string) => /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(id)
const admin = (id: string) => `/admin/reports/${encodeURIComponent(id)}`
const scoped = (id: string) => `/reports/${encodeURIComponent(id)}`
const viewParams = (artifactId: string) => artifactId ? { view: 'recomputed', artifactId } : undefined
const detail = async <T>(path: string, signal?: AbortSignal) => (await api.get<T>(path, { signal })).data

export const monthlyReportApi = {
  async list(filters: ReportFilters, page: number, signal?: AbortSignal) {
    const params = { ...Object.fromEntries(Object.entries(filters).filter(([, value]) => value)), page, pageSize: 20 }
    return (await api.get<{ items: ReportSummary[]; total: number; page: number; pageSize: number }>('/admin/reports', { params, signal })).data
  },
  classes: (signal?: AbortSignal) => detail<{ id: string; name: string; schoolYear: string }[]>('/classes', signal),
  draft: (id: string, signal?: AbortSignal) => detail<ReportDraft>(admin(id), signal),
  version: (id: string, version: number, signal?: AbortSignal) => detail<ReportDraft>(`${admin(id)}/versions/${version}`, signal),
  preview: async (data: ReportScope) => (await api.post<ReportPreview>('/report-drafts/preview', data)).data,
  create: async (data: ReportScope, clientRequestId: string) => (await api.post<ReportDraft>('/admin/reports/drafts', { ...data, clientRequestId })).data,
  revise: async (id: string, data: VersionGuard) => (await api.post<ReportDraft>(`${admin(id)}/revisions`, data)).data,
  reject: async (id: string, data: VersionGuard & { reason: string }) => (await api.post<ReportDraft>(`${admin(id)}/reject`, data)).data,
  approve: async (id: string, data: VersionGuard & { reason: string }) => (await api.post<ApprovedReport>(`${admin(id)}/approve`, data)).data,
  approved: async (id: string, signal?: AbortSignal) =>
    (await api.get<ApprovedReport>(admin(id), { params: { view: 'as-approved' }, signal })).data,
  recompute: async (id: string, data: RecomputeInput) =>
    (await api.post<{ document: { artifactId: string } }>(`${admin(id)}/recomputations`, data)).data.document.artifactId,
  frozen: async (id: string, artifactId = '', signal?: AbortSignal) =>
    (await api.get<FrozenReport>(scoped(id), { params: viewParams(artifactId), signal })).data,
  trace: async (id: string, artifactId: string, signal?: AbortSignal) =>
    (await api.get<{ projection: ReportPreview }>(`${scoped(id)}/trace`, { params: viewParams(artifactId), signal })).data.projection,
  async ingredientNames(ids: readonly string[], signal?: AbortSignal): Promise<Record<string, string>> {
    const unresolved = new Set(ids)
    const names: Record<string, string> = {}
    if (!unresolved.size) return names

    const pageSize = 100
    const first = (await api.get<IngredientNamesPage>('/kitchen/ingredients', {
      params: { search: '', page: 1, pageSize }, signal,
    })).data
    const pageCount = Math.ceil(first.total / pageSize)
    const addNames = (items: IngredientNamesPage['items']) => {
      for (const item of items) {
        if (unresolved.delete(item.id)) names[item.id] = item.name
      }
    }
    addNames(first.items)

    const loadPages = async (pages: number[]): Promise<void> => {
      if (!unresolved.size || pages.length === 0) return
      const batch = pages.slice(0, 8)
      const results = await Promise.all(batch.map(page =>
        api.get<IngredientNamesPage>('/kitchen/ingredients', {
          params: { search: '', page, pageSize }, signal,
        })
      ))
      results.forEach(result => addNames(result.data.items))
      await loadPages(pages.slice(batch.length))
    }
    await loadPages(Array.from({ length: Math.max(pageCount - 1, 0) }, (_, index) => index + 2))
    return names
  },
  async download(id: string, format: 'csv' | 'pdf', artifactId: string) {
    const { data } = await api.get<Blob>(`${scoped(id)}/${format}`, { params: viewParams(artifactId), responseType: 'blob' })
    if (!data.type.startsWith(format === 'pdf' ? 'application/pdf' : 'text/csv') || data.size === 0) throw new Error('Invalid report download')
    const url = URL.createObjectURL(data)
    const link = document.createElement('a')
    link.href = url
    link.download = `mealtrace-${artifactId ? 'recomputed' : 'as-approved'}-${artifactId || id}.${format}`
    link.click()
    window.setTimeout(() => URL.revokeObjectURL(url), 1000)
  },
  grant: async (id: string, input: Omit<ScopeGrant, 'id'>) => (await api.post<ScopeGrant>(`${admin(id)}/inspector-scopes`, input)).data,
  revoke: async (id: string, scopeId: string) => { await api.delete(`${admin(id)}/inspector-scopes/${encodeURIComponent(scopeId)}`) },
}

export const reportErrorStatus = (error: unknown) => isAxiosError(error) ? error.response?.status : undefined
const conflictMessages: Record<string, string> = {
  UNCHANGED_INPUTS: 'Dữ liệu nguồn chưa thay đổi. Chưa tạo phiên bản mới.',
}
const incompleteMessages: Record<string, string> = {
  REPORT_SOURCE_INCOMPLETE: 'Báo cáo chưa đủ dữ liệu để phê duyệt. Kiểm tra các mục cảnh báo bên trên (chốt suất, bản ghi phục vụ thực tế hoặc phân bổ phiếu nguồn).',
  REPORT_NUTRITION_INCOMPLETE: 'Báo cáo thiếu dữ liệu dinh dưỡng. Kiểm tra phiên bản dinh dưỡng của nguyên liệu trong bản phục vụ trước khi phê duyệt.',
  HISTORICAL_INPUTS_INCOMPLETE: 'Thiếu dữ liệu lịch sử tại thời điểm tính lại. Bổ sung dữ liệu còn thiếu rồi thử lại.',
  HISTORICAL_NUTRIENT_PIN_MISSING: 'Bản phục vụ chưa lưu phiên bản dinh dưỡng đã dùng. Kiểm tra dữ liệu phiên bản của nguyên liệu trong bản phục vụ.',
  HISTORICAL_NUTRIENT_UNAVAILABLE: 'Ít nhất một nguyên liệu không có phiên bản dinh dưỡng áp dụng tại ngày bữa ăn và đã được ghi nhận trước mốc “Dữ liệu biết đến”. Kiểm tra lịch sử phiên bản, ngày hiệu lực và thời điểm ghi nhận.',
  HISTORICAL_MEAL_SCOPE_UNAVAILABLE: 'Không xác định được phạm vi bữa ăn tại thời điểm đã chọn. Kiểm tra lại ngày hiệu lực và dữ liệu lịch sử.',
  HISTORICAL_SETTLEMENT_STALE: 'Bản chốt suất đã thay đổi so với báo cáo đã duyệt. Tải lại báo cáo để đối chiếu trước khi tính lại.',
  HISTORICAL_SOURCE_UNAVAILABLE: 'Không tìm thấy phiên bản phiếu nguồn cần thiết tại mốc dữ liệu đã chọn. Kiểm tra lịch sử phiếu nguồn.',
  HISTORICAL_SOURCE_NOT_VALID_AT: 'Phiếu nguồn chưa có hiệu lực vào ngày bữa ăn. Kiểm tra ngày tham chiếu của phiếu nguồn.',
  HISTORICAL_SOURCE_LINEAGE_UNAVAILABLE: 'Thiếu mắt xích lịch sử của phiếu nguồn. Kiểm tra các phiên bản trước và sau của phiếu.',
  HISTORICAL_SUPPLIER_UNAVAILABLE: 'Không tìm thấy phiên bản nhà cung cấp liên quan tại mốc dữ liệu đã chọn. Kiểm tra lịch sử nhà cung cấp.',
  HISTORICAL_SUPPLIER_LINEAGE_UNAVAILABLE: 'Thiếu mắt xích lịch sử của nhà cung cấp. Kiểm tra các phiên bản trước và sau của nhà cung cấp.',
}

function reportErrorCode(error: unknown) {
  return isAxiosError(error) ? error.response?.data?.code as string | undefined : undefined
}

function reportErrorDetail(error: unknown) {
  if (!isAxiosError(error)) return undefined
  const detail = error.response?.data?.detail
  return typeof detail === 'string' && detail.trim() ? detail.trim() : undefined
}

function reportConflictMessage(code: string | undefined) {
  return conflictMessages[code ?? ''] ?? 'Dữ liệu, phiên bản hoặc trạng thái đã thay đổi. Hãy đọc lại báo cáo trước khi thử lại.'
}

function reportIncompleteMessage(code: string | undefined, detail?: string) {
  const base = code && incompleteMessages[code]
    ? incompleteMessages[code]
    : code
      ? `Thiếu dữ liệu lịch sử (mã ${code}). Kiểm tra dữ liệu nguồn và phiên bản có hiệu lực tại các mốc đã chọn.`
      : 'Thiếu dữ liệu cần thiết cho thao tác này. Kiểm tra các mục chưa đầy đủ.'
  return detail ? `${base} (${detail})` : base
}

function reportBadRequestMessage(code: string | undefined) {
  if (code === 'INSPECTOR_GRANT_INACTIVE') return 'Tài khoản thanh tra chưa có quyền hoặc quyền đã hết hạn.'
  return 'Kiểm tra bộ lọc, phạm vi hoặc thông tin đã nhập.'
}

export function reportError(error: unknown, notFound = 'Không tìm thấy báo cáo hoặc phiên bản được yêu cầu.'): string {
  if (!isAxiosError(error)) return apiErrorMessage(error)
  const status = error.response?.status
  const code = reportErrorCode(error)
  if (status === 404) return notFound
  if (status === 409) return reportConflictMessage(code)
  if (status === 422) return reportIncompleteMessage(code, reportErrorDetail(error))
  if (status === 400) return reportBadRequestMessage(code)
  return apiErrorMessage(error)
}
