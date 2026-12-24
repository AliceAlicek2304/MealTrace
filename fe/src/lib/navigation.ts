import { useEffect, useState } from 'react'
import { schoolToday } from './schoolTime'

export type Page =
  | 'catalog'
  | 'sources'
  | 'menus'
  | 'parent-menus'
  | 'photo-review'
  | 'food-samples'
  | 'audit'
  | 'kitchen'
  | 'links'
  | 'accounts'
  | 'classes'
  | 'attendance'
  | 'calendar'
  | 'portions'
  | 'absences'
  | 'meals'
  | 'reports'
  | 'profile'

export type PortionsDeepLink = {
  mealId?: string
  date?: string
  classId?: string
  tab?: 'portions' | 'exceptions' | 'amendments'
  q?: string
}

const permissions: Record<Page, string[]> = {
  catalog: ['ADMIN', 'KITCHEN_STAFF'],
  audit: ['ADMIN'],
  'photo-review': ['ADMIN'],
  'food-samples': ['ADMIN', 'KITCHEN_STAFF'],
  reports: ['ADMIN'],
  sources: ['ADMIN', 'KITCHEN_STAFF'],
  menus: ['ADMIN', 'KITCHEN_STAFF'],
  'parent-menus': ['PARENT'],
  kitchen: ['ADMIN', 'KITCHEN_STAFF'],
  links: ['ADMIN', 'TEACHER', 'PARENT'],
  accounts: ['ADMIN'],
  classes: ['ADMIN', 'TEACHER'],
  attendance: ['ADMIN', 'TEACHER'],
  calendar: ['ADMIN'],
  portions: ['ADMIN', 'TEACHER', 'KITCHEN_STAFF'],
  absences: ['PARENT'],
  meals: ['ADMIN', 'KITCHEN_STAFF'],
  profile: [],
}

export function pageFromHash(): Page | null {
  const [path, query] = window.location.hash.slice(2).split('?', 2)
  return window.location.hash.startsWith('#/') &&
    (query === undefined || path === 'reports' || path === 'portions') &&
    Object.hasOwn(permissions, path)
    ? path as Page
    : null
}

export function parsePortionsHashIntent(hash = window.location.hash): PortionsDeepLink {
  if (!hash.startsWith('#/')) return {}
  const [path, query] = hash.slice(2).split('?', 2)
  if (path !== 'portions' || !query) return {}
  const params = new URLSearchParams(query)
  const mealId = params.get('mealId')?.trim() || undefined
  const date = params.get('date')?.trim() || undefined
  const classId = params.get('classId')?.trim() || undefined
  const rawTab = params.get('tab')?.trim()
  const tab = rawTab === 'portions' || rawTab === 'exceptions' || rawTab === 'amendments' ? rawTab : undefined
  const q = params.get('q')?.trim() || undefined
  return {
    ...(mealId ? { mealId } : {}),
    ...(date ? { date } : {}),
    ...(classId ? { classId } : {}),
    ...(tab ? { tab } : {}),
    ...(q ? { q } : {}),
  }
}

export function portionsHash(intent: PortionsDeepLink): string {
  const params = new URLSearchParams()
  if (intent.mealId) params.set('mealId', intent.mealId)
  if (intent.date) params.set('date', intent.date)
  if (intent.classId) params.set('classId', intent.classId)
  if (intent.tab) params.set('tab', intent.tab)
  if (intent.q) params.set('q', intent.q)
  const query = params.toString()
  return query ? `#/portions?${query}` : '#/portions'
}

export function canOpenPage(page: Page, roles: string[], inspectorAccessUntil?: string | null) {
  return page === 'profile' || permissions[page].some(role => roles.includes(role)) ||
    (page === 'reports' && roles.length === 0 && !!inspectorAccessUntil && inspectorAccessUntil.slice(0, 10) >= schoolToday())
}

export function defaultPage(roles: string[], inspectorAccessUntil?: string | null): Page {
  if (roles.includes('ADMIN')) return 'portions'
  if (roles.includes('PARENT')) return 'absences'
  if (roles.some(role => ['TEACHER', 'KITCHEN_STAFF'].includes(role))) return 'portions'
  return canOpenPage('reports', roles, inspectorAccessUntil) ? 'reports' : 'profile'
}

export function usePageNavigation() {
  const [page, setPage] = useState<Page | null>(pageFromHash)
  useEffect(() => {
    const sync = () => setPage(pageFromHash())
    window.addEventListener('hashchange', sync)
    return () => window.removeEventListener('hashchange', sync)
  }, [])
  function navigate(next: Page, replace = false) {
    if (replace) {
      if (pageFromHash() !== next) window.history.replaceState(null, '', `#/${next}`)
    } else if (window.location.hash !== `#/${next}`) {
      window.location.hash = `/${next}`
    }
    setPage(next)
  }
  return [page, navigate] as const
}
