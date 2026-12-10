import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { getScopeOptions } from './authApi'
import { ClassPicker } from '../../components/ClassPicker'
import { Pagination } from '../../components/Pagination'

export function ScopePicker({ kind, selected, onChange }: Readonly<{ kind: 'classes' | 'students'; selected: string[]; onChange: (ids: string[]) => void }>) {
  const [search, setSearch] = useState('')
  const [classId, setClassId] = useState('')
  const [page, setPage] = useState(1)
  const query = useQuery({ queryKey: ['scope-options', kind, search, classId, page, selected.join(',')],
    queryFn: () => getScopeOptions({ search, classId: classId || undefined, classPage: kind === 'classes' ? page : 1,
      studentPage: kind === 'students' ? page : 1, selectedClassIds: kind === 'classes' ? selected.join(',') : undefined,
      selectedStudentIds: kind === 'students' ? selected.join(',') : undefined }) })
  const items = query.data?.[kind] ?? []
  const chosen = (kind === 'classes' ? query.data?.selectedClasses : query.data?.selectedStudents) ?? []
  let results
  if (query.isPending) results = <p>Đang tải…</p>
  else if (query.isError) results = <p className="error">Không tải được phạm vi. Hãy thử lại.</p>
  else results = <div className="inline-choices">{items.filter(x => !selected.includes(x.id)).map(x => <label key={x.id}><input type="checkbox" checked={false} onChange={() => toggle(x.id)} /> {x.name}</label>)}{!items.length && <p>Không có kết quả.</p>}</div>
  const toggle = (id: string) => onChange(selected.includes(id) ? selected.filter(x => x !== id) : [...selected, id])
  const placeholder = kind === 'classes' ? 'Tên lớp hoặc niên khóa (VD: Lớp demo)' : 'Mã trẻ hoặc họ tên (VD: HS-DEMO-0001)'
  return <div className="scope-picker">
    <div className="scope-filter-grid">
      <label className="field">Tìm {kind === 'classes' ? 'lớp / niên khóa' : 'mã hoặc tên trẻ'}<input placeholder={placeholder} value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
      {kind === 'students' && <ClassPicker value={classId} onChange={id => { setClassId(id); setPage(1) }} label="Lọc trẻ theo lớp hiện tại" />}
    </div>
    <div className="scope-summary-bar">
      <span className="scope-count-pill">Đã chọn: {selected.length}</span>
      {selected.length > 0 && <button type="button" className="button secondary scope-clear-btn" onClick={() => onChange([])}>Bỏ chọn tất cả</button>}
    </div>
    <div className="scope-box">
      {chosen.length > 0 && <div className="inline-choices">{chosen.map(x => <label key={x.id}><input type="checkbox" checked onChange={() => toggle(x.id)} /> {x.name}</label>)}</div>}
      {results}
    </div>
    <Pagination page={page} total={(kind === 'classes' ? query.data?.classTotal : query.data?.studentTotal) ?? 0} pageSize={25} busy={query.isFetching} onChange={setPage} />
  </div>
}
