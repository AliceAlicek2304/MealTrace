import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { Check, ChevronDown } from 'lucide-react'

export type ClaySelectTone = 'success' | 'danger'
export type ClaySelectOption = Readonly<{ value: string; label: string; tone?: ClaySelectTone }>

type ClaySelectProps = Readonly<{
  value: string
  options: ReadonlyArray<ClaySelectOption>
  onChange: (value: string) => void
  ariaLabel?: string
  disabled?: boolean
  id?: string
}>

export function ClaySelect({ value, options, onChange, ariaLabel, disabled = false, id }: ClaySelectProps) {
  const [open, setOpen] = useState(false)
  const selectedIndex = options.findIndex(option => option.value === value)
  const [activeIndex, setActiveIndex] = useState(() => Math.max(0, selectedIndex))
  const rootRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const listboxId = useId()

  useEffect(() => {
    if (!open) return
    function onPointerDown(event: MouseEvent) {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false)
    }
    function onKeyDown(event: globalThis.KeyboardEvent) {
      if (event.key === 'Escape') {
        setOpen(false)
        triggerRef.current?.focus()
      }
    }
    document.addEventListener('mousedown', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('mousedown', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open])

  function selectOption(nextValue: string) {
    if (nextValue !== value) onChange(nextValue)
    setOpen(false)
    triggerRef.current?.focus()
  }

  function handleKeyDown(event: KeyboardEvent<HTMLButtonElement>) {
    if (disabled || options.length === 0) return
    const currentActive = Math.min(Math.max(0, activeIndex), options.length - 1)
    if (event.key === 'ArrowDown') {
      event.preventDefault()
      if (!open) {
        setActiveIndex(Math.max(0, selectedIndex))
        setOpen(true)
      } else {
        setActiveIndex((currentActive + 1) % options.length)
      }
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      if (!open) {
        setActiveIndex(selectedIndex >= 0 ? selectedIndex : options.length - 1)
        setOpen(true)
      } else {
        setActiveIndex((currentActive - 1 + options.length) % options.length)
      }
    } else if (event.key === 'Home' && open) {
      event.preventDefault()
      setActiveIndex(0)
    } else if (event.key === 'End' && open) {
      event.preventDefault()
      setActiveIndex(options.length - 1)
    } else if ((event.key === 'Enter' || event.key === ' ') && open) {
      event.preventDefault()
      const option = options[currentActive]
      if (option) selectOption(option.value)
    } else if (event.key === 'Escape' && open) {
      event.preventDefault()
      event.stopPropagation()
      setOpen(false)
      triggerRef.current?.focus()
    } else if (event.key === 'Tab' && open) {
      setOpen(false)
    }
  }

  const selectedOption = selectedIndex >= 0 ? options[selectedIndex] : options[0]
  const safeActiveIndex = options.length ? Math.min(Math.max(0, activeIndex), options.length - 1) : 0

  return (
    <div ref={rootRef} className="clay-select">
      <button
        ref={triggerRef}
        id={id}
        type="button"
        className={`clay-select-trigger${open ? ' is-open' : ''}`}
        data-tone={selectedOption?.tone}
        disabled={disabled}
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={listboxId}
        aria-label={ariaLabel}
        onClick={() => {
          if (disabled) return
          setActiveIndex(Math.max(0, selectedIndex))
          setOpen(prev => !prev)
        }}
        onKeyDown={handleKeyDown}
      >
        <span className="clay-select-value">
          {selectedOption?.tone && <span className="clay-select-dot" aria-hidden="true" />}
          <span>{selectedOption?.label ?? ''}</span>
        </span>
        <ChevronDown size={16} className="clay-select-chevron" aria-hidden="true" />
      </button>
      {open && (
        <div id={listboxId} role="listbox" aria-label={ariaLabel} className="clay-select-menu">
          {options.map((option, index) => {
            const selected = option.value === value
            const active = index === safeActiveIndex
            return (
              <button
                key={option.value}
                type="button"
                role="option"
                tabIndex={-1}
                aria-selected={selected}
                data-tone={option.tone}
                className={`clay-select-option${selected ? ' is-selected' : ''}${active ? ' is-active' : ''}`}
                onMouseEnter={() => setActiveIndex(index)}
                onClick={() => selectOption(option.value)}
              >
                <span className="clay-select-option-label">
                  {option.tone && <span className="clay-select-dot" aria-hidden="true" />}
                  <span>{option.label}</span>
                </span>
                {selected && <Check size={16} aria-hidden="true" />}
              </button>
            )
          })}
        </div>
      )}
    </div>
  )
}
