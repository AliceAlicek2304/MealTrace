// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, expect, it, vi } from 'vitest'
import { toast } from 'sonner'
import { api } from '../../lib/api'
import { schoolDate, schoolToday } from '../../lib/schoolTime'
import { AbsencesPage } from './AbsencesPage'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))
let cache: QueryClient
afterEach(() => { cleanup(); cache?.clear(); vi.useRealTimers(); vi.restoreAllMocks(); vi.clearAllMocks() })

function setupDialogMock() {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
}

it('confirms that cutoff sessions retain their settled portions after a report', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
  const today = schoolToday()
  const child = { studentId: 'child', fullName: 'Nguyễn An', className: 'A3', schoolYear: '2026-2027', yearStartDate: today, yearEndDate: '2027-05-31', unavailableMealDates: [] }
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/parent/students' ? [child] : url === '/academic-years' ? [] : { items: [], total: 0, students: [] } }))
  const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)
  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await dialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(dialog.getByLabelText('Trẻ'), { target: { value: 'child' } })
  fireEvent.change(dialog.getByLabelText('Lý do'), { target: { value: 'Gia đình có việc' } })
  fireEvent.click(dialog.getByRole('button', { name: 'Gửi đăng ký' }))
  await waitFor(() => expect(post).toHaveBeenCalledWith('/parent/absences', {
    studentId: 'child', fromDate: today, toDate: today, reason: 'Gia đình có việc',
  }))
  expect(toast.success).toHaveBeenCalledWith('Đã lưu đăng ký. Phiên đã qua giờ chốt giữ nguyên số suất; phiên chưa chốt sẽ áp dụng thay đổi.')
})

it('retries loading children inside the open form without losing the reason', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
  let offline = true
  vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url === '/parent/students') {
      if (offline) throw new Error('offline')
      return { data: [{ studentId: 'child', fullName: 'Nguyễn An', className: 'A3', schoolYear: '2026-2027', yearStartDate: schoolToday(), yearEndDate: '2027-05-31' }] }
    }
    return { data: url === '/academic-years' ? [] : { items: [], total: 0, students: [] } }
  })
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)
  fireEvent.click(screen.getByRole('button', { name: 'Đăng ký không ăn' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  fireEvent.change(dialog.getByLabelText('Lý do'), { target: { value: 'Gia đình có việc' } })
  const retry = await dialog.findByRole('button', { name: 'Thử lại danh sách trẻ' })
  offline = false
  fireEvent.click(retry)
  await dialog.findByRole('option', { name: 'Nguyễn An · A3' })
  expect((dialog.getByLabelText('Lý do') as HTMLTextAreaElement).value).toBe('Gia đình có việc')
})

it('prevents submitting a closed school day while allowing a period with another serving day', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', '') } })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open') } })
  const today = schoolToday()
  const tomorrow = new Date(Date.parse(`${today}T00:00:00Z`) + 86400000).toISOString().slice(0, 10)
  const child = { studentId: 'child', fullName: 'Nguyễn An', className: 'A3', schoolYear: '2026-2027', yearStartDate: today, yearEndDate: tomorrow, unavailableMealDates: [today] }
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/parent/students' ? [child] : url === '/academic-years' ? [{ code: child.schoolYear, startDate: today, endDate: tomorrow }] : { items: [], total: 0, students: [] } }))
  const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)
  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await dialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(dialog.getByLabelText('Trẻ'), { target: { value: 'child' } })
  expect((dialog.getByRole('button', { name: 'Gửi đăng ký' }) as HTMLButtonElement).disabled).toBe(true)
  expect(dialog.getByRole('status').textContent).toContain('Nhà trường không phục vụ ăn')
  fireEvent.submit(dialog.getByLabelText('Lý do').closest('form')!)
  expect(post).not.toHaveBeenCalled()
  fireEvent.change(dialog.getByLabelText('Đến ngày'), { target: { value: schoolDate(tomorrow) } })
  expect((dialog.getByRole('button', { name: 'Gửi đăng ký' }) as HTMLButtonElement).disabled).toBe(false)
  expect(dialog.queryByRole('status')).toBeNull()
})

it('shows PARTIAL_LATE warning at 06:30+07:00 and allows submitting ALL_LATE report at 08:30+07:00', async () => {
  setupDialogMock()
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2026-10-06T06:30:00+07:00'))

  const today = schoolToday()
  const child = { studentId: 'child', fullName: 'Nguyễn An', className: 'A3', schoolYear: '2026-2027', yearStartDate: today, yearEndDate: '2027-05-31', unavailableMealDates: [] }
  vi.spyOn(api, 'get').mockImplementation(async url => ({ data: url === '/parent/students' ? [child] : url === '/academic-years' ? [] : { items: [], total: 0, students: [] } }))
  const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { id: 'abs-late', affectedSessions: [] } })
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })

  const view = render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)
  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  let dialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await dialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(dialog.getByLabelText('Trẻ'), { target: { value: 'child' } })

  const partialAlert = dialog.getByRole('alert')
  expect(partialAlert.textContent).toContain('Bữa sáng ngày 06/10/2026 (chốt 21:00)')
  expect(partialAlert.textContent).toContain('vẫn giữ nguyên suất ăn')
  expect(partialAlert.textContent).toContain('2 bữa đúng hạn')
  expect(dialog.queryByRole('status')).toBeNull()

  fireEvent.click(dialog.getByRole('button', { name: 'Đóng cửa sổ' }))
  view.unmount()

  vi.setSystemTime(new Date('2026-10-06T08:30:00+07:00'))
  cache.clear()
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)
  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  dialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await dialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(dialog.getByLabelText('Trẻ'), { target: { value: 'child' } })

  const allLateAlert = dialog.getByRole('alert')
  expect(allLateAlert.textContent).toContain('Tất cả các bữa trong khoảng đã qua giờ chốt (3 bữa)')
  expect(allLateAlert.textContent).toContain('không tự trừ suất')
  const submitButton = dialog.getByRole('button', { name: 'Gửi đăng ký' }) as HTMLButtonElement
  expect(submitButton.disabled).toBe(false)

  fireEvent.change(dialog.getByLabelText('Lý do'), { target: { value: 'Nghỉ ốm đột xuất' } })
  fireEvent.click(submitButton)
  await waitFor(() => expect(post).toHaveBeenCalledWith('/parent/absences', {
    studentId: 'child', fromDate: '2026-10-06', toDate: '2026-10-06', reason: 'Nghỉ ốm đột xuất',
  }))
})

it('renders affectedSessions breakdown after create and replace distinguishing timely and late sessions', async () => {
  setupDialogMock()
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2026-10-06T06:30:00+07:00'))

  const child = { studentId: 'child', fullName: 'Nguyễn An', className: 'A3', schoolYear: '2026-2027', yearStartDate: '2026-09-01', yearEndDate: '2027-05-31', unavailableMealDates: [] }
  const existingRow = {
    id: 'abs-1',
    studentId: 'child',
    studentName: 'Nguyễn An',
    fromDate: '2026-10-06',
    toDate: '2026-10-06',
    reason: 'Xin nghỉ sáng',
    reportedAt: '2026-10-06T06:00:00+07:00',
    cancelledAt: null,
    schoolYear: '2026-2027',
  }
  vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url === '/parent/students') return { data: [child] }
    if (url === '/academic-years') return { data: [{ code: '2026-2027', startDate: '2026-09-01', endDate: '2027-05-31' }] }
    return { data: { items: [existingRow], total: 1, students: [{ studentId: 'child', name: 'Nguyễn An' }] } }
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async url => {
    if (url === '/parent/absences') {
      return {
        data: {
          id: 'abs-created-uuid',
          affectedSessions: [
            { mealDayId: 'meal-uuid-1', date: '2026-10-06', mealType: 'Breakfast', cutoffAt: '2026-10-05T21:00:00+07:00', impact: 'LATE_AFTER_CUTOFF' },
            { mealDayId: 'meal-uuid-2', date: '2026-10-06', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00', impact: 'APPLIED_BEFORE_CUTOFF' },
          ],
        },
      }
    }
    return {
      data: {
        id: 'abs-replaced-uuid',
        replacedId: 'abs-1',
        affectedSessions: [
          { mealDayId: 'meal-uuid-3', date: '2026-10-07', mealType: 'Lunch', cutoffAt: '2026-10-07T07:00:00+07:00', impact: 'APPLIED_BEFORE_CUTOFF' },
        ],
      },
    }
  })

  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)

  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  const createDialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await createDialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(createDialog.getByLabelText('Trẻ'), { target: { value: 'child' } })
  fireEvent.change(createDialog.getByLabelText('Lý do'), { target: { value: 'Khám răng' } })
  fireEvent.click(createDialog.getByRole('button', { name: 'Gửi đăng ký' }))

  const impactSection = await screen.findByRole('region', { name: 'Kết quả áp dụng đăng ký không ăn' })
  expect(impactSection.textContent).toContain('1 bữa đúng hạn đã trừ suất · 1 bữa trễ giờ chốt vẫn giữ suất')
  expect(impactSection.textContent).toContain('Bữa sáng · 06/10/2026')
  expect(impactSection.textContent).toContain('Trễ giờ chốt · Vẫn giữ suất')
  expect(impactSection.textContent).toContain('Liên hệ giáo viên nếu cần hỗ trợ')
  expect(impactSection.textContent).toContain('Bữa trưa · 06/10/2026')
  expect(impactSection.textContent).toContain('Đúng hạn · Đã trừ suất')
  expect(impactSection.textContent).not.toContain('meal-uuid-1')

  fireEvent.click(await screen.findByRole('button', { name: 'Sửa' }))
  const editDialog = within(screen.getByRole('dialog', { name: 'Cập nhật: Nguyễn An' }))
  expect(editDialog.getByRole('alert').textContent).toContain('Bữa sáng ngày 06/10/2026 (chốt 21:00)')
  fireEvent.change(editDialog.getByLabelText('Đến ngày'), { target: { value: '07/10/2026' } })
  fireEvent.change(editDialog.getByLabelText('Lý do'), { target: { value: 'Về quê 2 ngày' } })
  fireEvent.click(editDialog.getByRole('button', { name: 'Lưu cập nhật' }))

  await waitFor(() => expect(post).toHaveBeenCalledWith('/parent/absences/abs-1/replace', {
    studentId: 'child', fromDate: '2026-10-06', toDate: '2026-10-07', reason: 'Về quê 2 ngày',
  }))

  const updatedImpact = await screen.findByRole('region', { name: 'Kết quả áp dụng đăng ký không ăn' })
  expect(updatedImpact.textContent).toContain('Kết quả cập nhật đăng ký · Nguyễn An')
  expect(updatedImpact.textContent).toContain('Bữa trưa · 07/10/2026')
  expect(updatedImpact.textContent).toContain('Đúng hạn · Đã trừ suất')

  fireEvent.click(within(updatedImpact).getByRole('button', { name: 'Đóng thông báo' }))
  expect(screen.queryByRole('region', { name: 'Kết quả áp dụng đăng ký không ăn' })).toBeNull()
})

it('shows multi-day summary in create modal and separates kept vs restored sessions in cancel modal', async () => {
  setupDialogMock()
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(new Date('2026-10-06T08:30:00+07:00'))

  const child = {
    studentId: 'child',
    fullName: 'Nguyễn An',
    className: 'A3',
    schoolYear: '2026-2027',
    yearStartDate: '2026-09-01',
    yearEndDate: '2027-05-31',
    unavailableMealDates: ['2026-10-07'],
  }
  const multiRow = {
    id: 'abs-multi',
    studentId: 'child',
    studentName: 'Nguyễn An',
    fromDate: '2026-10-06',
    toDate: '2026-10-08',
    reason: 'Về quê cuối tuần',
    reportedAt: '2026-10-06T08:00:00+07:00',
    cancelledAt: null,
    schoolYear: '2026-2027',
  }
  vi.spyOn(api, 'get').mockImplementation(async url => {
    if (url === '/parent/students') return { data: [child] }
    if (url === '/academic-years') return { data: [{ code: '2026-2027', startDate: '2026-09-01', endDate: '2027-05-31' }] }
    return { data: { items: [multiRow], total: 1, students: [{ studentId: 'child', name: 'Nguyễn An' }] } }
  })
  const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })

  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(<QueryClientProvider client={cache}><AbsencesPage /></QueryClientProvider>)

  fireEvent.click(await screen.findByRole('button', { name: 'Đăng ký không ăn' }))
  const createDialog = within(screen.getByRole('dialog', { name: 'Đăng ký không ăn' }))
  await createDialog.findByRole('option', { name: 'Nguyễn An · A3' })
  fireEvent.change(createDialog.getByLabelText('Trẻ'), { target: { value: 'child' } })
  fireEvent.change(createDialog.getByLabelText('Đến ngày'), { target: { value: '08/10/2026' } })

  expect(createDialog.getByText(/Khoảng 3 ngày · 2 ngày có phục vụ bữa ăn \(6 bữa\)/)).toBeTruthy()
  expect(createDialog.getByRole('alert').textContent).toContain('Có 3 bữa đã qua giờ chốt')
  expect(createDialog.getByRole('alert').textContent).toContain('3 bữa đúng hạn')
  fireEvent.click(createDialog.getByRole('button', { name: 'Đóng cửa sổ' }))

  fireEvent.click(await screen.findByRole('button', { name: 'Hủy / Ăn lại' }))
  const cancelDialog = within(screen.getByRole('dialog', { name: 'Hủy đăng ký: Nguyễn An' }))
  expect(cancelDialog.getByText(/Khoảng hủy gồm 3 ngày \(06\/10\/2026 – 08\/10\/2026\)/)).toBeTruthy()
  expect(cancelDialog.getByRole('alert').textContent).toContain('Những bữa đã qua giờ chốt vẫn giữ nguyên suất đã chốt')
  expect(cancelDialog.getByRole('alert').textContent).toContain('Nếu trẻ đi học lại, hãy báo giáo viên')
  expect(cancelDialog.getByText(/3 bữa chưa qua giờ chốt sẽ được khôi phục suất ăn tự động/)).toBeTruthy()

  fireEvent.click(cancelDialog.getByRole('button', { name: 'Xác nhận hủy' }))
  await waitFor(() => expect(post).toHaveBeenCalledWith('/parent/absences/abs-multi/cancel'))
})
