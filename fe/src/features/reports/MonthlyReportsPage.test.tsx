// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { AxiosError } from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { canOpenPage, pageFromHash } from '../../lib/navigation'
import { MonthlyReportsPage } from './MonthlyReportsPage'
import { MealProjection, ReportData } from './ReportData'
import { reportError, type ReportDraft, type ReportPayload, type ReportPreview, type ReportScope } from './monthlyReportApi'

const id = '00000000-0000-0000-0000-000000000111'
const room = '00000000-0000-0000-0000-000000000222'
const artifact = '00000000-0000-0000-0000-000000000333'
const classes = [{ id: room, name: 'Demo A', schoolYear: '2026-2027' }]
const scope: ReportScope = { periodStart: '2026-11-01', periodEnd: '2026-11-30', classIds: [room], mealTypes: ['Lunch'] }
const summary = { ...scope, id, version: 1, state: 'DRAFT', reportCreatedAt: '2026-12-01T10:00:00Z' }
const sum = (total: number | null, unknownUses = 0) => ({ knownSum: total ?? 40, roundedTotalIfKnown: total, unknownUses })
const payload: ReportPayload = {
  algorithmVersion: 'actual-use-v2-monthly', completenessStatus: 'INCOMPLETE',
  issues: [{ code: 'NO_APPLICABLE_MEALS', detail: 'No meals' }],
  projection: { scope, issues: [], meals: [], state: 'DRAFT', nutritionStatus: 'UNCALCULATED' },
  totals: { settledPortions: 0, servedDishPortions: 0, missingServingMeals: 0, missingSettlementMeals: 0,
    kcal: sum(null, 1), proteinG: sum(null), fatG: sum(null), carbG: sum(null) },
}
const traceProjection: ReportPreview = {
  ...payload.projection,
  meals: [{ mealDayId: 'meal-day', date: '2026-11-19', mealType: 'Lunch', classId: room,
    issues: [], pinnedSettlement: null, latestSettlement: null, mealLevelServedPortions: 12,
    serving: { servingId: 'serving-id', version: 2, menuVersionId: 'menu-version', responsibleStaffId: 'staff-user-id', dishes: [] } }],
}
const readDraft = (version: number): ReportDraft => ({
  id, version, state: 'DRAFT', inputsHash: `hash-${version}`, payloadHash: 'payload',
  createdAt: summary.reportCreatedAt, payload,
})
const page = (items = [summary], total = items.length) => ({ items, total, page: 1, pageSize: 20 })

function mount(isAdmin = true) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(<QueryClientProvider client={client}><MonthlyReportsPage isAdmin={isAdmin} /></QueryClientProvider>)
  return client
}

function failure(status: number, code: string) {
  const error = new AxiosError(code)
  error.response = { status, data: { code } } as NonNullable<AxiosError['response']>
  return error
}
const adminDetail = `/admin/reports/${id}`
const readDetail = `/reports/${id}`

beforeEach(() => {
  window.history.replaceState(null, '', '#/reports')
  Object.defineProperties(HTMLDialogElement.prototype, {
    showModal: { configurable: true, value(this: HTMLDialogElement) { this.open = true } },
    close: { configurable: true, value(this: HTMLDialogElement) { this.open = false } },
  })
})
afterEach(() => { cleanup(); vi.restoreAllMocks() })

describe('WF-06 report helpers', () => {
  it.each([0, 19, 21])('keeps meal servings %i separate from dish totals', async count => {
    const base = traceProjection.meals[0]
    const meal = { ...base, latestSettlement: { id, count: 20, version: 2 }, mealLevelServedPortions: count,
      serving: { ...base.serving!, cookedPortions: 20, mealServedPortions: count, varianceReason: 'Thay đổi sĩ số' } }
    const data = { ...payload, projection: { ...traceProjection, meals: [meal] },
      totals: { ...payload.totals, settledPortions: 20, servedDishPortions: 2 * count } }
    render(<ReportData payload={data} names={new Map([[room, 'Demo A']])} />)
    expect(screen.getByText('Suất đã phục vụ theo bữa').nextElementSibling?.textContent).toBe(String(count))
    expect(screen.getByText('Suất đã nấu').nextElementSibling?.textContent).toBe('20')
    fireEvent.click(document.querySelector('summary')!)
    expect(await screen.findByText('Suất chốt hiện hành 20 · Suất đã nấu 20 · Suất đã phục vụ ' + count)).toBeTruthy()
    expect(screen.getByText(/Thay đổi sĩ số/)).toBeTruthy()
  })

  it('totals three classes in the same session including a recorded zero', () => {
    const base = traceProjection.meals[0]
    const meals = [19, 0, 21].map((count, index) => ({
      ...base, classId: String(index), mealLevelServedPortions: count,
      serving: { ...base.serving!, cookedPortions: 20, mealServedPortions: count },
    }))
    render(<ReportData payload={{ ...payload, projection: { ...traceProjection, meals } }} names={new Map()} />)
    expect(screen.getByText('Suất đã nấu').nextElementSibling?.textContent).toBe('60')
    expect(screen.getByText('Suất đã phục vụ theo bữa').nextElementSibling?.textContent).toBe('40')
  })

  it('does not total partial historical data as zero or sum dishes', () => {
    const base = traceProjection.meals[0]
    const meals = [{ ...base, mealLevelServedPortions: null, mealLevelServedPortionsStatus: 'UNAVAILABLE' },
      { ...base, mealDayId: 'other', serving: { ...base.serving!, cookedPortions: 20, mealServedPortions: 19 } }]
    render(<ReportData payload={{ ...payload, projection: { ...traceProjection, meals } }} names={new Map()} />)
    for (const label of ['Suất đã nấu', 'Suất đã phục vụ theo bữa']) {
      expect(screen.getByText(label).nextElementSibling?.textContent).toBe('Chưa có đủ dữ liệu')
    }
  })

  it('shows the responsible staff identifier in the detailed trace', async () => {
    render(<MealProjection projection={traceProjection} names={new Map([[room, 'Demo A']])} trace />)
    fireEvent.click(screen.getByText(/19\/11\/2026/))
    expect(await screen.findByText('Nhân sự phụ trách · staff-user-id')).toBeTruthy()
    expect(screen.getByText('Bản phục vụ · serving-id')).toBeTruthy()
  })

  it.each([
    ['REPORT_SOURCE_INCOMPLETE', 'Báo cáo chưa đủ dữ liệu để phê duyệt. Kiểm tra các mục cảnh báo bên trên (chốt suất, bản ghi phục vụ thực tế hoặc phân bổ phiếu nguồn).'],
    ['REPORT_NUTRITION_INCOMPLETE', 'Báo cáo thiếu dữ liệu dinh dưỡng. Kiểm tra phiên bản dinh dưỡng của nguyên liệu trong bản phục vụ trước khi phê duyệt.'],
    ['HISTORICAL_INPUTS_INCOMPLETE', 'Thiếu dữ liệu lịch sử tại thời điểm tính lại. Bổ sung dữ liệu còn thiếu rồi thử lại.'],
    ['HISTORICAL_MEAL_SCOPE_UNAVAILABLE', 'Không xác định được phạm vi bữa ăn tại thời điểm đã chọn. Kiểm tra lại ngày hiệu lực và dữ liệu lịch sử.'],
    ['HISTORICAL_SETTLEMENT_STALE', 'Bản chốt suất đã thay đổi so với báo cáo đã duyệt. Tải lại báo cáo để đối chiếu trước khi tính lại.'],
  ])('explains historical recompute error %s', (code, message) => {
    expect(reportError(failure(422, code))).toBe(message)
  })

  it('does not expose raw server detail in 422 incomplete error messages', () => {
    const rawDetail = 'Internal SQL detail: missing settlement row 19/11/2026 [entity=meal_day_42]'
    const mappedError = failure(422, 'REPORT_SOURCE_INCOMPLETE')
    mappedError.response!.data = { code: 'REPORT_SOURCE_INCOMPLETE', detail: rawDetail }
    const mappedResult = reportError(mappedError)
    expect(mappedResult).toBe(
      'Báo cáo chưa đủ dữ liệu để phê duyệt. Kiểm tra các mục cảnh báo bên trên (chốt suất, bản ghi phục vụ thực tế hoặc phân bổ phiếu nguồn).',
    )
    expect(mappedResult).not.toContain(rawDetail)

    const unmappedError = failure(422, 'UNKNOWN_HISTORICAL_CODE')
    unmappedError.response!.data = { code: 'UNKNOWN_HISTORICAL_CODE', detail: rawDetail }
    const unmappedResult = reportError(unmappedError)
    expect(unmappedResult).toBe(
      'Thiếu dữ liệu lịch sử (mã UNKNOWN_HISTORICAL_CODE). Kiểm tra dữ liệu nguồn và phiên bản có hiệu lực tại các mốc đã chọn.',
    )
    expect(unmappedResult).not.toContain(rawDetail)
  })
})

describe('WF-06', () => {
  it('pages without empty filters, applies a filter, and reopens a persisted draft with missing values', async () => {
    const getter = vi.spyOn(api, 'get').mockImplementation(async path => {
      if (path === '/classes') return { data: classes }
      if (path === '/admin/reports') return { data: page([summary], 21) }
      if (path === adminDetail) return { data: readDraft(1) }
      throw new Error(path)
    })
    mount()
    await screen.findByRole('button', { name: 'Xem báo cáo' })
    expect(getter).toHaveBeenCalledWith('/admin/reports', expect.objectContaining({ params: { page: 1, pageSize: 20 } }))
    fireEvent.click(screen.getByRole('button', { name: /sau/i }))
    await waitFor(() => expect(getter).toHaveBeenCalledWith('/admin/reports', expect.objectContaining({ params: { page: 2, pageSize: 20 } })))
    fireEvent.change(screen.getByLabelText('Trạng thái'), { target: { value: 'DRAFT' } })
    fireEvent.click(screen.getByRole('button', { name: 'Áp dụng bộ lọc' }))
    await waitFor(() => expect(getter).toHaveBeenCalledWith('/admin/reports', expect.objectContaining({ params: { page: 1, pageSize: 20, state: 'DRAFT' } })))
    fireEvent.click(await screen.findByRole('button', { name: 'Xem báo cáo' }))
    await screen.findByRole('heading', { name: 'Bản nháp · Phiên bản 1' })
    expect(screen.getByText('Thiếu dữ liệu')).toBeTruthy()
    expect(screen.getByText('Không có bữa ăn phù hợp trong kỳ và lớp đã chọn.')).toBeTruthy()
    expect(screen.queryByText('Suất đã chốt')).toBeNull()
    expect(screen.queryByText('0')).toBeNull()
    expect(window.location.hash).toContain(`reportId=${id}`)
  })

  it('previews a scope and retries creation with the same clientRequestId after a lost response', async () => {
    vi.spyOn(api, 'get').mockImplementation(async path => ({ data: path === '/classes' ? classes : path === adminDetail ? readDraft(1) : page([]) }))
    let calls = 0
    const post = vi.spyOn(api, 'post').mockImplementation(async path => {
      if (path === '/report-drafts/preview') return { data: payload.projection }
      if (++calls === 1) throw new AxiosError('network unavailable')
      return { data: readDraft(1) }
    })
    mount()
    fireEvent.click(screen.getByRole('button', { name: 'Tạo bản nháp' }))
    const dialog = within(screen.getByRole('dialog'))
    fireEvent.click(await dialog.findByRole('checkbox', { name: /Demo A/ }))
    fireEvent.change(dialog.getByLabelText('Từ ngày'), { target: { value: '01/11/2026' } })
    fireEvent.change(dialog.getByLabelText('Đến ngày'), { target: { value: '30/11/2026' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Xem trước' }))
    await dialog.findByText(/Xem trước · 0 bữa/)
    expect(post).toHaveBeenCalledWith('/report-drafts/preview', scope)
    fireEvent.click(dialog.getByRole('button', { name: 'Tạo bản nháp' }))
    await dialog.findByText(/không kết nối được máy chủ/i)
    fireEvent.click(dialog.getByRole('button', { name: 'Tạo bản nháp' }))
    await screen.findByRole('heading', { name: 'Bản nháp · Phiên bản 1' })
    const create = post.mock.calls.filter(([path]) => path === '/admin/reports/drafts')
    expect(create).toHaveLength(2)
    expect(create[0][1]).toEqual({ ...scope, clientRequestId: expect.any(String) })
    expect(create[1][1]).toEqual(create[0][1])
  })

  it('reloads version and hash on 409 and preserves the draft on 422', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}`)
    let version = 1
    const get = vi.spyOn(api, 'get').mockImplementation(async path => ({ data: path === '/classes' ? classes : readDraft(version) }))
    const post = vi.spyOn(api, 'post').mockImplementation(async () => {
      if (version === 1) { version++; throw failure(409, 'EXPECTED_VERSION_CONFLICT') }
      throw failure(422, 'REPORT_SOURCE_INCOMPLETE')
    })
    mount()
    fireEvent.click(await screen.findByRole('button', { name: 'Phê duyệt' }))
    const dialog = within(screen.getByRole('dialog'))
    fireEvent.change(dialog.getByLabelText('Lý do'), { target: { value: 'Đã đối chiếu' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Phê duyệt' }))
    await dialog.findByText(/đã thay đổi/)
    await dialog.findByText('Thao tác trên phiên bản 2.')
    expect(post).toHaveBeenNthCalledWith(1, `${adminDetail}/approve`, { expectedVersion: 1, inputsHash: 'hash-1', reason: 'Đã đối chiếu' })
    fireEvent.click(dialog.getByRole('button', { name: 'Phê duyệt' }))
    await dialog.findByText(/Báo cáo chưa đủ dữ liệu để phê duyệt/)
    expect(post).toHaveBeenNthCalledWith(2, `${adminDetail}/approve`, { expectedVersion: 2, inputsHash: 'hash-2', reason: 'Đã đối chiếu' })
    expect(get.mock.calls.filter(([path]) => path === adminDetail).length).toBeGreaterThanOrEqual(2)
    expect(screen.getByRole('heading', { name: 'Bản nháp · Phiên bản 2' })).toBeTruthy()
  })

  it('opens scoped Inspector views from a share link and keeps approved and recomputed results distinct', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}&artifactId=${artifact}`)
    expect(pageFromHash()).toBe('reports')
    expect(canOpenPage('reports', [], '2099-12-31')).toBe(true)
    expect(canOpenPage('reports', [], '2000-01-01')).toBe(false)
    expect(canOpenPage('reports', ['KITCHEN_STAFF'], '2099-12-31')).toBe(false)
    const get = vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === `${readDetail}/trace`) return { data: { projection: payload.projection } }
      if (path !== readDetail) throw new Error(path)
      const recomputed = (config?.params as { view?: string } | undefined)?.view === 'recomputed'
      return { data: { view: recomputed ? 'RECOMPUTED' : 'AS_APPROVED', payload, at: summary.reportCreatedAt,
        comparison: recomputed ? { nutrientDeltas: [{ nutrient: 'kcal', approved: 200, recomputed: 300, delta: 100 }], inputDifferences: [] } : null } }
    })
    mount(false)
    await screen.findByRole('heading', { name: /Bản đã duyệt/ })
    expect(await screen.findByRole('heading', { name: /So sánh với bản đã duyệt/ })).toBeTruthy()
    expect(screen.getByText('+100')).toBeTruthy()
    expect(get.mock.calls.every(([path]) => !path.startsWith('/admin'))).toBe(true)
    expect(get).toHaveBeenCalledWith(readDetail, expect.objectContaining({ params: { view: 'recomputed', artifactId: artifact } }))
    fireEvent.click(screen.getAllByRole('button', { name: 'Truy nguồn' })[1])
    await within(screen.getByRole('dialog')).findByText('Không có bữa ăn trong phạm vi đã chọn.')
    expect(get).toHaveBeenCalledWith(`${readDetail}/trace`, expect.objectContaining({ params: { view: 'recomputed', artifactId: artifact } }))
  })

  it('shows each frozen ingredient name to Inspectors without requesting kitchen or admin data', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}&artifactId=${artifact}`)
    const get = vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      const recalculated = (config?.params as { view?: string } | undefined)?.view === 'recomputed'
      if (path === readDetail) return { data: {
        view: recalculated ? 'RECOMPUTED' : 'AS_APPROVED', payload, at: summary.reportCreatedAt,
        comparison: recalculated ? { nutrientDeltas: [], inputDifferences: [] } : null,
      } }
      if (path !== `${readDetail}/trace`) throw failure(403, 'FORBIDDEN')
      const meal = traceProjection.meals[0]
      const names = [recalculated ? 'Gạo tính lại' : 'Gạo đã duyệt', 'Gạo đợt hai', null, '  ', undefined]
      const ingredientUses = names.map((ingredientName, index) => ({
        id: `use-${index}`, ingredientId: 'same-id', ingredientName, quantity: 200, unit: 'g',
        sourceStatus: 'COMPLETE', nutritionStatus: 'COMPLETE', allocations: [], issues: [],
      }))
      const dishes = [{ id: 'dish', servedPortions: 12, issues: [], ingredientUses }]
      return { data: { projection: { ...traceProjection, meals: [{ ...meal, serving: { ...meal.serving, dishes } }] } } }
    })
    mount(false)
    const buttons = await screen.findAllByRole('button', { name: 'Truy nguồn' })
    for (const [index, name] of ['Gạo đã duyệt', 'Gạo tính lại'].entries()) {
      fireEvent.click(buttons[index])
      const dialog = within(await screen.findByRole('dialog'))
      fireEvent.click(await dialog.findByText(/19\/11\/2026/))
      expect(await dialog.findByText(`Nguyên liệu · ${name}`)).toBeTruthy()
      expect(dialog.getByText('Nguyên liệu · Gạo đợt hai')).toBeTruthy()
      expect(dialog.getAllByText('Nguyên liệu · Chưa có tên trong bản ghi')).toHaveLength(3)
      expect(get).toHaveBeenCalledWith(`${readDetail}/trace`, expect.objectContaining({
        params: index === 0 ? undefined : { view: 'recomputed', artifactId: artifact },
      }))
      fireEvent.click(dialog.getByRole('button', { name: 'Đóng cửa sổ' }))
    }
    expect(get.mock.calls.every(([path]) => path === readDetail || path === `${readDetail}/trace`)).toBe(true)
  })

  it('hides a cached trace when reopening after Inspector access is revoked', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}`)
    let revoked = false
    const get = vi.spyOn(api, 'get').mockImplementation(async path => {
      if (path === readDetail) return { data: { view: 'AS_APPROVED', payload, at: summary.reportCreatedAt } }
      if (path === `${readDetail}/trace` && !revoked) return { data: { projection: traceProjection } }
      throw failure(403, 'FORBIDDEN')
    })
    mount(false)
    const open = await screen.findByRole('button', { name: 'Truy nguồn' })
    fireEvent.click(open)
    const first = within(await screen.findByRole('dialog'))
    await first.findByText(/19\/11\/2026/)
    fireEvent.click(first.getByRole('button', { name: 'Đóng cửa sổ' }))
    revoked = true
    fireEvent.click(open)
    const second = within(await screen.findByRole('dialog'))
    expect(second.queryByText(/19\/11\/2026/)).toBeNull()
    expect(await second.findByText(/không có quyền/)).toBeTruthy()
    expect(get.mock.calls.filter(([path]) => path === `${readDetail}/trace`)).toHaveLength(2)
    expect(second.queryByText(/19\/11\/2026/)).toBeNull()
  })

  it('uses the approved version and hash for recalculation and exports the selected artifact', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}`)
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:wf06-test')
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    const approvedPayload: ReportPayload = { ...payload, projection: { ...payload.projection, meals: traceProjection.meals } }
    const get = vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      const parameters = config?.params as { view?: string } | undefined
      if (path === '/classes') return { data: classes }
      if (path === adminDetail && parameters?.view === 'as-approved') return { data: {
        state: 'APPROVED', approvedHash: 'approved-hash',
        document: { version: 2, payload: approvedPayload, approvedAt: summary.reportCreatedAt },
      } }
      if (path === adminDetail) return { data: { ...readDraft(2), state: 'APPROVED' } }
      if (path === `${adminDetail}/versions/1`) return { data: readDraft(1) }
      if (path === readDetail) return { data: { payload, view: 'RECOMPUTED', comparison: { nutrientDeltas: [], inputDifferences: [] } } }
      if (path === `${readDetail}/pdf`) return { data: new Blob(['%PDF-'], { type: 'application/pdf' }) }
      throw new Error(path)
    })
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { document: { artifactId: artifact } } })
    mount()
    await screen.findByRole('heading', { name: 'Bản đã duyệt' })
    fireEvent.click(screen.getByText('Thông tin báo cáo'))
    fireEvent.change(screen.getByLabelText('Phiên bản trước'), { target: { value: '1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Xem phiên bản' }))
    const history = within(screen.getByRole('dialog', { name: 'Phiên bản 1' }))
    await history.findByText('Thiếu dữ liệu')
    fireEvent.click(history.getByRole('button', { name: 'Đóng cửa sổ' }))
    const clock = vi.spyOn(Date, 'now').mockReturnValue(Date.parse('2026-11-19T08:15:00Z'))
    fireEvent.click(await screen.findByRole('button', { name: 'Tính lại báo cáo' }))
    clock.mockRestore()
    const dialog = within(screen.getByRole('dialog'))
    expect((dialog.getByLabelText('Hiệu lực tại') as HTMLInputElement).value).toBe('19/11/2026 15:15')
    expect((dialog.getByLabelText('Dữ liệu biết đến') as HTMLInputElement).value).toBe('19/11/2026 15:15')
    fireEvent.change(dialog.getByLabelText('Hiệu lực tại'), { target: { value: '18/11/2026 16:00' } })
    fireEvent.change(dialog.getByLabelText('Dữ liệu biết đến'), { target: { value: '20/11/2026 17:00' } })
    fireEvent.change(dialog.getByLabelText('Lý do tính lại'), { target: { value: 'Hiệu chỉnh dữ liệu' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Tạo bản tính lại' }))
    expect(await dialog.findByText(/phải từ ngày bữa ăn cuối trong báo cáo \(19\/11\/2026\)/)).toBeTruthy()
    expect(post).not.toHaveBeenCalled()
    fireEvent.change(dialog.getByLabelText('Hiệu lực tại'), { target: { value: '20/11/2026 16:00' } })
    fireEvent.click(dialog.getByRole('button', { name: 'Tạo bản tính lại' }))
    await screen.findByRole('heading', { name: 'So sánh với bản đã duyệt' })
    expect(post).toHaveBeenCalledWith(`${adminDetail}/recomputations`, {
      approvedHash: 'approved-hash', expectedVersion: 2, reason: 'Hiệu chỉnh dữ liệu',
      validAt: '2026-11-20T09:00:00.000Z', knownAt: '2026-11-20T10:00:00.000Z',
    })
    fireEvent.click(screen.getAllByRole('button', { name: 'Xuất PDF' })[1])
    await waitFor(() => expect(get).toHaveBeenCalledWith(`${readDetail}/pdf`, {
      params: { view: 'recomputed', artifactId: artifact }, responseType: 'blob',
    }))
    expect(window.location.hash).toContain(`artifactId=${artifact}`)
  })

  it('renders RECOMPUTED view with Vietnamese labels, long class names, meal pagination, trace details, and accessible DateTimeInput triggers', async () => {
    window.history.replaceState(null, '', `#/reports?reportId=${id}&artifactId=${artifact}`)
    const longClassName = 'Lớp Mầm Non Chất Lượng Cao Hoa Hướng Dương Khối Lá Năm Học 2026-2027'
    const paginatedMeals = Array.from({ length: 14 }, (_, index) => ({
      mealDayId: `meal-day-${index + 1}`,
      date: `2026-11-${String(index + 1).padStart(2, '0')}`,
      mealType: 'Lunch',
      classId: room,
      issues: [],
      pinnedSettlement: { id: `settle-${index + 1}`, version: 1, count: 30 },
      latestSettlement: { id: `settle-${index + 1}`, version: 1, count: 30 },
      mealLevelServedPortions: 30,
      serving: {
        servingId: `serving-${index + 1}`,
        version: 1,
        menuVersionId: 'menu-v1',
        responsibleStaffId: 'staff-1',
        dishes: [{
          id: `dish-${index + 1}`,
          plannedRecipeVersionId: 'recipe-1',
          actualRecipeVersionId: 'recipe-1',
          servedPortions: 30,
          substitutionReason: null,
          issues: [],
          ingredientUses: [{
            id: `use-${index + 1}`,
            ingredientId: 'ing-rice',
            ingredientName: 'Gạo ST25 hữu cơ',
            nutrientVersionId: 'nut-1',
            quantity: 3.5,
            unit: 'kg',
            weightBasis: 'RAW',
            missingQuantity: null,
            missingReason: null,
            sourceStatus: 'COMPLETE',
            nutritionStatus: 'COMPLETE',
            issues: [],
            allocations: [{
              id: `alloc-${index + 1}`,
              sourceEntryVersionId: 'src-v1',
              quantity: 3.5,
              unit: 'kg',
              source: {
                version: 1,
                supplierName: 'HTX Rau Sạch An Tâm',
                supplierRevisionId: 'sup-rev-1',
                referenceDate: '2026-11-01',
                deliveryRef: 'PN-2026-09',
                lotRef: 'LOT-88A',
              },
            }],
          }],
        }],
      },
    }))
    const recomputedPayload: ReportPayload = {
      ...payload,
      completenessStatus: 'COMPLETE',
      issues: [],
      projection: { ...payload.projection, meals: paginatedMeals },
    }
    vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      const params = config?.params as { view?: string } | undefined
      if (path === '/classes') return { data: [{ id: room, name: longClassName, schoolYear: '2026-2027' }] }
      if (path === adminDetail && params?.view === 'as-approved') {
        return { data: { state: 'APPROVED', approvedHash: 'approved-hash', document: { version: 2, payload: recomputedPayload, approvedAt: summary.reportCreatedAt, reason: 'Duyệt chuẩn' } } }
      }
      if (path === adminDetail) return { data: { ...readDraft(2), state: 'APPROVED' } }
      if (path === readDetail && params?.view === 'recomputed') {
        return {
          data: {
            view: 'RECOMPUTED',
            at: '2026-12-02T08:30:00Z',
            validAt: '2026-11-20T09:00:00Z',
            knownAt: '2026-11-21T10:15:00Z',
            referenceStatus: 'UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE',
            payload: recomputedPayload,
            comparison: {
              nutrientDeltas: [{ nutrient: 'proteinG', approved: 120, recomputed: 135, delta: 15 }],
              inputDifferences: [{ inputId: 'sup-1', kind: 'SUPPLIER_NAME', approvedValue: 'NCC Cũ', recomputedValue: 'HTX Rau Sạch An Tâm', reason: 'Cập nhật tên đơn vị' }],
            },
          },
        }
      }
      if (path === `${readDetail}/trace`) return { data: { projection: recomputedPayload.projection } }
      throw new Error(path)
    })

    mount()
    await screen.findByRole('heading', { name: 'Bản đã duyệt' })
    expect(screen.getAllByText(longClassName).length).toBeGreaterThan(0)
    const recomputedHeading = await screen.findByRole('heading', { name: 'Bản tính lại' })
    const recomputedCard = within(recomputedHeading.closest('.panel') as HTMLElement)
    expect(recomputedCard.getByText('Phạm vi báo cáo chưa có nhóm tuổi để đối chiếu chuẩn dinh dưỡng.')).toBeTruthy()
    expect(recomputedCard.getByText(/Hiệu lực tại ·/)).toBeTruthy()
    expect(recomputedCard.getByText(/Dữ liệu biết đến ·/)).toBeTruthy()
    expect(recomputedCard.getAllByText('Đạm (g)').length).toBeGreaterThanOrEqual(2)
    expect(recomputedCard.getByText('+15')).toBeTruthy()
    expect(recomputedCard.getByText('Tên nhà cung cấp')).toBeTruthy()

    // Pagination inside recomputed MealProjection (14 meals, pageSize 12)
    expect(recomputedCard.getByText('Trang 1/2 · 14 mục')).toBeTruthy()
    fireEvent.click(recomputedCard.getByRole('button', { name: 'Sau' }))
    expect(await recomputedCard.findByText(/13\/11\/2026/)).toBeTruthy()

    // Open trace modal on RECOMPUTED card
    fireEvent.click(screen.getAllByRole('button', { name: 'Truy nguồn' })[1])
    const traceDialog = within(screen.getByRole('dialog', { name: 'Truy nguồn · Bản tính lại' }))
    fireEvent.click(await traceDialog.findByText(/01\/11\/2026/))
    expect(await traceDialog.findByText('Nguyên liệu · Gạo ST25 hữu cơ')).toBeTruthy()
    expect(traceDialog.getByText(/HTX Rau Sạch An Tâm/)).toBeTruthy()
    expect(traceDialog.getByText(/Phiếu PN-2026-09/)).toBeTruthy()
    expect(traceDialog.getByText(/Lô LOT-88A/)).toBeTruthy()
    fireEvent.click(traceDialog.getByRole('button', { name: 'Đóng cửa sổ' }))

    // Open RecomputeForm modal and verify DateTimeInput accessible labels and calendar trigger
    fireEvent.click(screen.getByRole('button', { name: 'Tính lại báo cáo' }))
    const recomputeDialog = within(screen.getByRole('dialog', { name: 'Tính lại báo cáo' }))
    expect(recomputeDialog.getByLabelText('Hiệu lực tại')).toBeTruthy()
    expect(recomputeDialog.getByLabelText('Dữ liệu biết đến')).toBeTruthy()
    expect(recomputeDialog.getAllByRole('button', { name: 'Chọn ngày và giờ' })).toHaveLength(2)
  })
})
