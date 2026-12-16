import { useEffect, useRef, useState } from 'react'
import { CalendarDays } from 'lucide-react'

type DateTimeInputProps = {
  value?: string
  defaultValue?: string
  onChange?: (value: string) => void
  name?: string
  required?: boolean
  disabled?: boolean
  validationMode?: 'native' | 'manual'
  onValidityChange?: (valid: boolean) => void
  ariaLabel?: string
}

function formatDateTime(value: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(value)
  return match ? `${match[3]}/${match[2]}/${match[1]} ${match[4]}:${match[5]}` : ''
}

function parseDateTime(value: string): string | null {
  const match = /^(\d{2})\/(\d{2})\/(\d{4}) (\d{2}):(\d{2})$/.exec(value)
  if (!match) return null
  const [, dayText, monthText, yearText, hourText, minuteText] = match
  const day = Number(dayText)
  const month = Number(monthText)
  const year = Number(yearText)
  const hour = Number(hourText)
  const minute = Number(minuteText)
  const daysInMonth = new Date(Date.UTC(year, month, 0)).getUTCDate()
  if (month < 1 || month > 12 || day < 1 || day > daysInMonth || hour > 23 || minute > 59) return null
  return `${yearText}-${monthText}-${dayText}T${hourText}:${minuteText}`
}

function maskDateTime(value: string): string {
  const digits = value.replace(/\D/g, '').slice(0, 12)
  const date = digits.slice(0, 8)
  let formattedDate = date
  if (date.length > 2 && date.length <= 4) formattedDate = `${date.slice(0, 2)}/${date.slice(2)}`
  if (date.length > 4) formattedDate = `${date.slice(0, 2)}/${date.slice(2, 4)}/${date.slice(4)}`
  const time = digits.slice(8)
  if (!time) return formattedDate
  let formattedTime = time
  if (time.length > 2) formattedTime = `${time.slice(0, 2)}:${time.slice(2)}`
  return `${formattedDate} ${formattedTime}`
}

export function DateTimeInput({ value, defaultValue = '', onChange, name, required = false, disabled = false,
  validationMode = 'native', onValidityChange, ariaLabel = 'Thời điểm (dd/mm/yyyy HH:mm)' }: Readonly<DateTimeInputProps>) {
  const controlled = value !== undefined
  const [internalValue, setInternalValue] = useState(value ?? defaultValue)
  const currentValue = controlled ? value : internalValue
  const [draft, setDraft] = useState(formatDateTime(currentValue))
  const [inputIsValid, setInputIsValid] = useState(true)
  const textInput = useRef<HTMLInputElement>(null)
  const picker = useRef<HTMLInputElement>(null)

  useEffect(() => {
    setDraft(formatDateTime(currentValue))
    textInput.current?.setCustomValidity('')
  }, [currentValue])

  function update(next: string) {
    if (!controlled) setInternalValue(next)
    onChange?.(next)
  }

  function reportValidity(valid: boolean) {
    setInputIsValid(valid)
    onValidityChange?.(valid)
  }

  function changeText(raw: string, input: HTMLInputElement) {
    const next = maskDateTime(raw)
    setDraft(next)
    if (!next) {
      const valid = !required
      input.setCustomValidity(validationMode === 'native' && !valid ? 'Vui lòng nhập thời điểm theo định dạng dd/mm/yyyy HH:mm.' : '')
      reportValidity(valid)
      update('')
      return
    }
    const parsed = parseDateTime(next)
    input.setCustomValidity(validationMode === 'native' && !parsed ? 'Nhập thời điểm hợp lệ theo định dạng dd/mm/yyyy HH:mm.' : '')
    reportValidity(parsed !== null)
    if (parsed) update(parsed)
  }

  function openPicker() {
    const input = picker.current
    if (!input || disabled) return
    if (typeof input.showPicker === 'function') input.showPicker()
    else input.click()
  }

  return <span className="date-input-control">
    {name && <input type="hidden" name={name} value={currentValue} disabled={disabled} />}
    <input ref={textInput} type="text" inputMode="numeric" autoComplete="off" placeholder="dd/mm/yyyy HH:mm"
      pattern="[0-9]{2}/[0-9]{2}/[0-9]{4} [0-9]{2}:[0-9]{2}" value={draft}
      required={required && validationMode === 'native'} disabled={disabled}
      aria-label={ariaLabel || undefined} aria-invalid={validationMode === 'manual' && !inputIsValid}
      onChange={event => changeText(event.target.value, event.currentTarget)}
      onBlur={event => {
        const valid = event.currentTarget.value ? parseDateTime(event.currentTarget.value) !== null : !required
        event.currentTarget.setCustomValidity(validationMode === 'native' && !valid
          ? 'Nhập thời điểm hợp lệ theo định dạng dd/mm/yyyy HH:mm.' : '')
        reportValidity(valid)
      }} />
    <span className="date-input-picker">
      <input ref={picker} className="date-input-native date-input-native--anchored" type="datetime-local" value={currentValue} disabled={disabled}
        tabIndex={-1} aria-hidden="true" onChange={event => {
          const next = event.target.value
          setDraft(formatDateTime(next))
          textInput.current?.setCustomValidity('')
          reportValidity(!!next || !required)
          update(next)
        }} />
      <button type="button" className="date-input-button" aria-label="Chọn ngày và giờ" title="Chọn ngày và giờ" disabled={disabled} onClick={openPicker}>
        <CalendarDays size={18} aria-hidden="true" />
      </button>
    </span>
  </span>
}
