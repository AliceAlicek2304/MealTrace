// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { MealExceptions } from './MealExceptions'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))
let cache: QueryClient
beforeEach(() => {
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
})
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks(); vi.useRealTimers() })
const student = { studentId: 'child', studentCode: 'HS-1', fullName: 'Trẻ A', classId: 'class', className: 'M1', willEat: true,
  source: 'DEFAULT', parentReportedAbsent: false, latestEventId: null, latestAction: null, latestReason: null }
function show() { return render(<QueryClientProvider client={cache}><MealExceptions mealId="meal" /></QueryClientProvider>) }

describe('Meal decision UI', () => {
  it('shows the original source alongside the approved current portion and kitchen total', async () => {
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/portions')
      ? { classes: [{ classId: 'class', className: 'M1', studentIds: ['other-1', 'other-2'], isSettled: true, version: 2, count: 2, kitchenAdjustment: 0 }] }
      : { items: [student], total: 1, canEdit: false, isSettled: true, isCancelled: false, cutoffAt: '2026-10-06T00:30:00Z', classes: [] } }))
    show()
    const row = (await screen.findByText('Trẻ A')).closest('tr')!
    await waitFor(() => expect(within(row).getByText('Không có suất')).toBeTruthy())
    expect(within(row).getByText('Có suất')).toBeTruthy()
    expect(within(row).getByText('Bản 2 · Đã điều chỉnh')).toBeTruthy()
    expect(screen.getByText('Tổng số suất hiện hành: 2')).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Ghi ngoại lệ' }) as HTMLButtonElement).disabled).toBe(true)
  })

  it('disables an already-open editor exactly at cutoff', async () => {
    const cutoff = new Date(Date.now() + 60_000).toISOString()
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/exceptions') ? { items: [], total: 0 }
      : { items: [student], total: 1, canEdit: true, isSettled: false, isCancelled: false, cutoffAt: cutoff, classes: [] } }))
    const post = vi.spyOn(api, 'post')
    const user = userEvent.setup()
    show()
    await user.click(await screen.findByRole('button', { name: 'Ghi ngoại lệ' }))
    await user.type(screen.getByLabelText('Lý do'), 'Đón sớm')
    expect((screen.getByRole('button', { name: 'Lưu ngoại lệ' }) as HTMLButtonElement).disabled).toBe(false)
    vi.useFakeTimers()
    act(() => {
      vi.setSystemTime(new Date(cutoff))
      window.dispatchEvent(new Event('focus'))
    })
    expect((screen.getByRole('button', { name: 'Lưu ngoại lệ' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Đã hết thời gian ghi ngoại lệ. Bản suất giữ nguyên.')).toBeTruthy()
    expect(post).not.toHaveBeenCalled()
  })
})

describe('Current portion query failures and incomplete snapshots', () => {
  const decisions = { items: [student], total: 1, canEdit: false, isSettled: true, isCancelled: false,
    cancellationReason: null, cutoffAt: '2026-10-01T00:30:00Z', classes: [{ id: 'class', name: 'M1' }] }
  const room = { classId: 'class', className: 'M1', studentIds: [], isSettled: true, version: 2, count: 0, kitchenAdjustment: 0 }

  it('shows unavailable current data on failure and recovers through the retry action', async () => {
    let failPortions = true
    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url.endsWith('/decisions')) return { data: decisions }
      if (failPortions) throw new Error('Temporary network failure')
      return { data: { classes: [room] } }
    })
    show()
    await screen.findByText('Không tải được')
    expect(screen.queryByText('Không có suất')).toBeNull()
    failPortions = false
    fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }))
    expect(await screen.findByText('Không có suất')).toBeTruthy()
  })

  it('does not infer a missing child has no portion when the historical roster is incomplete', async () => {
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/decisions') ? decisions : { classes: [{ ...room, count: 2 }] } }))
    show()
    expect(await screen.findByText('Chưa đủ dữ liệu')).toBeTruthy()
    expect(screen.queryByText('Không có suất')).toBeNull()
  })

  it('shows lateAbsence warning badge in both table and exception modal and supports initial filters', async () => {
    const lateStudent = {
      ...student,
      lateAbsence: {
        absenceId: 'abs-late-1',
        reportedAt: '2026-10-06T00:35:00Z',
        reason: 'Sốt buổi sáng',
      },
    }
    const get = vi.spyOn(api, 'get').mockImplementation(async () => ({
      data: {
        items: [lateStudent],
        total: 1,
        canEdit: true,
        isSettled: false,
        isCancelled: false,
        cancellationReason: null,
        cutoffAt: '2099-10-06T00:30:00Z',
        classes: [{ id: 'class', name: 'M1' }],
      },
    }))

    render(<QueryClientProvider client={cache}><MealExceptions mealId="meal" initialClassId="class" initialSearch="HS-1" /></QueryClientProvider>)

    await waitFor(() => expect(get).toHaveBeenCalledWith('/meal-days/meal/decisions', {
      params: { search: 'HS-1', classId: 'class', page: 1 },
    }))
    const row = (await screen.findByText('Trẻ A')).closest('tr')!
    expect(within(row).getByText('PH báo vắng trễ lúc 07:35')).toBeTruthy()
    expect(within(row).getByText(/Sốt buổi sáng · Báo sau giờ chốt, chưa trừ suất tự động\./)).toBeTruthy()

    fireEvent.click(within(row).getByRole('button', { name: 'Ghi ngoại lệ' }))
    const dialog = within(screen.getByRole('dialog', { name: 'Ngoại lệ: Trẻ A' }))
    const note = dialog.getByRole('note')
    expect(note.textContent).toContain('PH báo vắng trễ lúc 07:35')
    expect(note.textContent).toContain('Sốt buổi sáng')
    expect(note.textContent).toContain('Báo sau giờ chốt, chưa trừ suất tự động.')
  })
})
