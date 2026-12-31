type SchoolYear = { code: string; startDate: string | null; endDate: string | null }

export function preferredSchoolYear(years: SchoolYear[], today: string): string {
  const available = years.filter(year => year.startDate && year.endDate && year.endDate >= today)
    .sort((a, b) => (a.startDate ?? '').localeCompare(b.startDate ?? ''))
  const active = available.filter(year => year.startDate! <= today)
  return active.at(-1)?.code ?? available[0]?.code ?? ''
}
