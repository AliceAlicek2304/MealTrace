// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ClaySelect, type ClaySelectOption } from './ClaySelect'
import { Modal } from './Modal'

const options: ClaySelectOption[] = [
  { value: 'ACTIVE', label: 'Đang hoạt động', tone: 'success' },
  { value: 'PENDING', label: 'Chờ duyệt' },
  { value: 'SUSPENDED', label: 'Tạm khóa', tone: 'danger' },
]

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

describe('ClaySelect', () => {
  it('opens on click, selects an option, closes on outside click, and ignores disabled', () => {
    const onChange = vi.fn()
    const { rerender } = render(
      <div>
        <ClaySelect value="ACTIVE" options={options} onChange={onChange} ariaLabel="Trạng thái" />
        <button type="button">Ngoài vùng chọn</button>
      </div>,
    )

    const trigger = screen.getByRole('button', { name: 'Trạng thái' })
    expect(trigger.getAttribute('aria-expanded')).toBe('false')

    fireEvent.click(trigger)
    expect(trigger.getAttribute('aria-expanded')).toBe('true')
    const listbox = screen.getByRole('listbox', { name: 'Trạng thái' })
    expect(listbox).toBeTruthy()

    fireEvent.mouseDown(screen.getByRole('button', { name: 'Ngoài vùng chọn' }))
    expect(trigger.getAttribute('aria-expanded')).toBe('false')
    expect(screen.queryByRole('listbox')).toBeNull()

    fireEvent.click(trigger)
    fireEvent.click(screen.getByRole('option', { name: 'Tạm khóa' }))
    expect(onChange).toHaveBeenCalledWith('SUSPENDED')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    rerender(<ClaySelect value="ACTIVE" options={options} onChange={onChange} ariaLabel="Trạng thái" disabled />)
    fireEvent.click(trigger)
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(screen.queryByRole('listbox')).toBeNull()
  })

  it('supports ArrowDown, ArrowUp, Home, End, Enter, Space, and Escape keyboard navigation', () => {
    const onChange = vi.fn()
    render(<ClaySelect value="ACTIVE" options={options} onChange={onChange} ariaLabel="Trạng thái" />)
    const trigger = screen.getByRole('button', { name: 'Trạng thái' })
    trigger.focus()

    // ArrowDown opens at currently selected option (index 0)
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(trigger.getAttribute('aria-expanded')).toBe('true')
    const optionEls = () => screen.getAllByRole('option')
    expect(optionEls()[0].className).toContain('is-active')

    // ArrowDown wraps from last to first
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(optionEls()[1].className).toContain('is-active')
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(optionEls()[2].className).toContain('is-active')
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(optionEls()[0].className).toContain('is-active')

    // ArrowUp wraps from first to last, then End/Home jump cleanly
    fireEvent.keyDown(trigger, { key: 'ArrowUp' })
    expect(optionEls()[2].className).toContain('is-active')
    fireEvent.keyDown(trigger, { key: 'Home' })
    expect(optionEls()[0].className).toContain('is-active')
    fireEvent.keyDown(trigger, { key: 'End' })
    expect(optionEls()[2].className).toContain('is-active')

    // Enter selects active option and returns focus to trigger
    fireEvent.keyDown(trigger, { key: 'Enter' })
    expect(onChange).toHaveBeenCalledWith('SUSPENDED')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    // ArrowUp when closed opens menu at selected index, then Space selects another option
    fireEvent.keyDown(trigger, { key: 'ArrowUp' })
    expect(screen.getByRole('listbox')).toBeTruthy()
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(optionEls()[1].className).toContain('is-active')
    fireEvent.keyDown(trigger, { key: ' ' })
    expect(onChange).toHaveBeenCalledWith('PENDING')
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(document.activeElement).toBe(trigger)

    // Escape closes menu without changing selection and preserves focus on trigger
    onChange.mockClear()
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    fireEvent.keyDown(trigger, { key: 'Escape' })
    expect(onChange).not.toHaveBeenCalled()
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(document.activeElement).toBe(trigger)
  })

  it('closes only the dropdown on Escape when rendered inside a Modal', () => {
    Object.defineProperties(HTMLDialogElement.prototype, {
      showModal: { configurable: true, value(this: HTMLDialogElement) { this.open = true } },
      close: { configurable: true, value(this: HTMLDialogElement) { this.open = false } },
    })
    const onModalClose = vi.fn()
    render(
      <Modal title="Chỉnh sửa tài khoản" onClose={onModalClose}>
        <ClaySelect value="ACTIVE" options={options} onChange={vi.fn()} ariaLabel="Trạng thái" />
      </Modal>,
    )

    const trigger = screen.getByRole('button', { name: 'Trạng thái' })
    trigger.focus()
    fireEvent.keyDown(trigger, { key: 'ArrowDown' })
    expect(screen.getByRole('listbox')).toBeTruthy()

    fireEvent.keyDown(trigger, { key: 'Escape' })
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(onModalClose).not.toHaveBeenCalled()
    expect(document.activeElement).toBe(trigger)
  })
})
