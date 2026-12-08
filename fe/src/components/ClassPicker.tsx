import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { getScopeOptions } from '../features/access/authApi'
import { Pagination } from './Pagination'
import { api } from '../lib/api'

export function ClassPicker({ value, onChange, label = 'Lớp', required = false, disabled = false, compact = false, assignedOnly = false, showSchoolYear = false, schoolYear }: Readonly<{
  value: string; onChange: (id: string) => void; label?: string; required?: boolean; disabled?: boolean; compact?: boolean; assignedOnly?: boolean; showSchoolYear?: boolean; schoolYear?: string
}>) {
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const query = useQuery({ queryKey: ['scope-options', assignedOnly ? 'assigned-classes' : 'classes', search, page, value, schoolYear],
    queryFn: async () => {
      if (!assignedOnly) return getScopeOptions({ search, classPage: page, selectedClassIds: value })
      const rooms = (await api.get<{ id: string; name: string; schoolYear: string }[]>('/classes')).data
      const inYear = schoolYear === undefined ? rooms : rooms.filter(room => room.schoolYear === schoolYear)
      return { classes: inYear.filter(room => `${room.name} ${room.schoolYear}`.toLocaleLowerCase('vi').includes(search.toLocaleLowerCase('vi'))),
        selectedClasses: inYear.filter(room => room.id === value), students: [] }
    } })
  const options: { id: string; name: string; schoolYear?: string }[] = [...new Map([...(query.data?.selectedClasses ?? []), ...(query.data?.classes ?? [])].map(x => [x.id, x])).values()]
  const searchControls = <><label className="field">Tìm lớp<input disabled={disabled} value={search} placeholder="Tên lớp hoặc niên khóa" onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
    {(page > 1 || (query.data?.classTotal ?? 0) > 25) && <Pagination page={page} total={query.data?.classTotal ?? 0} pageSize={25} busy={query.isFetching || disabled} onChange={setPage} />}</>
  return <div className={`class-picker ${compact ? 'class-picker-compact' : ''}`}>
    {!compact && searchControls}
    <label className="field">{label}<select required={required} disabled={disabled || (schoolYear !== undefined && !schoolYear) || query.isPending || query.isError} value={value} onChange={e => onChange(e.target.value)}>
      <option value="">{required ? 'Chọn lớp' : 'Tất cả lớp'}</option>{options.map(x => <option key={x.id} value={x.id}>{x.name}{showSchoolYear && x.schoolYear ? ` · ${x.schoolYear}` : ''}</option>)}</select></label>
    {query.isError && <p className="error">Không tải được lớp.</p>}
    {compact && <details className="picker-search"><summary>Tìm lớp khác</summary>{searchControls}</details>}
  </div>
}
