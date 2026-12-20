// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { PortionsPage } from './PortionsPage'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))
let cache: QueryClient
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks(); vi.useRealTimers() })
describe('Portion settlement cutoff', () => {
  it('enables admin settlement at cutoff without reopening the session and keeps teacher read-only', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-10-06T00:29:00Z'))
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
    const day = { id: 'meal', date: '2026-10-06', mealType: 'Bữa trưa', schoolYear: '2026-2027', cutoffAt: '2026-10-06T00:30:00Z', isSettled: false, isCancelled: false, cancellationReason: null }
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url.endsWith('/workflow') ? { items: [day], total: 1 } : { ...day, classes: [] } }))
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const renderPage = (roles: string[]) => render(<QueryClientProvider client={cache}><PortionsPage roles={roles} /></QueryClientProvider>)
    const admin = renderPage(['ADMIN'])
    await act(async () => { await vi.advanceTimersByTimeAsync(1) })
    fireEvent.click(screen.getByRole('button', { name: 'Xem / Quản lý' }))
    await act(async () => { await vi.advanceTimersByTimeAsync(1) })
    expect((screen.getByRole('button', { name: 'Chốt suất ăn' }) as HTMLButtonElement).disabled).toBe(true)
    await act(async () => { await vi.advanceTimersByTimeAsync(60_000) })
    expect((screen.getByRole('button', { name: 'Chốt suất ăn' }) as HTMLButtonElement).disabled).toBe(false)
    fireEvent.click(screen.getByRole('button', { name: 'Chốt suất ăn' }))
    expect(screen.getByRole('dialog', { name: 'Xác nhận chốt suất ăn' })).toBeTruthy()
    admin.unmount()
    renderPage(['TEACHER'])
    fireEvent.click(screen.getByRole('button', { name: 'Xem / Quản lý' }))
    await act(async () => { await vi.advanceTimersByTimeAsync(1) })
    expect(screen.queryByRole('button', { name: 'Chốt suất ăn' })).toBeNull()
  })
})

describe('Meal session creation', () => {
  it.each([
    ['Breakfast', 'Bữa sáng'],
    ['Lunch', 'Bữa trưa'],
    ['Snack', 'Bữa phụ'],
  ])('lets admin select %s and sends that type to the API', async (mealType, label) => {
    Object.defineProperties(HTMLDialogElement.prototype, {
      showModal: { configurable: true, value(this: HTMLDialogElement) { this.open = true } },
      close: { configurable: true, value(this: HTMLDialogElement) { this.open = false } },
    })
    const day = {
      id: 'new-meal', date: '2026-12-08', mealType, schoolYear: '2026-2027',
      cutoffAt: '2026-12-08T00:30:00Z', isSettled: false, isCancelled: false, cancellationReason: null,
    }
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/admin/academic-years'
      ? [{ code: '2026-2027', startDate: '2026-09-01', endDate: '2027-08-31' }]
      : { items: [], total: 0 } }))
    const post = vi.spyOn(api, 'post').mockImplementation(async () => ({ data: day }))
    cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
    render(<QueryClientProvider client={cache}><PortionsPage roles={['ADMIN']} /></QueryClientProvider>)

    fireEvent.click(screen.getByRole('button', { name: 'Tạo phiên ăn' }))
    const mealPicker = await screen.findByRole('combobox', { name: 'Phiên ăn' })
    expect((mealPicker as HTMLSelectElement).value).toBe('')
    expect(within(mealPicker).getAllByRole('option').map(option => option.textContent)).toEqual([
      'Chọn bữa ăn', 'Bữa sáng', 'Bữa trưa', 'Bữa phụ',
    ])
    fireEvent.change(mealPicker, { target: { value: mealType } })
    fireEvent.change(screen.getByLabelText('Ngày ăn'), { target: { value: '08/12/2026' } })
    await screen.findByRole('option', { name: '2026-2027' })
    fireEvent.change(screen.getByLabelText('Niên khóa'), { target: { value: '2026-2027' } })
    fireEvent.click(screen.getByRole('button', { name: 'Tạo phiên' }))

    await waitFor(() => expect(post).toHaveBeenCalledWith('/meal-days', {
      date: '2026-12-08', mealType, schoolYear: '2026-2027',
    }))
    expect((mealPicker as HTMLSelectElement).selectedOptions[0]?.textContent).toBe(label)
  })
})

describe('Pending amendments badge and deep link from attendance', () => {
  it('shows pendingAmendmentCount badge and Admin quick action button opening amendments tab', async () => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })

    const day = {
      id: 'meal-pending',
      date: '2026-10-06',
      mealType: 'Lunch',
      schoolYear: '2026-2027',
      cutoffAt: '2026-10-06T00:00:00Z',
      isSettled: true,
      isCancelled: false,
      cancellationReason: null,
      pendingAmendmentCount: 2,
    }
    const snapshot = { id: 's1', version: 1, count: 10, kitchenAdjustment: 0, students: [], decisions: [] }
    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url.endsWith('/workflow')) return { data: { items: [day], total: 1 } }
      if (url.endsWith('/portions')) {
        return { data: { ...day, classes: [{ classId: 'cls-1', className: 'M1', schoolYear: '2026-2027', studentIds: [], studentNames: [], absentStudentIds: [], isSettled: true, version: 1, originalCount: 10, count: 10, kitchenAdjustment: 0 }] } }
      }
      return {
        data: {
          className: 'M1',
          canRequest: false,
          original: snapshot,
          current: snapshot,
          hasOriginalSources: true,
          hasCompleteRoster: true,
          added: [],
          removed: [],
          candidates: [],
          candidateTotal: 0,
          items: [],
          total: 0,
        },
      }
    })

    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><PortionsPage roles={['ADMIN']} /></QueryClientProvider>)

    expect(await screen.findByText('2 chờ duyệt')).toBeTruthy()
    const quickBtn = screen.getByRole('button', { name: 'Xử lý điều chỉnh Bữa trưa ngày 06/10/2026' })
    fireEvent.click(quickBtn)

    const dialog = await screen.findByRole('dialog', { name: 'Bữa trưa · 06/10/2026' })
    expect(await within(dialog).findByText('Đối chiếu suất ăn')).toBeTruthy()
    expect(within(dialog).getByRole('button', { name: 'Điều chỉnh sau chốt' }).getAttribute('aria-pressed')).toBe('true')
  })

  it('opens directly from attendance deep-link hash with preselected tab, class, and student filter, then normalizes hash on close', async () => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })

    window.history.replaceState(null, '', '#/portions?mealId=meal-dl&date=2026-10-06&classId=cls-2&tab=exceptions&q=HS-09')
    const day = {
      id: 'meal-dl',
      date: '2026-10-06',
      mealType: 'Lunch',
      schoolYear: '2026-2027',
      cutoffAt: '2099-10-06T00:00:00Z',
      isSettled: false,
      isCancelled: false,
      cancellationReason: null,
      pendingAmendmentCount: 0,
    }
    const get = vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url.endsWith('/workflow')) return { data: { items: [day], total: 1 } }
      if (url.endsWith('/portions')) return { data: { ...day, classes: [] } }
      return {
        data: {
          items: [],
          total: 0,
          canEdit: true,
          isSettled: false,
          isCancelled: false,
          cancellationReason: null,
          cutoffAt: '2099-10-06T00:00:00Z',
          classes: [{ id: 'cls-1', name: 'M1' }, { id: 'cls-2', name: 'M2' }],
        },
      }
    })

    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><PortionsPage roles={['TEACHER']} /></QueryClientProvider>)

    const dialog = await screen.findByRole('dialog', { name: 'Bữa trưa · 06/10/2026' })
    expect(within(dialog).getByRole('button', { name: 'Nguồn / Ngoại lệ' }).getAttribute('aria-pressed')).toBe('true')
    await waitFor(() => expect(get).toHaveBeenCalledWith('/meal-days/meal-dl/decisions', {
      params: { search: 'HS-09', classId: 'cls-2', page: 1 },
    }))
    expect((within(dialog).getByPlaceholderText('Mã hoặc tên trẻ') as HTMLInputElement).value).toBe('HS-09')
    expect((within(dialog).getByLabelText('Lớp') as HTMLSelectElement).value).toBe('cls-2')

    fireEvent.click(within(dialog).getByRole('button', { name: 'Đóng cửa sổ' }))
    expect(window.location.hash).toBe('#/portions')
    window.history.replaceState(null, '', '/')
  })
})
