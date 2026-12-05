import { useEffect, useState } from 'react'

export type Page = 'catalog' | 'sources' | 'menus' | 'parent-menus' | 'photo-review' | 'audit' | 'kitchen' | 'links' | 'accounts' | 'classes' | 'calendar' | 'portions' | 'absences' | 'meals' | 'profile'
const permissions: Record<Page, string[]> = {
  catalog: ['ADMIN', 'KITCHEN_STAFF'], audit: ['ADMIN'],
  'photo-review': ['ADMIN'],
  sources: ['ADMIN', 'KITCHEN_STAFF'], menus: ['ADMIN', 'KITCHEN_STAFF'], 'parent-menus': ['PARENT'],
  kitchen: ['ADMIN', 'KITCHEN_STAFF'],
  links: ['ADMIN', 'TEACHER', 'PARENT'], accounts: ['ADMIN'], classes: ['ADMIN', 'TEACHER'], calendar: ['ADMIN'],
export type Page = 'links' | 'accounts' | 'classes' | 'attendance' | 'calendar' | 'portions' | 'absences' | 'meals' | 'kitchen' | 'profile'
const permissions: Record<Page, string[]> = {
  links: ['ADMIN', 'TEACHER', 'PARENT'], accounts: ['ADMIN'], classes: ['ADMIN', 'TEACHER'], attendance: ['TEACHER'], calendar: ['ADMIN'],
  portions: ['ADMIN', 'TEACHER', 'KITCHEN_STAFF'], absences: ['PARENT'],
  meals: ['ADMIN', 'KITCHEN_STAFF'], kitchen: ['ADMIN', 'KITCHEN_STAFF'], profile: [],
}
export function pageFromHash(): Page | null {
  const path = window.location.hash.slice(2)
  return window.location.hash.startsWith('#/') && Object.hasOwn(permissions, path) ? path as Page : null
}
export function canOpenPage(page: Page, roles: string[]) {
  return page === 'profile' || permissions[page].some(role => roles.includes(role))
}
export function defaultPage(roles: string[]): Page {
  if (roles.includes('ADMIN')) return 'portions'
  if (roles.includes('PARENT')) return 'absences'
  if (roles.includes('KITCHEN_STAFF')) return 'kitchen'
  if (roles.includes('TEACHER')) return 'attendance'
  return 'profile'
}
export function usePageNavigation() {
  const [page, setPage] = useState<Page | null>(pageFromHash)
  useEffect(() => {
    const sync = () => setPage(pageFromHash())
    window.addEventListener('hashchange', sync)
    return () => window.removeEventListener('hashchange', sync)
  }, [])
  function navigate(next: Page, replace = false) {
    if (replace) window.history.replaceState(null, '', `#/${next}`)
    else if (window.location.hash !== `#/${next}`) window.location.hash = `/${next}`
    setPage(next)
  }
  return [page, navigate] as const
}
