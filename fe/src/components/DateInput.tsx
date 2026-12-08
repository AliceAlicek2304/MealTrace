import { useEffect, useRef, useState } from 'react'
import { CalendarDays } from 'lucide-react'
import { parseSchoolDate, schoolDate } from '../lib/schoolTime'

type DateInputProps = {
  value: string
  onChange: (value: string) => void
  min?: string
  max?: string
  required?: boolean
  disabled?: boolean
  name?: string
}

function maskDate(value: string): string {
  const digits = value.replace(/\D/g, '').slice(0, 8)
  if (digits.length <= 2) return digits
  if (digits.length <= 4) return `${digits.slice(0, 2)}/${digits.slice(2)}`
  return `${digits.slice(0, 2)}/${digits.slice(2, 4)}/${digits.slice(4)}`
}

export function DateInput({ value, onChange, min, max, required = false, disabled = false, name }: Readonly<DateInputProps>) {
  const [draft, setDraft] = useState(schoolDate(value) === '—' ? '' : schoolDate(value))
  const textInput = useRef<HTMLInputElement>(null)
  const picker = useRef<HTMLInputElement>(null)

  useEffect(() => {
    setDraft(schoolDate(value) === '—' ? '' : schoolDate(value))
    textInput.current?.setCustomValidity('')
  }, [value])

  function validate(text: string, input: HTMLInputElement) {
    if (!text) {
      input.setCustomValidity(required ? 'Vui lòng nhập ngày theo định dạng dd/mm/yyyy.' : '')
      return null
    }
    const parsed = parseSchoolDate(text)
    if (!parsed) {
      input.setCustomValidity('Nhập ngày hợp lệ theo định dạng dd/mm/yyyy.')
      return null
    }
    if (min && parsed < min) {
      input.setCustomValidity(`Ngày phải từ ${schoolDate(min)} trở đi.`)
      return null
    }
    if (max && parsed > max) {
      input.setCustomValidity(`Ngày phải đến ${schoolDate(max)}.`)
      return null
    }
    input.setCustomValidity('')
    return parsed
  }

  function changeText(raw: string, input: HTMLInputElement) {
    const next = maskDate(raw)
    setDraft(next)
    const parsed = validate(next, input)
    if (parsed) onChange(parsed)
    else if (!next) onChange('')
  }

  function openPicker() {
    const input = picker.current
    if (!input || disabled) return
    if (typeof input.showPicker === 'function') input.showPicker()
    else input.click()
  }

  return <span className="date-input-control">
    {name && <input type="hidden" name={name} value={value} disabled={disabled} />}
    <input ref={textInput} type="text" inputMode="numeric" autoComplete="off" placeholder="dd/mm/yyyy"
      pattern="[0-9]{2}/[0-9]{2}/[0-9]{4}" value={draft} required={required} disabled={disabled}
      aria-label="Ngày (dd/mm/yyyy)" onChange={event => changeText(event.target.value, event.currentTarget)}
      onBlur={event => validate(event.currentTarget.value, event.currentTarget)} />
    <span className="date-input-picker">
      <input ref={picker} className="date-input-native date-input-native--anchored" type="date" value={value} min={min} max={max} disabled={disabled}
        tabIndex={-1} aria-hidden="true" onChange={event => {
          const next = event.target.value
          setDraft(schoolDate(next) === '—' ? '' : schoolDate(next))
          textInput.current?.setCustomValidity('')
          onChange(next)
        }} />
      <button type="button" className="date-input-button" aria-label="Chọn ngày" title="Chọn ngày" disabled={disabled} onClick={openPicker}>
        <CalendarDays size={18} aria-hidden="true" />
      </button>
    </span>
  </span>
}
