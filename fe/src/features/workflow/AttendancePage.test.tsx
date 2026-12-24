// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { toast } from 'sonner'
import { api } from '../../lib/api'
import { parsePortionsHashIntent, portionsHash } from '../../lib/navigation'
import { AttendancePage } from './AttendancePage'

vi.mock('sonner', () => ({ toast: { success: vi.fn(), error: vi.fn() }, Toaster: () => null }))

let cache: QueryClient
afterEach(() => {
  cleanup()
  cache?.clear()
  window.history.replaceState(null, '', '/')
  vi.useRealTimers()
  vi.restoreAllMocks()
  vi.clearAllMocks()
})

function renderAttendance(props: Parameters<typeof AttendancePage>[0] = {}) {
  cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(<QueryClientProvider client={cache}><AttendancePage {...props} /></QueryClientProvider>)
}

describe('AttendancePage', () => {
  it('marks attendance and saves via PUT /teacher/attendance with explicit non-mutation disclaimer', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-06T07:20:00+07:00'))

    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url === '/classes') return { data: [{ id: 'cls-1', name: 'Mầm 1', schoolYear: '2026-2027', studentCount: 2 }] }
      return {
        data: {
          classId: 'cls-1',
          className: 'Mầm 1',
          date: '2026-10-06',
          students: [
            { studentId: 's1', studentCode: 'HS-01', fullName: 'Nguyễn An', status: null, note: null, markedAt: null, dayAbsenceSummary: 'NONE', sessions: [] },
            { studentId: 's2', studentCode: 'HS-02', fullName: 'Trần Bình', status: 'PRESENT', note: '', markedAt: '2026-10-06T07:10:00+07:00', dayAbsenceSummary: 'NONE', sessions: [] },
          ],
        },
      }
    })
    const put = vi.spyOn(api, 'put').mockResolvedValue({ data: {} })

    renderAttendance({ roles: ['TEACHER'] })

    expect(await screen.findByText(/Điểm danh chỉ ghi nhận hiện diện thực tế của trẻ, không tự động thay đổi số suất ăn/)).toBeTruthy()
    const selectAn = await screen.findByLabelText('Điểm danh Nguyễn An')
    fireEvent.change(selectAn, { target: { value: 'LATE' } })
    fireEvent.change(screen.getByLabelText('Ghi chú Nguyễn An'), { target: { value: 'Đến muộn 10 phút' } })

    fireEvent.click(screen.getByRole('button', { name: 'Lưu điểm danh' }))
    await waitFor(() => expect(put).toHaveBeenCalledWith('/teacher/attendance', {
      classId: 'cls-1',
      date: '2026-10-06',
      records: [
        { studentId: 's1', status: 'LATE', note: 'Đến muộn 10 phút' },
        { studentId: 's2', status: 'PRESENT', note: null },
      ],
    }))
    expect(toast.success).toHaveBeenCalledWith('Đã lưu điểm danh lớp.')
  })

  it('keeps ADMIN in read-only mode without save or mark-all controls and never calls PUT', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-06T07:20:00+07:00'))

    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url === '/classes') return { data: [{ id: 'cls-1', name: 'Mầm 1', schoolYear: '2026-2027', studentCount: 1 }] }
      return {
        data: {
          classId: 'cls-1',
          className: 'Mầm 1',
          date: '2026-10-06',
          students: [
            { studentId: 's1', studentCode: 'HS-01', fullName: 'Nguyễn An', status: 'PRESENT', note: 'Đã ăn sáng ở nhà', markedAt: '2026-10-06T07:05:00+07:00', dayAbsenceSummary: 'NONE', sessions: [] },
          ],
        },
      }
    })
    const put = vi.spyOn(api, 'put')

    renderAttendance({ roles: ['ADMIN'] })

    const note = await screen.findByRole('note')
    expect(note.textContent).toContain('Chế độ chỉ xem (Quản trị viên)')
    const selectAn = (await screen.findByLabelText('Điểm danh Nguyễn An')) as HTMLSelectElement
    expect(screen.getByLabelText('Lớp học')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Đánh dấu cả lớp có mặt' })).toBeNull()
    expect(screen.queryByRole('button', { name: 'Lưu điểm danh' })).toBeNull()
    expect(selectAn.disabled).toBe(true)
    expect((screen.getByLabelText('Ghi chú Nguyễn An') as HTMLInputElement).disabled).toBe(true)
    expect(put).not.toHaveBeenCalled()
  })

  it('renders all reconciliation discrepancy cases and filters to discrepancy-only children', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-06T07:20:00+07:00'))

    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url === '/classes') return { data: [{ id: 'cls-1', name: 'Mầm 1', schoolYear: '2026-2027', studentCount: 5 }] }
      return {
        data: {
          classId: 'cls-1',
          className: 'Mầm 1',
          date: '2026-10-06',
          students: [
            {
              studentId: 's1',
              studentCode: 'HS-01',
              fullName: 'Bé Đúng Hạn',
              status: 'ABSENT',
              note: null,
              markedAt: '2026-10-06T07:10:00+07:00',
              dayAbsenceSummary: 'ALL_TIMELY',
              sessions: [{
                mealDayId: 'm1', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00',
                isSettled: true, isPreparationLocked: false, hasServing: false, willEat: false,
                parentAbsenceStatus: 'TIMELY', parentAbsenceReportedAt: '2026-10-05T20:00:00+07:00', discrepancy: 'NONE',
              }],
            },
            {
              studentId: 's2',
              studentCode: 'HS-02',
              fullName: 'Bé Báo Trễ',
              status: 'ABSENT',
              note: null,
              markedAt: '2026-10-06T07:10:00+07:00',
              dayAbsenceSummary: 'ALL_LATE',
              sessions: [{
                mealDayId: 'm1', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00',
                isSettled: true, isPreparationLocked: false, hasServing: false, willEat: true,
                parentAbsenceStatus: 'LATE', parentAbsenceReportedAt: '2026-10-06T07:15:00+07:00', discrepancy: 'ABSENT_LATE_REPORT_HAS_PORTION',
              }],
            },
            {
              studentId: 's3',
              studentCode: 'HS-03',
              fullName: 'Bé Không Báo',
              status: 'ABSENT',
              note: null,
              markedAt: '2026-10-06T07:10:00+07:00',
              dayAbsenceSummary: 'NONE',
              sessions: [{
                mealDayId: 'm1', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00',
                isSettled: true, isPreparationLocked: false, hasServing: false, willEat: true,
                parentAbsenceStatus: 'NONE', parentAbsenceReportedAt: null, discrepancy: 'ABSENT_UNREPORTED_HAS_PORTION',
              }],
            },
            {
              studentId: 's4',
              studentCode: 'HS-04',
              fullName: 'Bé Thiếu Suất',
              status: 'PRESENT',
              note: null,
              markedAt: '2026-10-06T07:10:00+07:00',
              dayAbsenceSummary: 'PARTIAL_LATE',
              sessions: [{
                mealDayId: 'm1', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00',
                isSettled: true, isPreparationLocked: false, hasServing: false, willEat: false,
                parentAbsenceStatus: 'CANCELLED_LATE', parentAbsenceReportedAt: '2026-10-06T07:12:00+07:00', discrepancy: 'PRESENT_WITHOUT_PORTION',
              }],
            },
          ],
        },
      }
    })

    renderAttendance({ roles: ['TEACHER'] })

    await screen.findByText('Bé Đúng Hạn')
    const stats = screen.getByLabelText('Tổng hợp điểm danh')
    expect(within(stats).getByText('Chênh lệch suất').closest('div')!.textContent).toContain('3')

    expect(screen.getByText('PH báo vắng đúng hạn (20:00)')).toBeTruthy()
    expect(screen.getByText('Khớp')).toBeTruthy()
    expect(screen.getByText('Vắng báo trễ · còn suất')).toBeTruthy()
    expect(screen.getByText('Vắng không báo · còn suất')).toBeTruthy()
    expect(screen.getByText('Có mặt · thiếu suất')).toBeTruthy()
    expect(screen.getByText('Hủy vắng sau giờ chốt')).toBeTruthy()

    fireEvent.click(screen.getByLabelText('Chỉ hiện trẻ có chênh lệch'))
    expect(screen.queryByText('Bé Đúng Hạn')).toBeNull()
    expect(screen.getByText('Bé Báo Trễ')).toBeTruthy()
    expect(screen.getByText('Bé Không Báo')).toBeTruthy()
    expect(screen.getByText('Bé Thiếu Suất')).toBeTruthy()
  })

  it('routes quick actions by session settlement and kitchen lock state', async () => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-10-06T06:45:00+07:00'))

    const onOpenPortions = vi.fn()
    vi.spyOn(api, 'get').mockImplementation(async url => {
      if (url === '/classes') return { data: [{ id: 'cls-1', name: 'Mầm 1', schoolYear: '2026-2027', studentCount: 1 }] }
      return {
        data: {
          classId: 'cls-1',
          className: 'Mầm 1',
          date: '2026-10-06',
          students: [{
            studentId: 's1',
            studentCode: 'HS-01',
            fullName: 'Nguyễn An',
            status: 'ABSENT',
            note: null,
            markedAt: '2026-10-06T06:40:00+07:00',
            dayAbsenceSummary: 'PARTIAL_LATE',
            sessions: [
              {
                mealDayId: 'meal-pre', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00',
                isSettled: false, isPreparationLocked: false, hasServing: false, willEat: true,
                parentAbsenceStatus: 'NONE', parentAbsenceReportedAt: null, discrepancy: 'ABSENT_UNREPORTED_HAS_PORTION',
              },
              {
                mealDayId: 'meal-amend', mealType: 'Breakfast', cutoffAt: '2026-10-05T21:00:00+07:00',
                isSettled: true, isPreparationLocked: false, hasServing: false, willEat: true,
                parentAbsenceStatus: 'LATE', parentAbsenceReportedAt: '2026-10-06T06:30:00+07:00', discrepancy: 'ABSENT_LATE_REPORT_HAS_PORTION',
              },
              {
                mealDayId: 'meal-locked', mealType: 'Snack', cutoffAt: '2026-10-05T21:00:00+07:00',
                isSettled: true, isPreparationLocked: true, hasServing: false, willEat: true,
                parentAbsenceStatus: 'LATE', parentAbsenceReportedAt: '2026-10-06T06:30:00+07:00', discrepancy: 'ABSENT_LATE_REPORT_HAS_PORTION',
              },
              {
                mealDayId: 'meal-served', mealType: 'Snack', cutoffAt: '2026-10-05T21:00:00+07:00',
                isSettled: true, isPreparationLocked: true, hasServing: true, willEat: true,
                parentAbsenceStatus: 'LATE', parentAbsenceReportedAt: '2026-10-06T06:30:00+07:00', discrepancy: 'ABSENT_LATE_REPORT_HAS_PORTION',
              },
            ],
          }],
        },
      }
    })

    renderAttendance({ roles: ['TEACHER'], onOpenPortions })

    const exceptionBtn = await screen.findByRole('button', { name: 'Ghi ngoại lệ' })
    fireEvent.click(exceptionBtn)
    expect(onOpenPortions).toHaveBeenCalledWith({
      mealId: 'meal-pre',
      date: '2026-10-06',
      classId: 'cls-1',
      tab: 'exceptions',
      q: 'HS-01',
    })

    const amendBtn = screen.getByRole('button', { name: 'Đề xuất điều chỉnh' })
    fireEvent.click(amendBtn)
    expect(onOpenPortions).toHaveBeenCalledWith({
      mealId: 'meal-amend',
      date: '2026-10-06',
      classId: 'cls-1',
      tab: 'amendments',
      q: 'HS-01',
    })

    expect(screen.getByText('Bếp đã khóa chế biến')).toBeTruthy()
    expect(screen.getByText('Đã ghi nhận phục vụ')).toBeTruthy()

    const generatedHash = portionsHash({ mealId: 'meal-pre', date: '2026-10-06', classId: 'cls-1', tab: 'exceptions', q: 'HS-01' })
    expect(parsePortionsHashIntent(generatedHash)).toEqual({
      mealId: 'meal-pre',
      date: '2026-10-06',
      classId: 'cls-1',
      tab: 'exceptions',
      q: 'HS-01',
    })
  })
})
