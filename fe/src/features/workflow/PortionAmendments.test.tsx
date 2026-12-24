// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { PortionAmendments } from './PortionAmendments'
import { toast } from 'sonner'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))
const child = (id: string, willEat = true) => ({ studentId: id, studentName: `Trẻ ${id}`, studentCode: `HS-${id}`, willEat, source: 'DEFAULT' })
const snapshot = { id: 'base', version: 1, count: 3, kitchenAdjustment: 0, students: [child('1'), child('2'), child('3')], decisions: [] }
const pending = { id: 'request', studentId: '1', studentName: 'Trẻ 1', studentCode: 'HS-1', baseSettlementId: 'base', baseVersion: 1,
  wasEating: true, willEat: false, quantity: 2, isQuantityOnly: false, students: [child('1'), child('2')], reason: 'Gia đình đón sớm',
  requestedByName: 'Giáo viên', requestedAt: '2026-10-06T01:00:00Z', status: 'PENDING', reviewReason: null, reviewedByName: null, reviewedAt: null }
function fixture() {
  return { className: 'M1', canRequest: true, original: snapshot, current: snapshot, hasOriginalSources: true, hasCompleteRoster: true,
    added: [], removed: [], candidates: [child('1'), child('2'), child('4', false)], candidateTotal: 26, items: [] as typeof pending[], total: 0 }
}
let data = fixture()
let cache: QueryClient

beforeEach(() => {
  data = fixture()
  cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
  vi.spyOn(api, 'get').mockImplementation(async (url, config) => {
    if (url.endsWith('/request')) return { data: { before: snapshot, after: null } }
    const params = config?.params as { candidatePage?: number; q?: string } | undefined
    return { data: { ...data, candidates: params?.q ? [child('3')] : params?.candidatePage === 2 ? [child('3')] : data.candidates } }
  })
})
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks() })
function show(roles = ['TEACHER']) {
  return render(<QueryClientProvider client={cache}><PortionAmendments mealId="meal" rooms={[{ classId: 'class', className: 'M1' }]} roles={roles} /></QueryClientProvider>)
}

describe('Batch portion amendment UI', () => {
  it('keeps selections across pages/search, selects only eligible children and removes one selected child', async () => {
    const user = userEvent.setup()
    show()
    await user.click(await screen.findByRole('button', { name: 'Tạo yêu cầu' }))
    await user.click(screen.getByRole('button', { name: 'Chọn trẻ phù hợp trong trang' }))
    expect((screen.getByRole('checkbox', { name: 'Chọn Trẻ 4' }) as HTMLInputElement).disabled).toBe(true)
    expect(screen.getByText(/Đã chọn 2 trẻ/)).toBeTruthy()
    await user.click(screen.getByRole('button', { name: 'Sau' }))
    await user.click(await screen.findByRole('checkbox', { name: 'Chọn Trẻ 3' }))
    expect(screen.getByText(/Đã chọn 3 trẻ/)).toBeTruthy()
    await user.type(screen.getByPlaceholderText('Tên hoặc mã trẻ'), 'Trẻ 3')
    await waitFor(() => expect(api.get).toHaveBeenLastCalledWith('/meal-days/meal/amendments', expect.objectContaining({ params: expect.objectContaining({ q: 'Trẻ 3', candidatePage: 1 }) })))
    expect(screen.getByText(/Đã chọn 3 trẻ/)).toBeTruthy()
    await user.click(screen.getByRole('button', { name: 'Bỏ chọn Trẻ 1' }))
    expect(screen.getByText(/Đã chọn 2 trẻ/)).toBeTruthy()
    expect(within(screen.getByRole('status', { name: 'Số suất sau khi áp dụng' })).getByText('3 → 1 suất')).toBeTruthy()
  })

  it('submits one multi-child request then lets admin approve the entire request', async () => {
    const post = vi.spyOn(api, 'post').mockImplementation(async (url) => {
      data = url.endsWith('/review')
        ? { ...data, current: { ...snapshot, id: 'new', version: 2, count: 1, students: [child('3')] }, items: [{ ...pending, status: 'APPROVED' }] }
        : { ...data, items: [pending], total: 1 }
      return { data: {} }
    })
    const user = userEvent.setup()
    const teacher = show()
    await user.click(await screen.findByRole('button', { name: 'Tạo yêu cầu' }))
    await user.click(screen.getByRole('button', { name: 'Chọn trẻ phù hợp trong trang' }))
    await user.click(screen.getByRole('button', { name: 'Tạo yêu cầu giảm 2 suất' }))
    const modal = screen.getByRole('dialog', { name: 'Đề xuất điều chỉnh suất ăn' })
    expect(within(modal).getByText(/Tổng số suất: 3 → 1/)).toBeTruthy()
    await user.type(within(modal).getByLabelText('Lý do'), 'Gia đình đón sớm')
    await user.click(within(modal).getByRole('button', { name: 'Gửi yêu cầu' }))
    await waitFor(() => expect(post).toHaveBeenCalledWith('/meal-days/meal/amendments', { classId: 'class', studentIds: ['1', '2'], quantity: 2, baseSettlementId: 'base', willEat: false, reason: 'Gia đình đón sớm' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull())
    teacher.unmount()
    show(['ADMIN'])
    await user.click(await screen.findByRole('button', { name: 'Xem và xử lý' }))
    await user.type(screen.getByLabelText('Lý do duyệt hoặc từ chối'), 'Đã đối chiếu')
    await waitFor(() => expect((screen.getByRole('button', { name: 'Duyệt và áp dụng' }) as HTMLButtonElement).disabled).toBe(false))
    await user.click(screen.getByRole('button', { name: 'Duyệt và áp dụng' }))
    await waitFor(() => expect(post).toHaveBeenCalledWith('/meal-days/meal/amendments/request/review', { approve: true, reason: 'Đã đối chiếu' }))
    const current = within(screen.getByRole('article', { name: 'Suất hiện hành' }))
    expect(await current.findByText('Bản 2')).toBeTruthy()
    expect(current.getByText('1', { selector: 'strong' })).toBeTruthy()
  })

  it('blocks submitting a stale source while keeping the reason visible', async () => {
    const post = vi.spyOn(api, 'post')
    const user = userEvent.setup()
    show()
    await user.click(await screen.findByRole('button', { name: 'Tạo yêu cầu' }))
    await user.click(screen.getByRole('checkbox', { name: 'Chọn Trẻ 1' }))
    await user.click(screen.getByRole('button', { name: 'Tạo yêu cầu giảm 1 suất' }))
    await user.type(screen.getByLabelText('Lý do'), 'Đón sớm')
    act(() => cache.setQueryData(['portion-amendments', 'meal', 'class', '', 1, 1], { ...data, current: { ...snapshot, id: 'changed', version: 2 } }))
    expect(await screen.findByText(/Đóng cửa sổ và đối chiếu lại/)).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Gửi yêu cầu' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.submit(screen.getByLabelText('Lý do').closest('form')!)
    expect(post).not.toHaveBeenCalled()
  })

  it('clearly separates a kitchen-only quantity and prevents reducing below zero', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
    const user = userEvent.setup()
    show()
    await user.click(await screen.findByRole('button', { name: 'Tạo yêu cầu' }))
    await user.selectOptions(screen.getByLabelText('Cách điều chỉnh'), 'quantity')
    fireEvent.change(screen.getByLabelText('Số suất'), { target: { value: '4' } })
    expect((screen.getByRole('button', { name: 'Tạo yêu cầu giảm 4 suất' }) as HTMLButtonElement).disabled).toBe(true)
    fireEvent.change(screen.getByLabelText('Số suất'), { target: { value: '2' } })
    await user.click(screen.getByRole('button', { name: 'Tạo yêu cầu giảm 2 suất' }))
    const modal = screen.getByRole('dialog')
    expect(within(modal).getByText(/không thay đổi trạng thái ăn hoặc tiền ăn của từng trẻ/)).toBeTruthy()
    await user.type(within(modal).getByLabelText('Lý do'), 'Bếp điều chỉnh')
    await user.click(within(modal).getByRole('button', { name: 'Gửi yêu cầu' }))
    await waitFor(() => expect(post).toHaveBeenCalledWith('/meal-days/meal/amendments', expect.objectContaining({ studentIds: [], quantity: 2 })))
  })

  it('keeps the form and reason on server conflict, refreshes the source and shows an error toast', async () => {
    vi.spyOn(api, 'post').mockImplementation(async () => {
      data = { ...data, current: { ...snapshot, id: 'newer', version: 2 } }
      throw { isAxiosError: true, response: { status: 409, data: { message: 'Bản nguồn đã thay đổi.' } } }
    })
    const user = userEvent.setup()
    show()
    await user.click(await screen.findByRole('button', { name: 'Tạo yêu cầu' }))
    await user.click(screen.getByRole('checkbox', { name: 'Chọn Trẻ 1' }))
    await user.click(screen.getByRole('button', { name: 'Tạo yêu cầu giảm 1 suất' }))
    await user.type(screen.getByLabelText('Lý do'), 'Đón sớm')
    await user.click(screen.getByRole('button', { name: 'Gửi yêu cầu' }))
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith('Bản nguồn đã thay đổi.', { toasterId: 'edit-modal' }))
    expect(await screen.findByText(/Đóng cửa sổ và đối chiếu lại/)).toBeTruthy()
    expect((screen.getByLabelText('Lý do') as HTMLTextAreaElement).value).toBe('Đón sớm')
    expect((screen.getByRole('button', { name: 'Gửi yêu cầu' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('renders kitchenStatus strip, EXPIRED vs REJECTED badges, and Admin review diff with kitchen acknowledgement notice', async () => {
    const expiredItem = { ...pending, id: 'req-exp', status: 'EXPIRED' as const, reason: 'Đề nghị trước khi khóa' }
    const rejectedItem = { ...pending, id: 'req-rej', status: 'REJECTED' as const, reason: 'Không hợp lệ', reviewedByName: 'Admin', reviewedAt: '2026-10-06T02:00:00Z', reviewReason: 'Sai lớp' }
    data = {
      ...fixture(),
      kitchenStatus: {
        isCurrentAcknowledged: true,
        lastAcknowledgedAt: '2026-10-06T00:45:00Z',
        lastAcknowledgedByName: 'Bếp trưởng Mai',
        isPreparationLocked: false,
        preparationLockedAt: null,
        hasServing: false,
        servingVersion: null,
        isReportApproved: false,
      },
      items: [pending, expiredItem, rejectedItem],
      total: 3,
    } as typeof data & { kitchenStatus: unknown }

    const user = userEvent.setup()
    show(['ADMIN'])

    const kitchenRegion = await screen.findByLabelText('Trạng thái tiếp nhận của bếp')
    expect(kitchenRegion.textContent).toContain('Đã xác nhận')
    expect(kitchenRegion.textContent).toContain('Bếp trưởng Mai')
    expect(kitchenRegion.textContent).toContain('Chưa khóa')
    expect(kitchenRegion.textContent).toContain('Chưa ghi nhận')
    expect(kitchenRegion.textContent).toContain('Chưa duyệt')

    expect(screen.getByText('Hết hiệu lực')).toBeTruthy()
    expect(screen.getByText('Tự đóng do bếp khóa chế biến / ghi nhận phục vụ')).toBeTruthy()
    expect(screen.getByText('Đã từ chối')).toBeTruthy()
    expect(screen.getByText('Chờ duyệt')).toBeTruthy()

    await user.click(screen.getByRole('button', { name: 'Xem và xử lý' }))
    const dialog = within(screen.getByRole('dialog', { name: 'Chi tiết yêu cầu điều chỉnh' }))
    const diff = dialog.getByLabelText('Tóm tắt số suất trước và sau duyệt')
    expect(diff.textContent).toContain('Số suất trước duyệt')
    expect(diff.textContent).toContain('3 suất')
    expect(diff.textContent).toContain('1 suất')
    expect(diff.textContent).toContain('−2 suất')
    expect(dialog.getByRole('note').textContent).toContain('Bếp đã xác nhận bản chốt hiện hành (Bếp trưởng Mai')
    expect(dialog.getByRole('note').textContent).toContain('bếp cần xác nhận lại')
  })

  it.each([
    {
      label: 'isPreparationLocked',
      ks: { isCurrentAcknowledged: true, lastAcknowledgedAt: '2026-10-06T00:45:00Z', lastAcknowledgedByName: 'Bếp', isPreparationLocked: true, preparationLockedAt: '2026-10-06T01:00:00Z', hasServing: false, servingVersion: null, isReportApproved: false },
      text: 'Bếp đã bắt đầu chế biến cho lớp này',
      pill: 'Đã khóa chế biến',
    },
    {
      label: 'hasServing',
      ks: { isCurrentAcknowledged: true, lastAcknowledgedAt: '2026-10-06T00:45:00Z', lastAcknowledgedByName: 'Bếp', isPreparationLocked: true, preparationLockedAt: '2026-10-06T01:00:00Z', hasServing: true, servingVersion: 2, isReportApproved: false },
      text: 'Bếp đã ghi nhận phục vụ (Serving) cho lớp này',
      pill: 'Đã ghi nhận phục vụ (lần 2)',
    },
    {
      label: 'isReportApproved',
      ks: { isCurrentAcknowledged: true, lastAcknowledgedAt: '2026-10-06T00:45:00Z', lastAcknowledgedByName: 'Bếp', isPreparationLocked: false, preparationLockedAt: null, hasServing: false, servingVersion: null, isReportApproved: true },
      text: 'Báo cáo tháng chứa bữa ăn này đã được duyệt',
      pill: 'Báo cáo đã duyệt',
    },
  ])('blocks both teacher request and admin review when $label is active', async ({ ks, text, pill }) => {
    data = {
      ...fixture(),
      canRequest: true,
      kitchenStatus: ks,
      items: [pending],
      total: 1,
    } as typeof data & { kitchenStatus: unknown }

    const teacher = show(['TEACHER'])
    expect((await screen.findByRole('alert')).textContent).toContain(text)
    expect(screen.getByText(pill)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Tạo yêu cầu' })).toBeNull()
    teacher.unmount()

    show(['ADMIN'])
    await screen.findByText(pill)
    fireEvent.click(screen.getByRole('button', { name: 'Xem và xử lý' }))
    const dialog = within(screen.getByRole('dialog', { name: 'Chi tiết yêu cầu điều chỉnh' }))
    expect(dialog.getByRole('alert').textContent).toContain(text)
    expect((dialog.getByRole('button', { name: 'Từ chối' }) as HTMLButtonElement).disabled).toBe(true)
    expect((dialog.getByRole('button', { name: 'Duyệt và áp dụng' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it.each([
    { code: 'KITCHEN_PREPARATION_LOCKED', expected: 'Bếp đã bắt đầu chế biến nên yêu cầu điều chỉnh đã bị khóa. Dữ liệu đã được tải lại.' },
    { code: 'SERVING_ALREADY_RECORDED', expected: 'Lớp đã ghi nhận phục vụ (Serving), không thể tạo hoặc duyệt điều chỉnh. Dữ liệu đã được tải lại.' },
    { code: 'REPORT_PERIOD_LOCKED', expected: 'Báo cáo tháng chứa bữa ăn này đã được duyệt, không thể điều chỉnh. Dữ liệu đã được tải lại.' },
    { code: 'STALE_SETTLEMENT', expected: 'Bản chốt suất ăn vừa thay đổi. Dữ liệu đã được tải lại để đối chiếu.' },
  ])('maps 409 error code $code on review and refreshes amendment state', async ({ code, expected }) => {
    data = {
      ...fixture(),
      kitchenStatus: {
        isCurrentAcknowledged: false,
        lastAcknowledgedAt: null,
        lastAcknowledgedByName: null,
        isPreparationLocked: false,
        preparationLockedAt: null,
        hasServing: false,
        servingVersion: null,
        isReportApproved: false,
      },
      items: [pending],
      total: 1,
    } as typeof data & { kitchenStatus: unknown }

    vi.spyOn(api, 'post').mockImplementation(async () => {
      data = {
        ...data,
        kitchenStatus: {
          isCurrentAcknowledged: true,
          lastAcknowledgedAt: '2026-10-06T01:05:00Z',
          lastAcknowledgedByName: 'Bếp',
          isPreparationLocked: true,
          preparationLockedAt: '2026-10-06T01:05:00Z',
          hasServing: false,
          servingVersion: null,
          isReportApproved: false,
        },
        items: [{ ...pending, status: 'EXPIRED' }],
      } as typeof data
      throw { isAxiosError: true, response: { status: 409, data: { code, message: 'Raw server message' } } }
    })

    const user = userEvent.setup()
    show(['ADMIN'])
    await user.click(await screen.findByRole('button', { name: 'Xem và xử lý' }))
    const dialog = within(screen.getByRole('dialog', { name: 'Chi tiết yêu cầu điều chỉnh' }))
    expect(dialog.getByRole('note').textContent).toContain('Bếp chưa xác nhận bản chốt hiện hành và chưa khóa chế biến.')
    await user.type(dialog.getByLabelText('Lý do duyệt hoặc từ chối'), 'Duyệt ngay')
    await user.click(dialog.getByRole('button', { name: 'Duyệt và áp dụng' }))

    await waitFor(() => expect(toast.error).toHaveBeenCalledWith(expected, { toasterId: 'edit-modal' }))
    await waitFor(() => expect(dialog.getByText('Hết hiệu lực')).toBeTruthy())
  })
})
