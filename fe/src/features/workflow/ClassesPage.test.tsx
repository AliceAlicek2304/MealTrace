// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { ClassesPage } from './ClassesPage'

let cache: QueryClient
beforeEach(() => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
})
afterEach(() => { cleanup(); cache.clear(); vi.restoreAllMocks() })

describe('Teacher registration and notifications', () => {
  it('preselects the active school year and blocks class creation while years are unavailable', async () => {
    const currentYear = Number(new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date()).slice(0, 4))
    const currentYearCode = `${currentYear}-${currentYear + 1}`
    let resolveYears: ((value: { data: { code: string; startDate: string | null; endDate: string | null }[] }) => void) | undefined
    const get = vi.spyOn(api, 'get').mockImplementation(url => {
      if (url === '/admin/academic-years') return new Promise(resolve => { resolveYears = resolve })
      if (url === '/notifications/settings') return Promise.resolve({ data: { enabled: false } })
      if (url === '/admin/classes') return Promise.resolve({ data: { items: [], total: 0 } })
      return Promise.resolve({ data: { items: [], total: 0 } })
    })
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><ClassesPage /></QueryClientProvider>)
    fireEvent.click(screen.getByRole('button', { name: 'Lớp' }))
    const createButton = screen.getByRole('button', { name: 'Tạo lớp' })
    expect((createButton as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText('Đang tải danh sách năm học…')).toBeTruthy()
    await waitFor(() => expect(resolveYears).toBeDefined())
    resolveYears!({ data: [
      { code: currentYearCode, startDate: `${currentYear}-01-01`, endDate: `${currentYear + 1}-12-31` },
    ] })
    await waitFor(() => expect((createButton as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(createButton)
    expect((await screen.findByLabelText('Niên khóa') as HTMLSelectElement).value).toBe(currentYearCode)
    fireEvent.change(screen.getByLabelText('Tên lớp'), { target: { value: 'Lớp A' } })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu lớp' }))
    await waitFor(() => expect(post).toHaveBeenCalledWith('/classes', { name: 'Lớp A', schoolYear: currentYearCode }))
    expect(get).toHaveBeenCalledWith('/admin/academic-years')
  })

  it('saves a child without parent contact and allows linking later', async () => {
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/notifications/settings'
      ? { enabled: true, channel: 'WhatsApp', templateOnly: false }
      : url === '/classes' ? [{ id: 'class-a', name: 'M1', schoolYear: '2026-2027' }] : { items: [], total: 0 } }))
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { id: 'child-a', fullName: 'Nguyễn An', classId: 'class-a' } })
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><ClassesPage isAdmin={false} /></QueryClientProvider>)
    await screen.findByRole('option', { name: 'M1' }, { timeout: 5000 })
    fireEvent.change(screen.getByLabelText('Lọc lớp hiện tại / lớp cuối'), { target: { value: 'class-a' } })
    fireEvent.click(screen.getByRole('button', { name: 'Thêm trẻ' }))
    fireEvent.change(screen.getByLabelText('Lớp'), { target: { value: 'class-a' } })
    fireEvent.change(screen.getByLabelText('Họ tên trẻ'), { target: { value: 'Nguyễn An' } })
    fireEvent.click(screen.getByRole('button', { name: 'Lưu trẻ' }))
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Lưu trẻ' })).toBeNull())
    expect(post).toHaveBeenCalledTimes(1)
    expect(post).toHaveBeenCalledWith('/students', expect.objectContaining({ fullName: 'Nguyễn An', classId: 'class-a' }))
    expect(screen.queryByLabelText('SĐT phụ huynh')).toBeNull()
  })

  it('loads assigned classes without accessing admin scope options', async () => {
    const get = vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/classes' ? [{ id: 'class-a', name: 'M1', schoolYear: '2026-2027' }] : { items: [], total: 0 } }))
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><ClassesPage isAdmin={false} /></QueryClientProvider>)
    await screen.findByRole('option', { name: 'M1' })
    fireEvent.change(screen.getByLabelText('Lọc lớp hiện tại / lớp cuối'), { target: { value: 'class-a' } })
    await waitFor(() => expect(get).toHaveBeenCalledWith('/students/search', expect.objectContaining({ params: expect.objectContaining({ classId: 'class-a' }) })))
    expect(get.mock.calls.some(([url]) => url === '/admin/scope-options')).toBe(false)
    expect(screen.queryByRole('button', { name: 'Tạo lớp' })).toBeNull()
  })

  it('preserves account credentials and shows notification failure separately from successful linking', async () => {
    vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/notifications/settings' ? { enabled: true, channel: 'WhatsApp — Vonage ưu tiên, Twilio dự phòng', templateOnly: true } : url === '/classes' ? [{ id: 'class-a', name: 'M1', schoolYear: '2026-2027' }] : { items: [{ id: 'child-a', studentCode: 'HS-A', fullName: 'Trẻ A', className: 'M1', isActive: true, parents: [] }], total: 1 } }))
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { created: true, phoneNumber: '0901234567', temporaryPassword: 'Fake!Password9', notification: { status: 'UNKNOWN', message: 'Vonage ưu tiên, Twilio dự phòng; sandbox nội bộ.', providerMessageId: null } } })
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    render(<QueryClientProvider client={cache}><ClassesPage isAdmin={false} /></QueryClientProvider>)
    await screen.findByRole('option', { name: 'M1' })
    fireEvent.change(screen.getByLabelText('Lọc lớp hiện tại / lớp cuối'), { target: { value: 'class-a' } })
    fireEvent.click(await screen.findByRole('button', { name: 'Liên kết phụ huynh Trẻ A' }))
    fireEvent.change(screen.getByLabelText('SĐT phụ huynh'), { target: { value: '0901234567' } })
    fireEvent.change(screen.getByLabelText('Họ tên nếu tạo mới'), { target: { value: 'Parent A' } })
    fireEvent.click(screen.getByRole('checkbox', { name: /Gửi hướng dẫn đăng nhập qua WhatsApp/ }))
    fireEvent.click(screen.getByRole('button', { name: 'Liên kết' }))
    await screen.findByText(/Hồ sơ đã lưu; chưa xác định được kết quả gửi tin/)
    expect(screen.queryByText(/Vonage ưu tiên|Twilio dự phòng|sandbox/)).toBeNull()
    expect(screen.getByText('Fake!Password9')).toBeTruthy()
    expect(post).toHaveBeenCalledWith('/admin/students/child-a/parents', { phoneNumber: '0901234567', fullName: 'Parent A', sendRegistrationNotification: true })
  })
})
