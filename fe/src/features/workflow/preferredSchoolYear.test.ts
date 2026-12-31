import { describe, expect, it } from 'vitest'
import { preferredSchoolYear } from './preferredSchoolYear'

const year = (code: string, startDate: string | null, endDate: string | null) => ({ code, startDate, endDate })
const first = year('2026-2027', '2026-09-01', '2027-08-31')
const next = year('2027-2028', '2027-07-01', '2028-06-30')
const ended = year('2025-2026', '2025-09-01', '2026-05-31')
const unconfigured = year('2026-2027', null, null)

describe('preferredSchoolYear', () => {
  it.each([
    { name: 'selects the current configured year', years: [next, first], today: '2026-12-09', expected: '2026-2027' },
    { name: 'selects the latest active year when periods overlap', years: [first, next], today: '2027-07-15', expected: '2027-2028' },
    { name: 'selects the nearest upcoming year', years: [ended, next], today: '2026-07-01', expected: '2027-2028' },
    { name: 'ignores ended and unconfigured years', years: [ended, unconfigured], today: '2026-12-09', expected: '' },
  ])('$name', ({ years, today, expected }) => {
    expect(preferredSchoolYear(years, today)).toBe(expected)
  })
})
