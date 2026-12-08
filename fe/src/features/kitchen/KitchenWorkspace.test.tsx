// @vitest-environment jsdom
import {
  cleanup,
  fireEvent,
  render,
  screen,
  within,
} from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, expect, it, vi } from 'vitest'
import { toast } from 'sonner'
import { api } from '../../lib/api'
import { KitchenWorkspace } from './KitchenWorkspace'
vi.mock('sonner', () => ({
  toast: { success: vi.fn(), error: vi.fn() },
  Toaster: () => null,
}))
afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})
it('submits all required nutritional fields for the selected ingredient', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.setAttribute('open', '')
    },
  })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.removeAttribute('open')
    },
  })
  vi.spyOn(api, 'get')
    .mockResolvedValueOnce({
      data: {
        items: [{ recipeId: 'recipe-123', name: 'Cháo cá', version: 2, versionId: 'recipe-v2' }],
        total: 1,
      },
    })
    .mockResolvedValue({
      data: {
        items: [
          {
            id: 'ingredient',
            name: 'Gạo',
            unit: 'g',
            nutrition: {
              versionId: 'nutrition-version',
              version: 1,
              energyKcalPer100G: 360,
              proteinGPer100G: 7,
            },
          },
        ],
        total: 1,
      },
    })
  const post = vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
  const cache = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={cache}>
      <KitchenWorkspace />
    </QueryClientProvider>,
  )
  await screen.findByText('recipe-123')
  fireEvent.click(screen.getByRole('button', { name: 'Chọn công thức Cháo cá' }))
  expect((screen.getByLabelText('Mã công thức') as HTMLInputElement).value).toBe(
    'recipe-123',
  )
  expect((screen.getByLabelText('Phiên bản') as HTMLInputElement).value).toBe(
    '2',
  )
  fireEvent.click(await screen.findByRole('button', { name: 'Dinh dưỡng' }))
  const dialog = within(screen.getByRole('dialog'))
  for (const [label, value] of [
    ['Năng lượng / 100g (kcal)', '360'],
    ['Đạm / 100g (g)', '7'],
    ['Béo / 100g (g)', '1'],
    ['Carbohydrate / 100g (g)', '70'],
    ['Nguồn dữ liệu', 'Bảng thành phần thử nghiệm'],
  ])
    fireEvent.change(dialog.getByLabelText(label), { target: { value } })
  fireEvent.submit(dialog.getByRole('button', { name: 'Lưu' }).closest('form')!)
  await vi.waitFor(() =>
    expect(post).toHaveBeenCalledWith(
      '/kitchen/ingredients/ingredient/ingredient-versions',
      expect.objectContaining({
        proteinG: 7,
        fatG: 1,
        carbG: 70,
        source: 'Bảng thành phần thử nghiệm',
      }),
    ),
  )
  cache.clear()
})

it('renders nutrition results as localized metrics and readable ingredient details', async () => {
  vi.spyOn(api, 'get')
    .mockResolvedValueOnce({ data: { items: [], total: 0 } })
    .mockResolvedValueOnce({ data: { items: [], total: 0 } })
    .mockResolvedValueOnce({
      data: {
        mode: 'recompute',
        perServing: { kcal: 245, proteinG: 8.5, fatG: 6.25, carbG: 37 },
        pinnedPerServing: { kcal: 240, proteinG: 8.5, fatG: 6, carbG: 37 },
        deltaFromPinned: { kcal: 5, proteinG: 0, fatG: 0.25, carbG: 0 },
        inputs: {
          recipeVersion: 2,
          recipeVersionRecordedAt: '2026-12-07T10:00:00Z',
          servingBasis: 30,
          validAt: '2026-12-07T10:00:00Z',
          knownAt: '2026-12-07T10:00:00Z',
        },
        lines: [
          {
            ingredientId: 'raw-ingredient-id',
            ingredientName: 'Gạo',
            gramsPerPortion: 100,
            contribution: { kcal: 245, proteinG: 8.5, fatG: 6.25, carbG: 37 },
            input: {
              quantity: 3000,
              unit: 'g',
              weightBasis: 'gross',
              servingBasis: 30,
            },
            source: 'Bảng dinh dưỡng thử nghiệm',
          },
        ],
      },
    })
  const cache = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={cache}>
      <KitchenWorkspace />
    </QueryClientProvider>,
  )

  fireEvent.change(screen.getByLabelText('Mã công thức'), {
    target: { value: 'recipe-id' },
  })
  fireEvent.submit(
    screen.getByRole('button', { name: 'Xem dinh dưỡng' }).closest('form')!,
  )

  expect(await screen.findByRole('heading', { name: 'Dinh dưỡng mỗi suất' })).toBeTruthy()
  expect(screen.getByText('Theo dữ liệu hiện hành')).toBeTruthy()
  expect(screen.getByText('245')).toBeTruthy()
  expect(screen.getByText('So với phiên bản đã lưu')).toBeTruthy()
  fireEvent.click(screen.getByText('Chi tiết thành phần (1)'))
  expect(screen.getByText('Gạo')).toBeTruthy()
  expect(screen.getByText('Bảng dinh dưỡng thử nghiệm')).toBeTruthy()
  expect(screen.queryByText('raw-ingredient-id')).toBeNull()
  cache.clear()
})

it('disables recipe ingredients without effective nutrition data', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.setAttribute('open', '')
    },
  })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.removeAttribute('open')
    },
  })
  vi.spyOn(api, 'get').mockResolvedValue({
    data: {
      items: [{ id: 'missing', name: 'Gạo', unit: 'g', nutrition: null }],
      total: 1,
    },
  })
  const cache = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={cache}>
      <KitchenWorkspace />
    </QueryClientProvider>,
  )

  fireEvent.click(screen.getByRole('button', { name: 'Tạo / thêm phiên bản' }))
  const modal = within(screen.getByRole('dialog'))
  const missingOption = await modal.findByRole('option', {
    name: /Gạo \(g\).*Chưa có dữ liệu dinh dưỡng/,
  })

  expect((missingOption as HTMLOptionElement).disabled).toBe(true)
  expect(
    modal.getByText(/Chỉ chọn được nguyên liệu có dữ liệu dinh dưỡng đang hiệu lực/),
  ).toBeTruthy()
  cache.clear()
})

it('shows ingredient names and next steps when the server rejects a recipe for missing nutrition', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.setAttribute('open', '')
    },
  })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.removeAttribute('open')
    },
  })
  vi.mocked(toast.error).mockClear()
  vi.spyOn(api, 'get').mockResolvedValue({
    data: {
      items: [
        {
          id: 'ingredient',
          name: 'Gạo',
          unit: 'g',
          nutrition: {
            versionId: 'nutrition-version',
            version: 1,
            energyKcalPer100G: 360,
            proteinGPer100G: 7,
          },
        },
      ],
      total: 1,
    },
  })
  vi.spyOn(api, 'post').mockRejectedValue(
    Object.assign(new Error('422'), {
      isAxiosError: true,
      response: {
        data: {
          code: 'NUTRIENT_DATA_MISSING',
          missingIngredients: [{ ingredientId: 'ingredient', name: 'Gạo' }],
        },
      },
    }),
  )
  const cache = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={cache}>
      <KitchenWorkspace />
    </QueryClientProvider>,
  )

  fireEvent.click(screen.getByRole('button', { name: 'Tạo / thêm phiên bản' }))
  const modal = within(screen.getByRole('dialog'))
  fireEvent.change(modal.getByLabelText('Tên công thức'), {
    target: { value: 'Cháo gạo' },
  })
  await modal.findByRole('option', { name: 'Gạo (g)' })
  fireEvent.change(modal.getByRole('combobox', { name: /Thêm thành phần/ }), {
    target: { value: 'ingredient' },
  })
  fireEvent.submit(modal.getByRole('button', { name: 'Lưu' }).closest('form')!)

  await vi.waitFor(() =>
    expect(toast.error).toHaveBeenCalledWith(
      expect.stringContaining('Gạo'),
      { toasterId: 'edit-modal' },
    ),
  )
  expect(modal.getByLabelText('Tên công thức')).toBeTruthy()
  cache.clear()
})

it('submits total batch quantities and preserves the form after a recipe version conflict', async () => {
  Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.setAttribute('open', '')
    },
  })
  Object.defineProperty(HTMLDialogElement.prototype, 'close', {
    configurable: true,
    value: function (this: HTMLDialogElement) {
      this.removeAttribute('open')
    },
  })
  vi.spyOn(api, 'get').mockResolvedValue({
    data: {
      items: [
        {
          id: 'ingredient',
          name: 'Gạo',
          unit: 'g',
          nutrition: {
            versionId: 'nutrition-version',
            version: 1,
            energyKcalPer100G: 360,
            proteinGPer100G: 7,
          },
        },
      ],
      total: 1,
    },
  })
  const post = vi.spyOn(api, 'post').mockRejectedValue(new Error('conflict'))
  const cache = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  render(
    <QueryClientProvider client={cache}>
      <KitchenWorkspace />
    </QueryClientProvider>,
  )
  fireEvent.click(screen.getByRole('button', { name: 'Tạo / thêm phiên bản' }))
  const modal = within(screen.getByRole('dialog'))
  expect(
    modal.queryByText(/Quy tắc làm tròn|Số chữ số thập phân/),
  ).toBeNull()
  fireEvent.change(
    modal.getByRole('combobox', { name: 'Thao tác công thức' }),
    { target: { value: 'version' } },
  )
  fireEvent.change(modal.getByLabelText('Mã công thức'), {
    target: { value: 'recipe-id' },
  })
  fireEvent.change(modal.getByLabelText('Phiên bản đối chiếu'), {
    target: { value: '2' },
  })
  fireEvent.change(modal.getByLabelText('Số suất'), { target: { value: '30' } })
  await modal.findByRole('option', { name: 'Gạo (g)' })
  fireEvent.change(modal.getByRole('combobox', { name: /Thêm thành phần/ }), {
    target: { value: 'ingredient' },
  })
  const quantityInput = modal.getByLabelText(/Gạo.*tổng lượng/)
  fireEvent.change(quantityInput, { target: { value: '01000' } })
  expect((quantityInput as HTMLInputElement).value).toBe('1000')
  fireEvent.change(quantityInput, {
    target: { value: '3000.5' },
  })
  fireEvent.submit(modal.getByRole('button', { name: 'Lưu' }).closest('form')!)
  await vi.waitFor(() =>
    expect(post).toHaveBeenCalledWith(
      '/kitchen/recipes/recipe-id/versions',
      expect.objectContaining({
        expectedVersion: 2,
        servingBasis: 30,
        lines: [
          {
            ingredientId: 'ingredient',
            unit: 'g',
            quantity: 3000.5,
            weightBasis: 'gross',
          },
        ],
      }),
    ),
  )
  expect(post.mock.calls[0]?.[1]).not.toHaveProperty('roundingRule')
  await vi.waitFor(() =>
    expect(
      modal.getByRole('button', { name: 'Lưu' }).hasAttribute('disabled'),
    ).toBe(false),
  )
  expect(post).toHaveBeenCalledTimes(1)
  expect((modal.getByLabelText('Mã công thức') as HTMLInputElement).value).toBe(
    'recipe-id',
  )
  cache.clear()
})
