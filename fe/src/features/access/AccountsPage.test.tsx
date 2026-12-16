// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { AxiosError } from 'axios'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api } from '../../lib/api'
import { AccountsPage } from './AccountsPage'
import { ScopePicker } from './ScopePicker'
import type { SchoolUser } from './model'

const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn() }))
vi.mock('sonner', () => ({
  toast: toastMock,
  Toaster: () => null,
}))

const page1Classes = [
  { id: 'c1', name: 'Mầm 1 · 2026-2027' },
  { id: 'c2', name: 'Chồi 1 · 2026-2027' },
]
const page2Classes = [
  { id: 'c26', name: 'Lá 1 · 2026-2027' },
]
const allClasses = [...page1Classes, ...page2Classes]

const sampleUsers: SchoolUser[] = [
  {
    id: 'u-teacher',
    fullName: 'Cô Lan Anh',
    email: 'lananh@school.edu.vn',
    phoneNumber: '0901111222',
    roles: ['TEACHER'],
    status: 'ACTIVE',
    classIds: ['c1'],
    studentIds: [],
    inspectorAccessUntil: null,
  },
  {
    id: 'u-admin',
    fullName: 'Thầy Minh Đức',
    email: 'duc@school.edu.vn',
    phoneNumber: '0903333444',
    roles: ['ADMIN'],
    status: 'ACTIVE',
    classIds: [],
    studentIds: [],
    inspectorAccessUntil: null,
  },
]

let cache: QueryClient

function mountAccounts() {
  cache = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  render(
    <QueryClientProvider client={cache}>
      <AccountsPage />
    </QueryClientProvider>,
  )
}

function mockScopeHandler(params: Record<string, unknown> | undefined) {
  const classPage = Number(params?.classPage ?? 1)
  const selectedIds = String(params?.selectedClassIds ?? '')
    .split(',')
    .map(s => s.trim())
    .filter(Boolean)
  const search = String(params?.search ?? '').trim().toLowerCase()
  const baseClasses = classPage === 2 ? page2Classes : page1Classes
  const classes = search ? allClasses.filter(c => c.name.toLowerCase().includes(search)) : baseClasses
  return {
    classes,
    students: [{ id: 's1', name: 'Bé Bảo An (HS-001)', classId: 'c1' }],
    selectedClasses: allClasses.filter(c => selectedIds.includes(c.id)),
    selectedStudents: [],
    classTotal: 30,
    studentTotal: 1,
    pageSize: 25,
  }
}

beforeEach(() => {
  toastMock.success.mockClear()
  toastMock.error.mockClear()
  Object.defineProperties(HTMLDialogElement.prototype, {
    showModal: { configurable: true, value(this: HTMLDialogElement) { this.setAttribute('open', '') } },
    close: { configurable: true, value(this: HTMLDialogElement) { this.removeAttribute('open') } },
  })
})

afterEach(() => {
  cleanup()
  cache?.clear()
  vi.restoreAllMocks()
})

describe('AccountsPage, UserForm & ScopePicker', () => {
  it('filters accounts by search, role ClaySelect, and class ClassPicker', async () => {
    const get = vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === '/admin/users') return { data: { items: sampleUsers, total: 2, page: 1, pageSize: 25 } }
      if (path === '/admin/scope-options') return { data: mockScopeHandler(config?.params as Record<string, unknown>) }
      throw new Error(path)
    })

    mountAccounts()
    expect(await screen.findByText('Cô Lan Anh')).toBeTruthy()
    expect(screen.getByText('Lớp: Mầm 1 · 2026-2027')).toBeTruthy()

    // Open FilterPanel
    fireEvent.click(screen.getByRole('button', { name: /Tìm kiếm & bộ lọc/ }))

    // Search filter (debounced)
    fireEvent.change(screen.getByLabelText('Tìm tài khoản'), { target: { value: 'Lan Anh' } })
    await waitFor(() =>
      expect(get).toHaveBeenCalledWith('/admin/users', {
        params: expect.objectContaining({ page: 1, pageSize: 25, search: 'Lan Anh' }),
      }),
    )

    // Role filter via ClaySelect
    fireEvent.click(screen.getByRole('button', { name: 'Lọc theo vai trò' }))
    fireEvent.click(screen.getByRole('option', { name: 'Giáo viên chủ nhiệm' }))
    await waitFor(() =>
      expect(get).toHaveBeenCalledWith('/admin/users', {
        params: expect.objectContaining({ page: 1, role: 'TEACHER', search: 'Lan Anh' }),
      }),
    )

    // Class filter via ClassPicker
    fireEvent.change(screen.getByLabelText('Lớp giáo viên phụ trách'), { target: { value: 'c1' } })
    await waitFor(() =>
      expect(get).toHaveBeenCalledWith('/admin/users', {
        params: expect.objectContaining({ page: 1, classId: 'c1', role: 'TEACHER', search: 'Lan Anh' }),
      }),
    )
  })

  it('creates an account with multi-page ScopePicker selections and resets password', async () => {
    let users = [...sampleUsers]
    vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === '/admin/users') return { data: { items: users, total: users.length, page: 1, pageSize: 25 } }
      if (path === '/admin/scope-options') return { data: mockScopeHandler(config?.params as Record<string, unknown>) }
      throw new Error(path)
    })
    const post = vi.spyOn(api, 'post').mockImplementation(async (path, body) => {
      if (path === '/admin/users') {
        const created: SchoolUser = { ...(body as Omit<SchoolUser, 'id'>), id: 'u-new' }
        users = [created, ...users]
        return { data: { user: created, temporaryPassword: 'TempPass!2026' } }
      }
      if (path === '/admin/users/u-teacher/reset-password') {
        return {
          data: {
            userId: 'u-teacher',
            fullName: 'Cô Lan Anh',
            phoneNumber: '0901111222',
            email: 'lananh@school.edu.vn',
            temporaryPassword: 'ResetPass!999',
            isActive: true,
          },
        }
      }
      throw new Error(path)
    })

    mountAccounts()
    await screen.findByText('Cô Lan Anh')

    // Create account
    fireEvent.click(screen.getByRole('button', { name: 'Thêm tài khoản' }))
    const createDialog = within(screen.getByRole('dialog', { name: 'Thêm tài khoản mới' }))
    fireEvent.change(createDialog.getByPlaceholderText('Nguyễn Văn A'), { target: { value: 'Cô Thu Hà' } })
    fireEvent.change(createDialog.getByPlaceholderText('0901234567'), { target: { value: '0905556667' } })

    // Select TEACHER role and pick classes across page 1 and page 2
    fireEvent.click(createDialog.getByLabelText('Giáo viên chủ nhiệm'))
    const mam1Checkbox = await createDialog.findByRole('checkbox', { name: 'Mầm 1 · 2026-2027' })
    fireEvent.click(mam1Checkbox)
    expect(createDialog.getByText('Đã chọn: 1')).toBeTruthy()

    // Wait for ScopePicker query with selected='c1' to settle before clicking 'Sau'
    await waitFor(() => expect((createDialog.getByRole('button', { name: 'Sau' }) as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(createDialog.getByRole('button', { name: 'Sau' }))
    const la1Checkbox = await createDialog.findByRole('checkbox', { name: 'Lá 1 · 2026-2027' })
    fireEvent.click(la1Checkbox)
    expect(createDialog.getByText('Đã chọn: 2')).toBeTruthy()
    expect(((await createDialog.findByRole('checkbox', { name: 'Mầm 1 · 2026-2027' })) as HTMLInputElement).checked).toBe(true)
    expect(((await createDialog.findByRole('checkbox', { name: 'Lá 1 · 2026-2027' })) as HTMLInputElement).checked).toBe(true)

    fireEvent.click(createDialog.getByRole('button', { name: 'Tạo tài khoản' }))
    await waitFor(() =>
      expect(post).toHaveBeenCalledWith(
        '/admin/users',
        expect.objectContaining({
          fullName: 'Cô Thu Hà',
          phoneNumber: '0905556667',
          roles: ['TEACHER'],
          classIds: ['c1', 'c26'],
        }),
      ),
    )

    // Temporary password modal appears once, then can be dismissed
    const credDialog = within(await screen.findByRole('dialog', { name: 'Thông tin đăng nhập' }))
    expect(credDialog.getByText('TempPass!2026')).toBeTruthy()
    fireEvent.click(credDialog.getByRole('button', { name: 'Đã lưu, ẩn mật khẩu' }))
    expect(screen.queryByRole('dialog', { name: 'Thông tin đăng nhập' })).toBeNull()

    // Reset password flow
    fireEvent.click(screen.getByRole('button', { name: 'Đặt lại mật khẩu Cô Lan Anh' }))
    const resetDialog = within(screen.getByRole('dialog', { name: 'Đặt lại mật khẩu: Cô Lan Anh' }))
    const confirmResetBtn = resetDialog.getByRole('button', { name: 'Cấp mật khẩu tạm mới' }) as HTMLButtonElement
    expect(confirmResetBtn.disabled).toBe(true)
    fireEvent.change(resetDialog.getByLabelText('Lý do'), { target: { value: 'Quên mật khẩu, đã xác minh' } })
    expect(confirmResetBtn.disabled).toBe(false)
    fireEvent.click(confirmResetBtn)

    await waitFor(() =>
      expect(post).toHaveBeenCalledWith('/admin/users/u-teacher/reset-password', {
        reason: 'Quên mật khẩu, đã xác minh',
      }),
    )
    const resetCredDialog = within(await screen.findByRole('dialog', { name: 'Thông tin đăng nhập' }))
    expect(resetCredDialog.getByText('ResetPass!999')).toBeTruthy()
  })

  it('edits an account and rolls back optimistic UI while preserving unsaved form state on API error', async () => {
    vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === '/admin/users') return { data: { items: sampleUsers, total: 2, page: 1, pageSize: 25 } }
      if (path === '/admin/scope-options') return { data: mockScopeHandler(config?.params as Record<string, unknown>) }
      throw new Error(path)
    })

    const serverError = new AxiosError('Conflict')
    serverError.response = { status: 409, data: { message: 'Số điện thoại đã tồn tại ở tài khoản khác.' } } as NonNullable<AxiosError['response']>
    const put = vi.spyOn(api, 'put').mockRejectedValueOnce(serverError).mockResolvedValueOnce({
      data: { ...sampleUsers[0], fullName: 'Cô Lan Anh Updated', status: 'SUSPENDED' },
    })

    mountAccounts()
    await screen.findByText('Cô Lan Anh')

    fireEvent.click(screen.getByRole('button', { name: 'Sửa Cô Lan Anh' }))
    const editDialog = within(screen.getByRole('dialog', { name: 'Chỉnh sửa Cô Lan Anh' }))
    const nameInput = editDialog.getByPlaceholderText('Nguyễn Văn A') as HTMLInputElement
    fireEvent.change(nameInput, { target: { value: 'Cô Lan Anh Đã Sửa' } })

    // Change status via ClaySelect inside Modal
    fireEvent.click(editDialog.getByRole('button', { name: 'Trạng thái' }))
    fireEvent.click(editDialog.getByRole('option', { name: 'Tạm khóa' }))

    // Submit -> fails with 409 -> optimistic table rolls back & modal preserves draft
    fireEvent.click(editDialog.getByRole('button', { name: 'Lưu thay đổi' }))
    await waitFor(() => expect(put).toHaveBeenCalledTimes(1))
    await waitFor(() =>
      expect(toastMock.error).toHaveBeenCalledWith('Số điện thoại đã tồn tại ở tài khoản khác.', { toasterId: 'edit-modal' }),
    )

    // Modal stays open and unsaved user edits remain intact
    expect(screen.getByRole('dialog', { name: 'Chỉnh sửa Cô Lan Anh' })).toBeTruthy()
    expect(nameInput.value).toBe('Cô Lan Anh Đã Sửa')

    // Table rolled back to original name and status
    const row = screen.getByText('Cô Lan Anh').closest('tr')!
    expect(within(row).getByText('Hoạt động')).toBeTruthy()
    expect(screen.queryByText('Cô Lan Anh Đã Sửa')).toBeNull()

    // Retry succeeds
    fireEvent.click(editDialog.getByRole('button', { name: 'Lưu thay đổi' }))
    await waitFor(() => expect(put).toHaveBeenCalledTimes(2))
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Chỉnh sửa Cô Lan Anh' })).toBeNull())
    expect(toastMock.success).toHaveBeenCalledWith('Đã cập nhật tài khoản.')
  })

  it('preserves reset reason and keeps modal open when reset password API fails', async () => {
    vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === '/admin/users') return { data: { items: sampleUsers, total: 2, page: 1, pageSize: 25 } }
      if (path === '/admin/scope-options') return { data: mockScopeHandler(config?.params as Record<string, unknown>) }
      throw new Error(path)
    })
    const err = new AxiosError('Server error')
    err.response = { status: 500, data: { message: 'Không thể đặt lại mật khẩu lúc này.' } } as NonNullable<AxiosError['response']>
    vi.spyOn(api, 'post').mockRejectedValueOnce(err)

    mountAccounts()
    await screen.findByText('Cô Lan Anh')

    fireEvent.click(screen.getByRole('button', { name: 'Đặt lại mật khẩu Cô Lan Anh' }))
    const resetDialog = within(screen.getByRole('dialog', { name: 'Đặt lại mật khẩu: Cô Lan Anh' }))
    const reasonInput = resetDialog.getByLabelText('Lý do') as HTMLInputElement
    fireEvent.change(reasonInput, { target: { value: 'Phụ huynh đề nghị cấp lại' } })
    fireEvent.click(resetDialog.getByRole('button', { name: 'Cấp mật khẩu tạm mới' }))

    await waitFor(() =>
      expect(toastMock.error).toHaveBeenCalledWith('Không thể đặt lại mật khẩu lúc này.', { toasterId: 'edit-modal' }),
    )
    expect(screen.getByRole('dialog', { name: 'Đặt lại mật khẩu: Cô Lan Anh' })).toBeTruthy()
    expect(reasonInput.value).toBe('Phụ huynh đề nghị cấp lại')
    expect(screen.queryByRole('dialog', { name: 'Thông tin đăng nhập' })).toBeNull()
  })

  it('retains ScopePicker selections across pages and clears all on "Bỏ chọn tất cả"', async () => {
    vi.spyOn(api, 'get').mockImplementation(async (path, config) => {
      if (path === '/admin/scope-options') return { data: mockScopeHandler(config?.params as Record<string, unknown>) }
      throw new Error(path)
    })

    const onChange = vi.fn()
    cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    const { rerender } = render(
      <QueryClientProvider client={cache}>
        <ScopePicker kind="classes" selected={[]} onChange={onChange} />
      </QueryClientProvider>,
    )

    fireEvent.click(await screen.findByRole('checkbox', { name: 'Mầm 1 · 2026-2027' }))
    expect(onChange).toHaveBeenLastCalledWith(['c1'])

    rerender(
      <QueryClientProvider client={cache}>
        <ScopePicker kind="classes" selected={['c1']} onChange={onChange} />
      </QueryClientProvider>,
    )
    expect(screen.getByText('Đã chọn: 1')).toBeTruthy()

    // Wait for ScopePicker query with selected='c1' to finish before paging
    await waitFor(() => expect((screen.getByRole('button', { name: 'Sau' }) as HTMLButtonElement).disabled).toBe(false))
    fireEvent.click(screen.getByRole('button', { name: 'Sau' }))
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Lá 1 · 2026-2027' }))
    expect(onChange).toHaveBeenLastCalledWith(['c1', 'c26'])

    rerender(
      <QueryClientProvider client={cache}>
        <ScopePicker kind="classes" selected={['c1', 'c26']} onChange={onChange} />
      </QueryClientProvider>,
    )
    expect(screen.getByText('Đã chọn: 2')).toBeTruthy()

    // Clear all selections
    fireEvent.click(screen.getByRole('button', { name: 'Bỏ chọn tất cả' }))
    expect(onChange).toHaveBeenLastCalledWith([])

    rerender(
      <QueryClientProvider client={cache}>
        <ScopePicker kind="classes" selected={[]} onChange={onChange} />
      </QueryClientProvider>,
    )
    expect(screen.getByText('Đã chọn: 0')).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Bỏ chọn tất cả' })).toBeNull()
  })
})
