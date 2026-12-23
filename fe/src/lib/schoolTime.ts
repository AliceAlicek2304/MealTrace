export const schoolTimeZone = 'Asia/Ho_Chi_Minh'

export function isUnavailableMealPeriod(from: string, to: string, unavailable: string[] = []): boolean {
  const days = (Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86400000 + 1
  return days > 0 && new Set(unavailable.filter(date => date >= from && date <= to)).size === days
}

export function earlierSchoolDate(left: string, right: string): string {
  if (left < right) return left
  return right
}

export function laterSchoolDate(left: string, right: string): string {
  if (left > right) return left
  return right
}

export function schoolDate(value: string): string {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)
  if (!match) return '—'
  return `${match[3]}/${match[2]}/${match[1]}`
}

export function parseSchoolDate(value: string): string | null {
  const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value)
  if (!match) return null
  const [, dayText, monthText, yearText] = match
  const day = Number(dayText)
  const month = Number(monthText)
  const year = Number(yearText)
  const daysInMonth = new Date(Date.UTC(year, month, 0)).getUTCDate()
  if (month < 1 || month > 12 || day < 1 || day > daysInMonth) return null
  return `${yearText}-${monthText}-${dayText}`
}

export function schoolToday(now: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat('en-CA', { timeZone: schoolTimeZone, year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(now)
  const part = (type: string) => parts.find(value => value.type === type)!.value
  return `${part('year')}-${part('month')}-${part('day')}`
}

export function schoolDateTime(value: string): string {
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return '—'
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone: schoolTimeZone,
    day: '2-digit', month: '2-digit', year: 'numeric',
    hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(date)
  const part = (type: string) => parts.find(value => value.type === type)!.value
  return `${part('day')}/${part('month')}/${part('year')} ${part('hour')}:${part('minute')}`
}

export function schoolTime(value: string): string {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? '—' : date.toLocaleTimeString('vi-VN', { timeZone: schoolTimeZone, hour: '2-digit', minute: '2-digit' })
}

export type MealSessionCode = 'Breakfast' | 'Lunch' | 'Snack'
export type AbsenceCutoffPreviewMode = 'ACTUAL' | 'PARTIAL_ACTUAL' | 'ESTIMATED_SCHEDULE'
export type ScheduledMealSession = { date: string; mealType: MealSessionCode; cutoffAt?: string }
export type AbsenceCutoffSessionPreview = { date: string; mealType: MealSessionCode; cutoffAt: string }
export type AbsenceCutoffPreview = {
  totalDays: number
  servingDays: number
  lateSessions: AbsenceCutoffSessionPreview[]
  timelySessionsCount: number
  nextTimelySessions: AbsenceCutoffSessionPreview[]
  status: 'NONE' | 'ALL_TIMELY' | 'PARTIAL_LATE' | 'ALL_LATE'
  mode: AbsenceCutoffPreviewMode
  unscheduledServingDays: number
}

const mealSessions: readonly MealSessionCode[] = ['Breakfast', 'Lunch', 'Snack']
const mealSessionOrder: Record<MealSessionCode, number> = { Breakfast: 0, Lunch: 1, Snack: 2 }
const maxCutoffPreviewDays = 400
const maxNextTimelySessions = 3

function isMealSessionCode(value: unknown): value is MealSessionCode {
  return value === 'Breakfast' || value === 'Lunch' || value === 'Snack'
}

function hasValidTimestamp(value: string | undefined): value is string {
  return typeof value === 'string' && value.trim().length > 0 && Number.isFinite(Date.parse(value))
}

function parseIsoDateParts(value: string): { year: number; month: number; day: number } | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value)
  if (!match) return null
  const year = Number(match[1])
  const month = Number(match[2])
  const day = Number(match[3])
  const daysInMonth = new Date(Date.UTC(year, month, 0)).getUTCDate()
  if (month < 1 || month > 12 || day < 1 || day > daysInMonth) return null
  return { year, month, day }
}

function formatUtcIsoDate(utcMs: number): string {
  const date = new Date(utcMs)
  const year = String(date.getUTCFullYear()).padStart(4, '0')
  const month = String(date.getUTCMonth() + 1).padStart(2, '0')
  const day = String(date.getUTCDate()).padStart(2, '0')
  return `${year}-${month}-${day}`
}

export function sessionCutoffIso(date: string, mealType: MealSessionCode): string {
  const parts = parseIsoDateParts(date)
  if (!parts) return ''
  if (mealType === 'Breakfast') {
    const previousDay = formatUtcIsoDate(Date.UTC(parts.year, parts.month - 1, parts.day - 1))
    return `${previousDay}T21:00:00+07:00`
  }
  return `${date}T07:00:00+07:00`
}

export function previewAbsenceCutoffs(
  fromDate: string,
  toDate: string,
  unavailableDates: string[] = [],
  now: Date = new Date(),
  actualSessions?: readonly ScheduledMealSession[] | null,
): AbsenceCutoffPreview {
  const fromParts = parseIsoDateParts(fromDate)
  const toParts = parseIsoDateParts(toDate)
  const nowMs = now.getTime()
  if (!fromParts || !toParts || fromDate > toDate || !Number.isFinite(nowMs)) {
    return {
      totalDays: 0,
      servingDays: 0,
      lateSessions: [],
      timelySessionsCount: 0,
      nextTimelySessions: [],
      status: 'NONE',
      mode: 'ESTIMATED_SCHEDULE',
      unscheduledServingDays: 0,
    }
  }

  const unavailableSet = new Set(unavailableDates)
  const startMs = Date.UTC(fromParts.year, fromParts.month - 1, fromParts.day)
  const endMs = Date.UTC(toParts.year, toParts.month - 1, toParts.day)
  const totalCalendarDays = Math.round((endMs - startMs) / 86400000) + 1
  const cappedDays = Math.min(totalCalendarDays, maxCutoffPreviewDays)

  const servingDates: string[] = []
  const servingDateSet = new Set<string>()
  for (let offset = 0; offset < cappedDays; offset++) {
    const date = formatUtcIsoDate(startMs + offset * 86400000)
    if (unavailableSet.has(date)) continue
    servingDates.push(date)
    servingDateSet.add(date)
  }

  const totalDays = cappedDays
  const servingDays = servingDates.length
  const lateSessions: AbsenceCutoffSessionPreview[] = []
  const nextTimelySessions: AbsenceCutoffSessionPreview[] = []
  let timelySessionsCount = 0

  const dedupedActual = new Map<string, ScheduledMealSession>()
  if (actualSessions?.length) {
    for (const session of actualSessions) {
      if (!session || !isMealSessionCode(session.mealType) || !servingDateSet.has(session.date)) continue
      const key = `${session.date}|${session.mealType}`
      const existing = dedupedActual.get(key)
      if (!existing || (!hasValidTimestamp(existing.cutoffAt) && hasValidTimestamp(session.cutoffAt))) {
        dedupedActual.set(key, session)
      }
    }
  }

  if (dedupedActual.size > 0) {
    const sortedActual = Array.from(dedupedActual.values()).sort((left, right) => {
      if (left.date !== right.date) return left.date < right.date ? -1 : 1
      return mealSessionOrder[left.mealType] - mealSessionOrder[right.mealType]
    })
    const scheduledDateSet = new Set<string>()
    for (const session of sortedActual) {
      scheduledDateSet.add(session.date)
      const cutoffAt = hasValidTimestamp(session.cutoffAt)
        ? session.cutoffAt
        : sessionCutoffIso(session.date, session.mealType)
      const cutoffMs = Date.parse(cutoffAt)
      if (cutoffMs <= nowMs) {
        lateSessions.push({ date: session.date, mealType: session.mealType, cutoffAt })
      } else {
        timelySessionsCount += 1
        if (nextTimelySessions.length < maxNextTimelySessions) {
          nextTimelySessions.push({ date: session.date, mealType: session.mealType, cutoffAt })
        }
      }
    }

    let unscheduledServingDays = 0
    let hasFutureUnscheduledDay = false
    for (const date of servingDates) {
      if (scheduledDateSet.has(date)) continue
      unscheduledServingDays += 1
      if (!hasFutureUnscheduledDay && Date.parse(sessionCutoffIso(date, 'Lunch')) > nowMs) {
        hasFutureUnscheduledDay = true
      }
    }

    const mode: AbsenceCutoffPreviewMode = unscheduledServingDays === 0 ? 'ACTUAL' : 'PARTIAL_ACTUAL'
    let status: AbsenceCutoffPreview['status'] = 'NONE'
    if (mode === 'PARTIAL_ACTUAL' && hasFutureUnscheduledDay) {
      status = lateSessions.length > 0 ? 'PARTIAL_LATE' : 'ALL_TIMELY'
    } else if (timelySessionsCount === 0 && lateSessions.length === 0) {
      status = 'NONE'
    } else if (lateSessions.length === 0) {
      status = 'ALL_TIMELY'
    } else if (timelySessionsCount === 0) {
      status = 'ALL_LATE'
    } else {
      status = 'PARTIAL_LATE'
    }

    return {
      totalDays,
      servingDays,
      lateSessions,
      timelySessionsCount,
      nextTimelySessions,
      status,
      mode,
      unscheduledServingDays,
    }
  }

  let allFutureDaysTimely = false
  for (const date of servingDates) {
    if (allFutureDaysTimely) {
      timelySessionsCount += mealSessions.length
      if (nextTimelySessions.length < maxNextTimelySessions) {
        for (const mealType of mealSessions) {
          if (nextTimelySessions.length >= maxNextTimelySessions) break
          nextTimelySessions.push({ date, mealType, cutoffAt: sessionCutoffIso(date, mealType) })
        }
      }
      continue
    }

    let dayLateCount = 0
    for (const mealType of mealSessions) {
      const cutoffAt = sessionCutoffIso(date, mealType)
      const cutoffMs = Date.parse(cutoffAt)
      if (cutoffMs <= nowMs) {
        lateSessions.push({ date, mealType, cutoffAt })
        dayLateCount += 1
      } else {
        timelySessionsCount += 1
        if (nextTimelySessions.length < maxNextTimelySessions) {
          nextTimelySessions.push({ date, mealType, cutoffAt })
        }
      }
    }
    if (dayLateCount === 0) allFutureDaysTimely = true
  }

  let status: AbsenceCutoffPreview['status'] = 'NONE'
  if (timelySessionsCount === 0 && lateSessions.length === 0) status = 'NONE'
  else if (lateSessions.length === 0) status = 'ALL_TIMELY'
  else if (timelySessionsCount === 0) status = 'ALL_LATE'
  else status = 'PARTIAL_LATE'

  return {
    totalDays,
    servingDays,
    lateSessions,
    timelySessionsCount,
    nextTimelySessions,
    status,
    mode: 'ESTIMATED_SCHEDULE',
    unscheduledServingDays: servingDays,
  }
}
