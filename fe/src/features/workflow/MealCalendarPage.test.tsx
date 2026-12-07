// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { MealCalendarPage } from './MealCalendarPage'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))

const year = '2026-2027'
const previewPath = `/admin/meal-calendar/${year}/preview`
const generatePath = `/admin/meal-calendar/${year}/generate`
const schedulePath = `/admin/meal-calendar/${year}/schedule`
let cache: QueryClient

beforeEach(() => {
  cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  Object.defineProperties(HTMLDialogElement.prototype, {
    showModal: { configurable: true, value(this: HTMLDialogElement) { this.open = true } },
    close: { configurable: true, value(this: HTMLDialogElement) { this.open = false } },
  })
})
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks() })

describe('Meal calendar session generation', () => {
  it('requires an explicit meal choice, then sends all three canonical codes for the weekly schedule', async () => {
    const get = vi.spyOn(api, 'get').mockImplementation(async path => ({ data: path === '/admin/academic-years'
      ? [{ code: year, startDate: '2026-09-01', endDate: '2027-08-31' }]
      : { schoolYear: year, startDate: '2026-09-01', endDate: '2027-08-31', from: '2026-12-08', to: '2027-08-31',
        revision: 0, weekdays: [], mealTypes: [], days: [] } }))
    const put = vi.spyOn(api, 'put').mockImplementation(async () => ({ data: { revision: 1 } }))

    render(<QueryClientProvider client={cache}><MealCalendarPage /></QueryClientProvider>)
    const user = userEvent.setup()
    await screen.findByRole('option', { name: year })
    await user.selectOptions(await screen.findByLabelText('Niên khóa'), year)
    await screen.findByRole('button', { name: 'Thiết lập lịch tuần' })
    await user.click(screen.getByRole('button', { name: 'Thiết lập lịch tuần' }))

    const dialog = within(await screen.findByRole('dialog', { name: 'Thiết lập lịch tuần' }))
    const breakfast = dialog.getByLabelText('Bữa sáng') as HTMLInputElement
    const lunch = dialog.getByLabelText('Bữa trưa') as HTMLInputElement
    const snack = dialog.getByLabelText('Bữa phụ') as HTMLInputElement
    const saveButton = dialog.getByRole('button', { name: 'Lưu lịch' }) as HTMLButtonElement
    expect(breakfast.checked).toBe(false)
    expect(lunch.checked).toBe(false)
    expect(snack.checked).toBe(false)
    expect(saveButton.disabled).toBe(true)
    await user.click(breakfast)
    await user.click(lunch)
    await user.click(snack)
    expect(breakfast.checked).toBe(true)
    expect(lunch.checked).toBe(true)
    expect(snack.checked).toBe(true)
    await user.type(dialog.getByLabelText('Lý do'), 'Thiết lập đủ ba bữa trong tuần')
    await user.click(dialog.getByRole('button', { name: 'Lưu lịch' }))

    await waitFor(() => expect(put).toHaveBeenCalledWith(schedulePath, {
      weekdays: [1, 2, 3, 4, 5], mealTypes: ['Breakfast', 'Lunch', 'Snack'],
      expectedRevision: 0, reason: 'Thiết lập đủ ba bữa trong tuần',
    }))
    expect(get).toHaveBeenCalledWith(`/admin/meal-calendar/${year}`, { params: {} })
  })

  it('previews and generates the three canonical meal sessions with Vietnamese labels', async () => {
    const get = vi.spyOn(api, 'get').mockImplementation(async path => ({ data: path === '/admin/academic-years'
      ? [{ code: year, startDate: '2026-09-01', endDate: '2027-08-31' }]
      : { schoolYear: year, startDate: '2026-09-01', endDate: '2027-08-31', from: '2026-12-08', to: '2026-12-08',
        revision: 4, weekdays: [1, 2, 3, 4, 5], mealTypes: ['Breakfast', 'Lunch', 'Snack'], days: [] } }))
    const post = vi.spyOn(api, 'post').mockImplementation(async path => ({ data: path === previewPath
      ? { previewToken: 'preview-token', createCount: 3, restoreCount: 0, existingCount: 0, items: [
          { date: '2026-12-08', mealType: 'Breakfast', action: 'CREATE' },
          { date: '2026-12-08', mealType: 'Lunch', action: 'CREATE' },
          { date: '2026-12-08', mealType: 'Snack', action: 'CREATE' },
        ] }
      : { created: 3, restored: 0, existing: 0 } }))

    render(<QueryClientProvider client={cache}><MealCalendarPage /></QueryClientProvider>)
    const user = userEvent.setup()
    await screen.findByRole('option', { name: year })
    await user.selectOptions(await screen.findByLabelText('Niên khóa'), year)
    await screen.findByText(/Bữa sáng, Bữa trưa, Bữa phụ/)
    fireEvent.click(screen.getByRole('button', { name: 'Tạo lịch hàng loạt' }))

    const dialog = within(await screen.findByRole('dialog', { name: `Xem trước · ${year}` }))
    expect(await dialog.findByText('Bữa sáng')).toBeTruthy()
    expect(dialog.getByText('Bữa trưa')).toBeTruthy()
    expect(dialog.getByText('Bữa phụ')).toBeTruthy()
    expect(post).toHaveBeenNthCalledWith(1, previewPath, {
      from: '2026-12-08', to: '2026-12-08', expectedRevision: 4,
    })

    fireEvent.click(dialog.getByRole('button', { name: 'Xác nhận tạo lịch' }))
    await waitFor(() => expect(post).toHaveBeenNthCalledWith(2, generatePath, {
      from: '2026-12-08', to: '2026-12-08', expectedRevision: 4, previewToken: 'preview-token',
    }))
    expect(get).toHaveBeenCalledWith(`/admin/meal-calendar/${year}`, { params: {} })
  })
})
