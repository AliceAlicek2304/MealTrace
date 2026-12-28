import { describe, expect, it } from 'vitest'
import { preferredSchoolYear } from './preferredSchoolYear'

describe('preferredSchoolYear', () => {
  it('selects the current configured school year', () => {
    expect(preferredSchoolYear([
      { code: '2027-2028', startDate: '2027-09-01', endDate: '2028-05-31' },
      { code: '2026-2027', startDate: '2026-09-01', endDate: '2027-05-31' },
    ], '2026-12-09')).toBe('2026-2027')
  })
  it('selects the active year with the latest start when configured periods overlap', () => {
    expect(preferredSchoolYear([
      { code: '2026-2027', startDate: '2026-09-01', endDate: '2027-08-31' },
      { code: '2027-2028', startDate: '2027-07-01', endDate: '2028-06-30' },
    ], '2027-07-15')).toBe('2027-2028')
  })
  it('selects the nearest upcoming year when no year is active', () => {
    expect(preferredSchoolYear([
      { code: '2025-2026', startDate: '2025-09-01', endDate: '2026-05-31' },
      { code: '2027-2028', startDate: '2027-09-01', endDate: '2028-05-31' },
    ], '2026-07-01')).toBe('2027-2028')
  })
  it('does not select an ended or unconfigured year', () => {
    expect(preferredSchoolYear([
      { code: '2025-2026', startDate: '2025-09-01', endDate: '2026-05-31' },
      { code: '2026-2027', startDate: null, endDate: null },
    ], '2026-12-09')).toBe('')
  })
})
