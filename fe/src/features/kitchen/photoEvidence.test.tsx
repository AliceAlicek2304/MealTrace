// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { api } from '../../lib/api'
import { canOpenPage } from '../../lib/navigation'
import { ParentMealPhotos } from './ParentMealPhotos'
import { PhotoReviewPage } from './PhotoReviewPage'

const id = '6be085df-2979-4bbd-8e35-76fb49f68798'
const content = `/admin/photos/${id}/content`
const metadata = {
  id, reviewState: 'PENDING_REVIEW', reviewVersion: 1,
  capturedAt: '2026-12-02T11:30:00+07:00', receivedAt: '2026-12-02T04:31:00Z',
}

function mount(page: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(<QueryClientProvider client={client}>{page}</QueryClientProvider>)
}

function lookUpPhoto() {
  fireEvent.change(screen.getByLabelText('Mã ảnh'), { target: { value: id } })
  fireEvent.click(screen.getByRole('button', { name: 'Tra cứu' }))
}

afterEach(() => { cleanup(); vi.restoreAllMocks() })

it('keeps review exclusive to administrators and blocks approval without a preview', async () => {
  const get = vi.spyOn(api, 'get').mockImplementation(async path => ({
    data: path === '/admin/photos' ? { items: [], total: 0, pageSize: 20 }
      : { ...metadata, contentUrl: 'https://external.test/photo.jpg' },
  }))
  const post = vi.spyOn(api, 'post')
  mount(<PhotoReviewPage />)
  lookUpPhoto()
  await screen.findByText('Chờ duyệt')
  expect(screen.queryByRole('button', { name: 'Duyệt ảnh' })).toBeNull()
  expect(get).toHaveBeenCalledTimes(2)
  expect(post).not.toHaveBeenCalled()
  expect(canOpenPage('photo-review', ['KITCHEN_STAFF'])).toBe(false)
  expect(canOpenPage('photo-review', ['ADMIN'])).toBe(true)
})

it('uses the observed review version and releases the private image', async () => {
  let approved = false
  const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:meal-photo')
  const revoke = vi.spyOn(URL, 'revokeObjectURL')
  vi.spyOn(api, 'get').mockImplementation(async path => {
    if (path === content) return { data: new Blob(['image'], { type: 'image/jpeg' }) }
    if (path === '/admin/photos') return { data: {
      items: approved ? [] : [{ id, mealDate: '2026-12-02', mealType: 'Lunch', className: 'Lớp A1' }],
      total: approved ? 0 : 1, pageSize: 20,
    } }
    if (path === `/kitchen/photos/${id}`) return {
      data: { ...metadata, contentUrl: `/api${content}`, reviewState: approved ? 'APPROVED' : 'PENDING_REVIEW', reviewVersion: approved ? 2 : 1 },
    }
    throw new Error(path)
  })
  const post = vi.spyOn(api, 'post').mockImplementation(async () => {
    approved = true
    return { data: { reviewState: 'APPROVED', reviewVersion: 2 } }
  })
  const view = mount(<PhotoReviewPage />)
  fireEvent.click(await screen.findByRole('button', { name: /Lớp A1/ }))
  const image = await screen.findByRole('img', { name: 'Ảnh minh chứng bữa ăn' })
  expect(screen.queryByRole('button', { name: 'Duyệt ảnh' })).toBeNull()
  fireEvent.load(image)
  fireEvent.click(screen.getByRole('button', { name: 'Duyệt ảnh' }))
  await screen.findByText('Đã duyệt')
  await screen.findByText('Trang này chưa có ảnh chờ duyệt.')
  expect(post).toHaveBeenCalledWith(`/admin/photos/${id}/review`, { decision: 'approve', expectedVersion: 1, reason: null })
  expect(create).toHaveBeenCalled()
  view.unmount()
  expect(revoke).toHaveBeenCalledWith('blob:meal-photo')
})

it('loads the parent photo list for the selected child only when opened', async () => {
  const get = vi.spyOn(api, 'get').mockResolvedValue({ data: { items: [] } })
  const range = { from: '2026-12-01', to: '2026-12-02' }
  mount(<ParentMealPhotos studentId="child-a" range={range} />)
  expect(get).not.toHaveBeenCalled()
  fireEvent.click(screen.getByRole('button', { name: 'Xem ảnh bữa ăn' }))
  await screen.findByText('Chưa có ảnh bữa ăn đã duyệt trong khoảng ngày này.')
  await waitFor(() => expect(get).toHaveBeenCalledWith('/parent/students/child-a/photos', expect.objectContaining({ params: range })))
})
