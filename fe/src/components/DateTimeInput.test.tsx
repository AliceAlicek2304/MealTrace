// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { DateTimeInput } from './DateTimeInput'

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

describe('DateTimeInput', () => {
  it('masks dd/mm/yyyy HH:mm input, validates calendar days, and emits ISO-local values', () => {
    const onChange = vi.fn()
    const onValidityChange = vi.fn()
    render(
      <DateTimeInput
        value=""
        onChange={onChange}
        onValidityChange={onValidityChange}
        validationMode="manual"
        required
      />,
    )

    const input = screen.getByLabelText('Thời điểm (dd/mm/yyyy HH:mm)') as HTMLInputElement
    expect(input.getAttribute('aria-invalid')).toBe('false')

    // Invalid calendar date (31/02/2026)
    fireEvent.change(input, { target: { value: '310220261430' } })
    expect(input.value).toBe('31/02/2026 14:30')
    expect(input.getAttribute('aria-invalid')).toBe('true')
    expect(onValidityChange).toHaveBeenLastCalledWith(false)
    expect(onChange).not.toHaveBeenCalled()

    // Valid date & time
    fireEvent.change(input, { target: { value: '191120261430' } })
    expect(input.value).toBe('19/11/2026 14:30')
    expect(input.getAttribute('aria-invalid')).toBe('false')
    expect(onValidityChange).toHaveBeenLastCalledWith(true)
    expect(onChange).toHaveBeenLastCalledWith('2026-11-19T14:30')
  })

  it('allows wrapping label naming when ariaLabel is empty and integrates with native picker button', () => {
    const onChange = vi.fn()
    const onValidityChange = vi.fn()
    const { container } = render(
      <label>
        Hiệu lực tại
        <DateTimeInput
          defaultValue="2026-11-19T08:15"
          ariaLabel=""
          onChange={onChange}
          onValidityChange={onValidityChange}
        />
      </label>,
    )

    const textInput = screen.getByLabelText('Hiệu lực tại') as HTMLInputElement
    expect(textInput.value).toBe('19/11/2026 08:15')

    const pickerButton = screen.getByRole('button', { name: 'Chọn ngày và giờ' })
    expect(pickerButton.getAttribute('title')).toBe('Chọn ngày và giờ')

    const nativePicker = container.querySelector('input[type="datetime-local"]') as HTMLInputElement
    expect(nativePicker).toBeTruthy()
    expect(nativePicker.getAttribute('aria-hidden')).toBe('true')
    expect(nativePicker.tabIndex).toBe(-1)

    const showPicker = vi.fn()
    Object.defineProperty(nativePicker, 'showPicker', { configurable: true, value: showPicker })
    fireEvent.click(pickerButton)
    expect(showPicker).toHaveBeenCalledOnce()

    // Fallback to click() if showPicker is unavailable
    Object.defineProperty(nativePicker, 'showPicker', { configurable: true, value: undefined })
    const clickSpy = vi.spyOn(nativePicker, 'click').mockImplementation(() => {})
    fireEvent.click(pickerButton)
    expect(clickSpy).toHaveBeenCalledOnce()

    // Selecting via native datetime-local input updates text draft and fires callbacks
    fireEvent.change(nativePicker, { target: { value: '2026-11-25T16:45' } })
    expect(textInput.value).toBe('25/11/2026 16:45')
    expect(onValidityChange).toHaveBeenLastCalledWith(true)
    expect(onChange).toHaveBeenLastCalledWith('2026-11-25T16:45')
  })
})
