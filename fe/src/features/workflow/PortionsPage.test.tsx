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
