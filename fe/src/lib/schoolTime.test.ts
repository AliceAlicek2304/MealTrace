import { describe, expect, it } from 'vitest'
import {
  earlierSchoolDate,
  isUnavailableMealPeriod,
  laterSchoolDate,
  previewAbsenceCutoffs,
  schoolDateTime,
  schoolTime,
  schoolToday,
  sessionCutoffIso,
} from './schoolTime'

describe('School timezone', () => {
  it('blocks only periods entirely without school meals, including duplicate dates and month boundaries', () => {
    const closed = ['2026-10-31', '2026-11-01', '2026-11-01']
    expect(isUnavailableMealPeriod('2026-10-31', '2026-10-31', closed)).toBe(true)
    expect(isUnavailableMealPeriod('2026-10-31', '2026-11-01', closed)).toBe(true)
    expect(isUnavailableMealPeriod('2026-10-31', '2026-11-02', closed)).toBe(false)
    expect(isUnavailableMealPeriod('2026-10-31', '2026-11-01')).toBe(false)
    expect(isUnavailableMealPeriod('', '', closed)).toBe(false)
  })
  it('uses the school date across the UTC midnight boundary', () => {
    expect(schoolToday(new Date('2026-10-05T18:00:00Z'))).toBe('2026-10-06')
    expect(schoolTime('2026-10-06T00:30:00Z')).toBe('07:30')
    expect(schoolDateTime('2026-10-06T00:30:00Z')).toContain('07:30')
  })
  it('shows a placeholder for invalid timestamps', () => {
    expect(schoolDateTime('invalid')).toBe('—')
    expect(schoolTime('invalid')).toBe('—')
  })
  it('keeps ISO dates as strings when limiting a date range across month and year boundaries', () => {
    expect(earlierSchoolDate('2027-01-01', '2026-12-31')).toBe('2026-12-31')
    expect(laterSchoolDate('2026-09-30', '2026-10-01')).toBe('2026-10-01')
    expect(earlierSchoolDate('2026-10-01', '2026-10-01')).toBe('2026-10-01')
    expect(laterSchoolDate('2026-10-01', '2026-10-01')).toBe('2026-10-01')
  })

  it('computes per-session cutoffs in UTC+7 across month, leap-year and year boundaries', () => {
    expect(sessionCutoffIso('2026-03-01', 'Breakfast')).toBe('2026-02-28T21:00:00+07:00')
    expect(sessionCutoffIso('2024-03-01', 'Breakfast')).toBe('2024-02-29T21:00:00+07:00')
    expect(sessionCutoffIso('2027-01-01', 'Breakfast')).toBe('2026-12-31T21:00:00+07:00')
    expect(sessionCutoffIso('2026-10-06', 'Lunch')).toBe('2026-10-06T07:00:00+07:00')
    expect(sessionCutoffIso('2026-10-06', 'Snack')).toBe('2026-10-06T07:00:00+07:00')
    expect(sessionCutoffIso('2026-02-30', 'Lunch')).toBe('')
  })

  it('marks Breakfast as late and Lunch/Snack as timely at 06:30+07:00 on a serving day', () => {
    const preview = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-06T06:30:00+07:00'))
    expect(preview.status).toBe('PARTIAL_LATE')
    expect(preview.totalDays).toBe(1)
    expect(preview.servingDays).toBe(1)
    expect(preview.lateSessions).toEqual([
      { date: '2026-10-06', mealType: 'Breakfast', cutoffAt: '2026-10-05T21:00:00+07:00' },
    ])
    expect(preview.timelySessionsCount).toBe(2)
    expect(preview.nextTimelySessions).toEqual([
      { date: '2026-10-06', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00' },
      { date: '2026-10-06', mealType: 'Snack', cutoffAt: '2026-10-06T07:00:00+07:00' },
    ])
  })

  it('treats < cutoff as timely and >= cutoff as late at exact 07:00 and 21:00 boundaries', () => {
    const beforeDayCutoff = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-06T06:59:59+07:00'))
    expect(beforeDayCutoff.status).toBe('PARTIAL_LATE')
    expect(beforeDayCutoff.lateSessions.map(x => x.mealType)).toEqual(['Breakfast'])
    expect(beforeDayCutoff.timelySessionsCount).toBe(2)

    const atDayCutoff = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-06T07:00:00+07:00'))
    expect(atDayCutoff.status).toBe('ALL_LATE')
    expect(atDayCutoff.lateSessions.map(x => x.mealType)).toEqual(['Breakfast', 'Lunch', 'Snack'])
    expect(atDayCutoff.timelySessionsCount).toBe(0)

    const beforeBreakfastCutoff = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-05T20:59:59+07:00'))
    expect(beforeBreakfastCutoff.status).toBe('ALL_TIMELY')
    expect(beforeBreakfastCutoff.lateSessions).toEqual([])
    expect(beforeBreakfastCutoff.timelySessionsCount).toBe(3)

    const atBreakfastCutoff = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-05T21:00:00+07:00'))
    expect(atBreakfastCutoff.status).toBe('PARTIAL_LATE')
    expect(atBreakfastCutoff.lateSessions).toEqual([
      { date: '2026-10-06', mealType: 'Breakfast', cutoffAt: '2026-10-05T21:00:00+07:00' },
    ])
    expect(atBreakfastCutoff.timelySessionsCount).toBe(2)
  })

  it('returns ALL_LATE for a single day at 08:00+07:00 and PARTIAL_LATE across today and tomorrow', () => {
    const now = new Date('2026-10-06T08:00:00+07:00')
    const singleDay = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], now)
    expect(singleDay.status).toBe('ALL_LATE')
    expect(singleDay.timelySessionsCount).toBe(0)
    expect(singleDay.lateSessions).toHaveLength(3)
    expect(singleDay.nextTimelySessions).toEqual([])

    const twoDays = previewAbsenceCutoffs('2026-10-06', '2026-10-07', [], now)
    expect(twoDays.status).toBe('PARTIAL_LATE')
    expect(twoDays.totalDays).toBe(2)
    expect(twoDays.servingDays).toBe(2)
    expect(twoDays.lateSessions.map(x => `${x.date}:${x.mealType}`)).toEqual([
      '2026-10-06:Breakfast',
      '2026-10-06:Lunch',
      '2026-10-06:Snack',
    ])
    expect(twoDays.timelySessionsCount).toBe(3)
    expect(twoDays.nextTimelySessions).toEqual([
      { date: '2026-10-07', mealType: 'Breakfast', cutoffAt: '2026-10-06T21:00:00+07:00' },
      { date: '2026-10-07', mealType: 'Lunch', cutoffAt: '2026-10-07T07:00:00+07:00' },
      { date: '2026-10-07', mealType: 'Snack', cutoffAt: '2026-10-07T07:00:00+07:00' },
    ])
  })

  it('excludes unavailableMealDates and handles invalid or all-closed ranges', () => {
    const now = new Date('2026-10-06T08:00:00+07:00')

    const futureSkipped = previewAbsenceCutoffs('2026-10-06', '2026-10-07', ['2026-10-07', '2026-10-07'], now)
    expect(futureSkipped.status).toBe('ALL_LATE')
    expect(futureSkipped.totalDays).toBe(2)
    expect(futureSkipped.servingDays).toBe(1)
    expect(futureSkipped.lateSessions).toHaveLength(3)
    expect(futureSkipped.timelySessionsCount).toBe(0)

    const allSkipped = previewAbsenceCutoffs('2026-10-06', '2026-10-07', ['2026-10-06', '2026-10-07'], now)
    expect(allSkipped).toEqual({
      totalDays: 2,
      servingDays: 0,
      lateSessions: [],
      timelySessionsCount: 0,
      nextTimelySessions: [],
      status: 'NONE',
      mode: 'ESTIMATED_SCHEDULE',
      unscheduledServingDays: 0,
    })

    const todaySkipped = previewAbsenceCutoffs('2026-10-06', '2026-10-07', ['2026-10-06'], now)
    expect(todaySkipped.status).toBe('ALL_TIMELY')
    expect(todaySkipped.servingDays).toBe(1)
    expect(todaySkipped.timelySessionsCount).toBe(3)

    expect(previewAbsenceCutoffs('2026-10-08', '2026-10-06', [], now).status).toBe('NONE')
    expect(previewAbsenceCutoffs('', '2026-10-06', [], now).status).toBe('NONE')
    expect(previewAbsenceCutoffs('2026-10-06', '2026-02-30', [], now).status).toBe('NONE')
  })

  it('aggregates full academic year ranges while capping nextTimelySessions', () => {
    const yearPreview = previewAbsenceCutoffs(
      '2026-09-01',
      '2027-05-31',
      ['2026-09-05', '2026-09-06'],
      new Date('2026-08-25T10:00:00+07:00'),
    )
    expect(yearPreview.status).toBe('ALL_TIMELY')
    expect(yearPreview.totalDays).toBe(273)
    expect(yearPreview.servingDays).toBe(271)
    expect(yearPreview.timelySessionsCount).toBe(271 * 3)
    expect(yearPreview.nextTimelySessions).toHaveLength(3)
    expect(yearPreview.nextTimelySessions[0]).toEqual({
      date: '2026-09-01',
      mealType: 'Breakfast',
      cutoffAt: '2026-08-31T21:00:00+07:00',
    })
  })

  it('uses ACTUAL scheduled meal sessions when all serving days are scheduled (e.g. 5 sessions across 2 days)', () => {
    const now = new Date('2026-10-06T10:00:00+07:00')
    const preview = previewAbsenceCutoffs(
      '2026-10-06',
      '2026-10-07',
      [],
      now,
      [
        { date: '2026-10-07', mealType: 'Snack' },
        { date: '2026-10-06', mealType: 'Lunch' },
        { date: '2026-10-06', mealType: 'Breakfast' },
        { date: '2026-10-06', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00' },
        { date: '2026-10-07', mealType: 'Breakfast' },
        { date: '2026-10-07', mealType: 'Lunch' },
        { date: '2026-10-08', mealType: 'Lunch' }, // outside range, ignored
      ],
    )

    expect(preview.mode).toBe('ACTUAL')
    expect(preview.unscheduledServingDays).toBe(0)
    expect(preview.totalDays).toBe(2)
    expect(preview.servingDays).toBe(2)
    expect(preview.status).toBe('PARTIAL_LATE')
    expect(preview.lateSessions).toEqual([
      { date: '2026-10-06', mealType: 'Breakfast', cutoffAt: '2026-10-05T21:00:00+07:00' },
      { date: '2026-10-06', mealType: 'Lunch', cutoffAt: '2026-10-06T07:00:00+07:00' },
    ])
    expect(preview.timelySessionsCount).toBe(3)
    expect(preview.nextTimelySessions).toEqual([
      { date: '2026-10-07', mealType: 'Breakfast', cutoffAt: '2026-10-06T21:00:00+07:00' },
      { date: '2026-10-07', mealType: 'Lunch', cutoffAt: '2026-10-07T07:00:00+07:00' },
      { date: '2026-10-07', mealType: 'Snack', cutoffAt: '2026-10-07T07:00:00+07:00' },
    ])
  })

  it('uses PARTIAL_ACTUAL and avoids ALL_LATE when unscheduled future serving days exist', () => {
    const now = new Date('2026-10-06T10:00:00+07:00')
    const preview = previewAbsenceCutoffs(
      '2026-10-06',
      '2026-10-07',
      [],
      now,
      [
        { date: '2026-10-06', mealType: 'Breakfast' },
        { date: '2026-10-06', mealType: 'Lunch' },
      ],
    )

    expect(preview.mode).toBe('PARTIAL_ACTUAL')
    expect(preview.unscheduledServingDays).toBe(1)
    expect(preview.lateSessions).toHaveLength(2)
    expect(preview.timelySessionsCount).toBe(0)
    expect(preview.status).toBe('PARTIAL_LATE')

    const timelyTodayWithUnscheduledTomorrow = previewAbsenceCutoffs(
      '2026-10-06',
      '2026-10-07',
      [],
      new Date('2026-10-05T20:00:00+07:00'),
      [{ date: '2026-10-06', mealType: 'Breakfast' }],
    )
    expect(timelyTodayWithUnscheduledTomorrow.mode).toBe('PARTIAL_ACTUAL')
    expect(timelyTodayWithUnscheduledTomorrow.status).toBe('ALL_TIMELY')
  })

  it('falls back to ESTIMATED_SCHEDULE when actualSessions is empty, null, or undefined and honors < / >= boundaries', () => {
    const emptyActual = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-06T06:59:59+07:00'), [])
    expect(emptyActual.mode).toBe('ESTIMATED_SCHEDULE')
    expect(emptyActual.unscheduledServingDays).toBe(1)
    expect(emptyActual.status).toBe('PARTIAL_LATE')
    expect(emptyActual.timelySessionsCount).toBe(2)

    const nullActualAtBoundary = previewAbsenceCutoffs('2026-10-06', '2026-10-06', [], new Date('2026-10-06T07:00:00+07:00'), null)
    expect(nullActualAtBoundary.mode).toBe('ESTIMATED_SCHEDULE')
    expect(nullActualAtBoundary.status).toBe('ALL_LATE')
    expect(nullActualAtBoundary.lateSessions).toHaveLength(3)
    expect(nullActualAtBoundary.timelySessionsCount).toBe(0)
  })
})
