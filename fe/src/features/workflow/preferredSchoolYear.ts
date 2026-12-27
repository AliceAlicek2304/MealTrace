type SchoolYear = { code: string; startDate: string | null; endDate: string | null }

export function preferredSchoolYear(years: SchoolYear[], today: string): string {
  const available = years.filter(year => year.startDate && year.endDate && year.endDate >= today)
    .sort((a, b) => (a.startDate ?? '').localeCompare(b.startDate ?? ''))
  return available.find(year => year.startDate! <= today)?.code ?? available[0]?.code ?? ''
}
