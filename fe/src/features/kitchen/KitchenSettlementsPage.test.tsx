// @vitest-environment jsdom
import { beforeEach, afterEach, it, expect, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AxiosError } from 'axios'
import { toast } from 'sonner'
import { api } from '../../lib/api'
import { schoolToday } from '../../lib/schoolTime'
import { canOpenPage } from '../../lib/navigation'
import { KitchenSettlementsPage } from './KitchenSettlementsPage'

vi.mock('sonner', () => ({ Toaster: () => null, toast: { success: vi.fn(), error: vi.fn() } }))
let cache: QueryClient
const token = 'a'.repeat(64)
const day = { mealDayId: 'day-1', date: schoolToday(), sessionType: 'Bữa trưa', originalPortions: 30, appliedPortions: 32, diff: 2, isAcknowledged: false }
const detail = { date: day.date, appliedTotal: 32, originalTotal: 30, totalDiff: 2, snapshotToken: token, isAcknowledged: false, classDiffs: [{ classId: 'class-1', className: 'A3', originalCount: 30, appliedCount: 32, kitchenAdjustment: 2, currentVersion: 2, hasCompleteRoster: false, addedStudents: [], removedStudents: [] }] }
beforeEach(() => {
  vi.clearAllMocks()
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
})
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks() })
function mount(canAcknowledge = true) { render(<QueryClientProvider client={cache}><KitchenSettlementsPage canAcknowledge={canAcknowledge} /></QueryClientProvider>) }
it('confirms only the displayed snapshot after explicit review and shows saved history', async () => {
  let saved = false
  vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url.endsWith('/search')) return { data: { items: [day], total: 1 } }
    if (url.endsWith('/diff')) return { data: { ...detail, isAcknowledged: saved } }
    return { data: saved ? [{ id: 'ack-1', portionsCount: 32, acknowledgedAt: '2026-10-19T01:00:00Z', acknowledgedByName: 'Bếp A', snapshotToken: token, note: 'Đã kiểm tra' }] : [] }
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async () => { saved = true; return { data: {} } })
  mount()
  fireEvent.click(await screen.findByText('Đối chiếu / tiếp nhận'))
  await screen.findByText('Chưa đủ dữ liệu lịch sử để đối chiếu trẻ')
  const confirm = screen.getByRole('button', { name: 'Xác nhận tiếp nhận' })
  expect(confirm.hasAttribute('disabled')).toBe(true)
  fireEvent.click(screen.getByRole('checkbox'))
  fireEvent.change(screen.getByLabelText('Ghi chú tiếp nhận'), { target: { value: 'Đã kiểm tra' } })
  fireEvent.click(confirm)
  await screen.findByText('Bếp đã tiếp nhận bản suất hiện hành.')
  expect(post).toHaveBeenCalledExactlyOnceWith('/kitchen/settlements/day-1/acknowledge', { snapshotToken: token, note: 'Đã kiểm tra' })
  expect(await screen.findByText('32 suất · Bếp A')).toBeTruthy()
})
it('stale confirmation reloads the snapshot and requires another review', async () => {
  let stale = false
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/search') ? { items: [day], total: 1 } : url.endsWith('/diff') ? { ...detail, snapshotToken: stale ? 'b'.repeat(64) : token } : [] }))
  vi.spyOn(api, 'post').mockImplementation(async () => {
    stale = true
    const error = new AxiosError('stale')
    error.response = { status: 409, data: { detail: 'Bản suất đã thay đổi.' } } as NonNullable<AxiosError['response']>
    throw error
  })
  mount()
  fireEvent.click(await screen.findByText('Đối chiếu / tiếp nhận'))
  await screen.findByRole('checkbox')
  fireEvent.click(screen.getByRole('checkbox'))
  fireEvent.click(screen.getByRole('button', { name: 'Xác nhận tiếp nhận' }))
  await waitFor(() => expect(toast.error).toHaveBeenCalledWith('Bản suất đã thay đổi.', { toasterId: 'edit-modal' }))
  await waitFor(() => expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false))
  expect(screen.getByRole('button', { name: 'Xác nhận tiếp nhận' }).hasAttribute('disabled')).toBe(true)
})
it('kitchen navigation is restricted to school managers and kitchen staff', () => {
  expect(canOpenPage('kitchen', ['ADMIN'])).toBe(true)
  expect(canOpenPage('kitchen', ['KITCHEN_STAFF'])).toBe(true)
  expect(canOpenPage('kitchen', ['PARENT'])).toBe(false)
  expect(canOpenPage('kitchen', ['TEACHER'])).toBe(false)
})
it('keeps other dates read only and displays the published menu', async () => {
  const date = '2020-05-12'
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/search')
    ? { items: [{ ...day, date }], total: 1 }
    : url.endsWith('/diff') ? { ...detail, date, publishedMenu: { version: 3, dishes: ['Canh bí đỏ'] } } : [] }))
  mount()
  fireEvent.click(await screen.findByText('Xem đối chiếu'))
  await screen.findByText(/Canh bí đỏ/)
  expect(screen.queryByRole('checkbox')).toBeNull()
  expect(screen.queryByText('Bắt đầu chế biến')).toBeNull()
})
function amendments(ids: string[], classId = 'class-1') {
  return { classId, items: ids.map(id => ({ id, status: 'PENDING' })), page: 1, pageSize: 25, total: ids.length }
}

it.each(['poll', 'extra', 'replacement', 'network', 'locked'])('rejects stale closing consent on %s', async change => {
  let ids = ['one', 'two']
  let changed = false
  const snapshot = () => ({ ...detail, isAcknowledged: true, pendingAmendmentCount: ids.length,
    classDiffs: detail.classDiffs.map(row => ({ ...row, isPreparationLocked: changed && change === 'locked' })) })
  vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url.endsWith('/search')) return { data: { items: [day], total: 1 } }
    if (url.endsWith('/diff')) return { data: snapshot() }
    if (url.endsWith('/amendments')) {
      if (changed && change === 'network') throw new AxiosError('offline')
      return { data: amendments(ids) }
    }
    return { data: [] }
  })
  const conflict = new AxiosError('pending')
  conflict.response = { status: 409, data: { code: 'PENDING_AMENDMENTS_EXIST', pendingCount: 2 } } as NonNullable<AxiosError['response']>
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(conflict).mockResolvedValue({ data: {} })
  mount()
  fireEvent.click(await screen.findByText('Đối chiếu / tiếp nhận'))
  if (change !== 'poll') fireEvent.change(await screen.findByLabelText('Phạm vi chế biến'), { target: { value: 'class-1' } })
  fireEvent.click(await screen.findByText('Bắt đầu chế biến'))
  fireEvent.click(screen.getByText('Khóa chế biến'))
  await screen.findByText(/2 yêu cầu đang chờ/)
  changed = true
  if (change === 'replacement') ids = ['one', 'three']
  if (change === 'extra' || change === 'poll') ids.push('three')
  if (change === 'poll') await cache.invalidateQueries({ queryKey: ['kitchen-diff'] })
  else fireEvent.click(screen.getByText('Đóng yêu cầu và khóa chế biến'))
  await waitFor(() => expect(screen.queryByText('Đóng yêu cầu và khóa chế biến')).toBeNull())
  expect(post).toHaveBeenCalledTimes(1)
})

it.each([false, true])('requires confirmation for the selected class and handles changed pending IDs (%s)', async changed => {
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/search')
    ? { items: [day], total: 1 } : url.endsWith('/diff') ? { ...detail, pendingAmendmentCount: 4, isAcknowledged: true } : url.endsWith('/amendments') ? amendments(['one', 'two']) : [] }))
  const conflict = new AxiosError('pending')
  conflict.response = { status: 409, data: { code: 'PENDING_AMENDMENTS_EXIST', pendingCount: 2 } } as NonNullable<AxiosError['response']>
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(conflict)
  if (changed) {
    const stale = new AxiosError('changed')
    stale.response = { status: 409, data: { code: 'PENDING_AMENDMENTS_CHANGED', pendingCount: 2 } } as NonNullable<AxiosError['response']>
    post.mockRejectedValueOnce(stale)
  } else post.mockResolvedValue({ data: { expiredAmendmentCount: 2 } })
  mount()
  fireEvent.click(await screen.findByText('Đối chiếu / tiếp nhận'))
  fireEvent.change(await screen.findByLabelText('Phạm vi chế biến'), { target: { value: 'class-1' } })
  fireEvent.click(screen.getByText('Bắt đầu chế biến'))
  expect(post).not.toHaveBeenCalled()
  fireEvent.click(screen.getByText('Khóa chế biến'))
  await screen.findByText(/2 yêu cầu đang chờ/)
  const path = '/kitchen/settlements/day-1/preparation-lock'
  const input = { classId: 'class-1', snapshotToken: token }
  expect(post).toHaveBeenCalledExactlyOnceWith(path, { ...input, confirmClosePendingAmendments: false })
  fireEvent.click(screen.getByText('Đóng yêu cầu và khóa chế biến'))
  await waitFor(() => expect(post).toHaveBeenLastCalledWith(path, { ...input, confirmClosePendingAmendments: true, expectedPendingAmendmentIds: ['one', 'two'] }))
  if (changed) {
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith(expect.stringContaining('Hãy đối chiếu lại'), { toasterId: 'edit-modal' }))
    expect(screen.queryByText('Đóng yêu cầu và khóa chế biến')).toBeNull()
    expect(post).toHaveBeenCalledTimes(2)
    expect(toast.success).not.toHaveBeenCalled()
  }
})
it('admin can inspect current portions and history without acknowledgement controls', async () => {
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/search') ? { items: [day], total: 1 } : url.endsWith('/diff') ? detail : [] }))
  const post = vi.spyOn(api, 'post')
  mount(false)
  fireEvent.click(await screen.findByText('Xem đối chiếu'))
  await screen.findByText('Bếp chưa tiếp nhận bản suất hiện hành.')
  expect(screen.queryByRole('checkbox')).toBeNull()
  expect(screen.queryByLabelText('Ghi chú tiếp nhận')).toBeNull()
  expect(screen.queryByRole('button', { name: 'Xác nhận tiếp nhận' })).toBeNull()
  expect(screen.getByText('Lịch sử tiếp nhận')).toBeTruthy()
  expect(post).not.toHaveBeenCalled()
})

it.each([19, 0, 21])('shows the selected class variance for %i served portions, including zero', async served => {
  const get = vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url.endsWith('/search')) return { data: { items: [day], total: 1 } }
    if (url.endsWith('/diff')) return { data: { ...detail, isAcknowledged: true, isPreparationLocked: true,
      classDiffs: [{ ...detail.classDiffs[0], hasServing: true, appliedCount: 20 }] } }
    if (url.endsWith('/lookup')) return { data: { id: 'serving-1' } }
    if (url.endsWith('/servings/serving-1')) return { data: { cookedPortions: 20, mealServedPortions: served, varianceReason: 'Thay đổi sĩ số' } }
    if (url.endsWith('/preparation')) return { status: 404 }
    return { data: [] }
  })
  mount(false)
  fireEvent.click(await screen.findByText('Xem đối chiếu'))
  const select = await screen.findByLabelText('Nguồn nguyên liệu khi chế biến')
  expect(get.mock.calls.some(([url]) => url.endsWith('/lookup'))).toBe(false)
  fireEvent.change(select, { target: { value: 'class-1' } })
  expect(await screen.findByText(`Chốt 20 · Nấu 20 · Thực phục vụ ${served} suất`)).toBeTruthy()
  expect(screen.getByText('Lý do chênh lệch · Thay đổi sĩ số')).toBeTruthy()
  fireEvent.change(select, { target: { value: '' } })
  expect(screen.queryByText(/Thực phục vụ/)).toBeNull()
})

it('loads the chosen class on demand and shows the actual supplier, lot and gap', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url.endsWith('/search')) return { data: { items: [day], total: 1 } }
    if (url.endsWith('/diff')) return { data: { ...detail, isAcknowledged: true, isPreparationLocked: true } }
    if (url.endsWith('/menus')) return { data: { items: [{ id: 'menu', mealDayId: 'day-1', latest: { versionId: 'new' } }] } }
    if (url.endsWith('/menus/menu/history')) return { data: { items: [{ versionId: 'saved', dishes: [{ recipeVersionId: 'planned', recipeName: 'Canh cải' }] }] } }
    if (url.endsWith('/preparation')) return { status: 200, data: {
      menuVersionId: 'saved',
      revision: 1, recordedAt: '2026-12-24T03:00:00Z', staffName: 'Bếp A',
      recipeNames: { recipe: 'Rau xào' }, ingredientNames: { veg: 'Rau cải' }, sourceLabels: { lot: 'HTX A · Lô 22' },
      dishes: [{ plannedRecipeVersionId: 'planned', actualRecipeVersionId: 'recipe', substitutionReason: 'Đổi món', ingredients: [{
        ingredientId: 'veg', quantity: 200, unit: 'g', weightBasis: 'gross',
        allocations: [{ sourceEntryVersionId: 'lot', quantity: 150, unit: 'g' }],
        sourceGap: { missingQuantity: 50, unit: 'g', reason: 'Chờ phiếu nhập' },
      }] }],
    } }
    return { data: [] }
  })
  mount(false)
  fireEvent.click(await screen.findByText('Xem đối chiếu'))
  const select = await screen.findByLabelText('Nguồn nguyên liệu khi chế biến')
  expect(get.mock.calls.some(([url]) => url.endsWith('/preparation'))).toBe(false)
  fireEvent.change(select, { target: { value: 'class-1' } })
  expect(await screen.findByText('150 g · HTX A · Lô 22')).toBeTruthy()
  expect(screen.getByText('Rau xào')).toBeTruthy()
  await screen.findByText('Món dự kiến · Canh cải')
  expect(screen.getByText('Lý do đổi món · Đổi món')).toBeTruthy()
  expect(screen.getByText('Thiếu nguồn 50 g · Chờ phiếu nhập')).toBeTruthy()
  expect(get).toHaveBeenCalledWith('/kitchen/servings/preparation', expect.objectContaining({ params: { mealDayId: 'day-1', classId: 'class-1' } }))
})

it('checks all pages and classes twice and ignores repeated clicks for a whole meal', async () => {
  const calls: string[] = []
  const rooms = [detail.classDiffs[0], { ...detail.classDiffs[0], classId: 'class-2', className: 'A4' }]
  vi.spyOn(api, 'get').mockImplementation(async (url, config) => {
    if (url.endsWith('/search')) return { data: { items: [day], total: 1 } }
    if (url.endsWith('/diff')) return { data: { ...detail, classDiffs: rooms, isAcknowledged: true, pendingAmendmentCount: 2 } }
    if (url.endsWith('/amendments')) {
      const { classId, page } = config?.params as { classId: string; page: number }
      calls.push(classId + '/' + page)
      if (classId === 'class-2') return { data: amendments(['two'], classId) }
      const items = page === 1 ? Array.from({ length: 25 }, (_, id) => ({ id: String(id), status: 'REJECTED' })) : amendments(['one']).items
      return { data: { classId, page, pageSize: 25, total: 26, items } }
    }
    return { data: [] }
  })
  const conflict = new AxiosError('pending')
  conflict.response = { status: 409, data: { code: 'PENDING_AMENDMENTS_EXIST', pendingCount: 2 } } as NonNullable<AxiosError['response']>
  const post = vi.spyOn(api, 'post').mockRejectedValueOnce(conflict).mockResolvedValue({ data: { expiredAmendmentCount: 2 } })
  mount()
  fireEvent.click(await screen.findByText('Đối chiếu / tiếp nhận'))
  fireEvent.click(await screen.findByText('Bắt đầu chế biến'))
  fireEvent.click(screen.getByText('Khóa chế biến'))
  const close = await screen.findByText('Đóng yêu cầu và khóa chế biến')
  fireEvent.click(close)
  fireEvent.click(close)
  await waitFor(() => expect(post).toHaveBeenCalledTimes(2))
  expect(post.mock.calls[1][1]).toEqual({ classId: null, snapshotToken: token, confirmClosePendingAmendments: true, expectedPendingAmendmentIds: ['one', 'two'] })
  expect(calls.sort()).toEqual(['class-1/1', 'class-1/1', 'class-1/2', 'class-1/2', 'class-2/1', 'class-2/1'])
})
