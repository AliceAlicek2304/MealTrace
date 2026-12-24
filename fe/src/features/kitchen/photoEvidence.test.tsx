// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { api } from '../../lib/api'
import { canOpenPage } from '../../lib/navigation'
import { ParentMealPhotos } from './ParentMealPhotos'
import { PhotoReviewPage } from './PhotoReviewPage'
import FoodSamplesPage from './FoodSamplesPage'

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

it('finds a private sample by label and shows its actual supplier and disposal history', async () => {
  expect(canOpenPage('food-samples', ['PARENT'])).toBe(false)
  expect(canOpenPage('food-samples', ['TEACHER'])).toBe(false)
  expect(canOpenPage('food-samples', ['KITCHEN_STAFF'])).toBe(true)
  expect(canOpenPage('food-samples', ['ADMIN'])).toBe(true)
  const sample = {
    id, code: 'MT-261202-ABCDEFGH', dishName: 'Canh bí', quantity: 150, unit: 'g', location: 'Tủ 1',
    date: '2026-12-02', mealType: 'Lunch', className: 'A', takenAt: metadata.capturedAt,
    receivedAt: metadata.receivedAt, version: 2, disposedAt: metadata.receivedAt, disposedBy: 'Bếp A', disposalReason: 'Đã xử lý mẫu',
  }
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {configurable:true, value: function(this: HTMLDialogElement) {this.open = true}})
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {configurable:true, value: function(this: HTMLDialogElement) {this.open = false}})
  const get = vi.spyOn(api, 'get').mockImplementation(async (url, config) => {
    if (url.endsWith('/' + id)) return {data: {sample, photos: [], sources: [{ingredient:'Bí', quantity:15, unit:'kg', supplier:'HTX Đà Lạt', deliveryRef:'PNK-09', lotRef:'LOT-25'}]}}
    return {data: (config?.params as {code?:string})?.code ? {items: [sample], total:1} : {items: [], total:0}}
  })
  mount(<FoodSamplesPage />)
  await screen.findByText('Không tìm thấy mẫu phù hợp.')
  fireEvent.change(screen.getByLabelText('Mã mẫu'), {target:{value:sample.code}})
  fireEvent.click(screen.getByText('Tra cứu'))
  fireEvent.click(await screen.findByText(sample.code))
  await screen.findByText(/HTX Đà Lạt.*PNK-09.*LOT-25/)
  expect(screen.getByText('Canh bí · 150 g')).toBeTruthy()
  expect(screen.getByText(/Bữa trưa · A · Bản phục vụ 2/)).toBeTruthy()
  expect(screen.getByText(/Bếp A xác nhận hủy lúc/)).toBeTruthy()
  expect(screen.queryByText(id)).toBeNull()
  expect(screen.getByText(/Đã xử lý mẫu/)).toBeTruthy()
  expect(get).toHaveBeenCalledWith('/kitchen/food-samples', expect.objectContaining({params:{code:sample.code,page:1}}))
})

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
