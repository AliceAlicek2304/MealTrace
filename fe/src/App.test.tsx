// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api, getAccessToken, setAccessToken } from './lib/api'
import type { PortionsDeepLink } from './lib/navigation'
import App from './App'

const pageState = vi.hoisted(() => ({ fail: false }))
vi.mock('./features/workflow/ClassesPage', () => ({ ClassesPage: () => {
  if (pageState.fail) throw new Error('Simulated page load failure')
  return <h1>Danh sách lớp thử</h1>
} }))
vi.mock('./features/workflow/PortionsPage', () => ({ PortionsPage: () => <><h1>Số suất thử</h1><p data-testid="portions-hash">{window.location.hash}</p></> }))
vi.mock('./features/workflow/AttendancePage', () => ({ AttendancePage: ({ onOpenPortions }: { onOpenPortions?: (intent: PortionsDeepLink) => void }) => (
  <>
    <h1>Điểm danh thử</h1>
    <button
      type="button"
      onClick={() => onOpenPortions?.({ mealId: 'meal-99', date: '2026-10-06', classId: 'cls-2', tab: 'amendments', q: 'HS-09' })}
    >
      Đề xuất điều chỉnh
    </button>
  </>
) }))
vi.mock('./features/workflow/AbsencesPage', () => ({ AbsencesPage: () => <h1>Báo vắng thử</h1> }))
vi.mock('./features/access/ProfilePage', () => ({ ProfilePage: () => <h1>Hồ sơ thử</h1> }))

const user = { id: 'teacher', fullName: 'Giáo viên A', roles: ['TEACHER'], email: 'teacher@example.test', inspectorAccessUntil: null }
let cache: QueryClient
function mount() {
  cache = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={cache}><App /></QueryClientProvider>)
}
beforeEach(() => {
  pageState.fail = false
  vi.stubGlobal('matchMedia', vi.fn(() => ({ matches: false, addEventListener: vi.fn(), removeEventListener: vi.fn() })))
})
afterEach(() => { cleanup(); cache.clear(); setAccessToken(null); window.history.replaceState(null, '', '/'); vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('Session restoration and navigation', () => {
  it('keeps navigation available when a page fails and recovers on another page', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/classes')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    vi.spyOn(console, 'error').mockImplementation(() => {})
    pageState.fail = true
    mount()
    expect((await screen.findByRole('alert')).textContent).toContain('Chưa mở được chức năng')
    expect(screen.getByRole('button', { name: 'Tải lại trang' })).toBeTruthy()
    fireEvent.click(screen.getByRole('button', { name: 'Số suất' }))
    expect(await screen.findByRole('heading', { name: 'Số suất thử' })).toBeTruthy()
    expect(getAccessToken()).toBe('test-token')
  })
  it('opens login directly at the root without an introduction page', () => {
    setAccessToken(null)
    window.history.replaceState(null, '', '/')
    mount()
    expect(screen.getByRole('heading', { name: 'Đăng nhập' })).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Về trang giới thiệu' })).toBeNull()
  })
  it('validates the saved session and opens the linked page after reload', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/classes')
    const get = vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    mount()
    expect(await screen.findByRole('heading', { name: 'Danh sách lớp thử' })).toBeTruthy()
    expect(get).toHaveBeenCalledWith('/auth/me')
    expect(sessionStorage.getItem('mealtrace.session')).toBe('test-token')
  })

  it('updates the URL and responds to browser history navigation', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/classes')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    mount()
    await screen.findByRole('heading', { name: 'Danh sách lớp thử' })
    fireEvent.click(screen.getByRole('button', { name: 'Số suất' }))
    expect(window.location.hash).toBe('#/portions')
    expect(await screen.findByRole('heading', { name: 'Số suất thử' })).toBeTruthy()
    window.location.hash = '/classes'
    window.dispatchEvent(new HashChangeEvent('hashchange'))
    expect(await screen.findByRole('heading', { name: 'Danh sách lớp thử' })).toBeTruthy()
  })

  it('allows a teacher to open attendance directly and from navigation', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/attendance')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    mount()
    expect(await screen.findByRole('heading', { name: 'Điểm danh thử' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Điểm danh' })).toBeTruthy()
    expect(window.location.hash).toBe('#/attendance')
  })

  it('allows an admin to open attendance', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/attendance')
    vi.spyOn(api, 'get').mockResolvedValue({ data: { ...user, id: 'admin', roles: ['ADMIN'], fullName: 'Quản trị viên' } })
    mount()
    expect(await screen.findByRole('heading', { name: 'Điểm danh thử' })).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Điểm danh' })).toBeTruthy()
  })

  it('preserves deep-link query parameters when jumping from attendance to portions', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/attendance')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    mount()
    await screen.findByRole('heading', { name: 'Điểm danh thử' })
    fireEvent.click(screen.getByRole('button', { name: 'Đề xuất điều chỉnh' }))
    const expectedHash = '#/portions?mealId=meal-99&date=2026-10-06&classId=cls-2&tab=amendments&q=HS-09'
    expect(await screen.findByRole('heading', { name: 'Số suất thử' })).toBeTruthy()
    expect(screen.getByTestId('portions-hash').textContent).toBe(expectedHash)
    expect(window.location.hash).toBe(expectedHash)
  })

  it.each([
    { role: 'KITCHEN_STAFF', heading: 'Số suất thử', targetHash: '#/portions' },
    { role: 'PARENT', heading: 'Báo vắng thử', targetHash: '#/absences' },
  ])('redirects $role away from attendance without requesting teacher attendance', async ({ role, heading, targetHash }) => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/attendance')
    const get = vi.spyOn(api, 'get').mockResolvedValue({ data: { ...user, id: role.toLowerCase(), roles: [role] } })
    mount()
    expect(await screen.findByRole('heading', { name: heading })).toBeTruthy()
    expect(window.location.hash).toBe(targetHash)
    expect(screen.queryByRole('button', { name: 'Điểm danh' })).toBeNull()
    expect(get.mock.calls.some(([path]) => String(path).includes('/teacher/attendance'))).toBe(false)
  })

  it('redirects a teacher away from an admin page', async () => {
    setAccessToken('test-token')
    window.history.replaceState(null, '', '#/accounts')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    mount()
    await screen.findByRole('heading', { name: 'Số suất thử' })
    expect(window.location.hash).toBe('#/portions')
    expect(screen.queryByRole('button', { name: 'Tài khoản' })).toBeNull()
  })

  it.each(['catalog','audit','kitchen','sources','menus','parent-menus'])('does not load restricted API screens for a teacher at %s', async page => {
    setAccessToken('test-token')
    window.history.replaceState(null,'',`#/${page}`)
    const get=vi.spyOn(api,'get').mockResolvedValue({data:user})
    mount()
    await screen.findByRole('heading',{name:'Số suất thử'})
    expect(get.mock.calls.every(([path])=>path === '/auth/me')).toBe(true)
  })

  it('removes an expired saved token', async () => {
    setAccessToken('expired-token')
    vi.spyOn(api, 'get').mockRejectedValue({ response: { status: 401 } })
    mount()
    await screen.findByRole('heading', { name: 'Đăng nhập' })
    expect(getAccessToken()).toBeNull()
    expect(sessionStorage.getItem('mealtrace.session')).toBeNull()
    expect(await screen.findByRole('heading', { name: 'Đăng nhập' })).toBeTruthy()
  })

  it('preserves the session on a network failure and allows retrying', async () => {
    setAccessToken('test-token')
    vi.spyOn(api, 'get').mockRejectedValueOnce(new Error('offline')).mockResolvedValue({ data: user })
    mount()
    await screen.findByRole('heading', { name: 'Chưa kết nối được máy chủ' })
    expect(getAccessToken()).toBe('test-token')
    fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }))
    await screen.findByRole('heading', { name: 'Số suất thử' })
  })

  it('clears stored credentials and cached data on logout', async () => {
    setAccessToken('test-token')
    vi.spyOn(api, 'get').mockResolvedValue({ data: user })
    vi.spyOn(api, 'post').mockResolvedValue({})
    mount()
    await screen.findByRole('heading', { name: 'Số suất thử' })
    cache.setQueryData(['private'], 'data')
    fireEvent.click(screen.getByRole('button', { name: 'Đăng xuất' }))
    await waitFor(() => expect(getAccessToken()).toBeNull())
    expect(cache.getQueryData(['private'])).toBeUndefined()
    expect(sessionStorage.getItem('mealtrace.session')).toBeNull()
    expect(await screen.findByRole('heading', { name: 'Đăng nhập' })).toBeTruthy()
  })
})
