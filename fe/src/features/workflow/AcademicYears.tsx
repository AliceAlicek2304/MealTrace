import { FilterPanel } from '../../components/FilterPanel'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { api, apiErrorMessage } from '../../lib/api'
import { schoolDate, schoolToday } from '../../lib/schoolTime'
import { DateInput } from '../../components/DateInput'
import { Modal } from '../../components/Modal'
import { QueryState } from '../../components/QueryState'

type Year = { code: string; startDate: string | null; endDate: string | null }
type Preview = { code: string; startDate: string; endDate: string; sourceYearCode: string; isConfigured: boolean }

function addOneYear(value: string | null): string | null {
  if (!value) return null
  const [year, month, day] = value.split('-').map(Number)
  const nextYear = year + 1
  const lastDayOfMonth = new Date(Date.UTC(nextYear, month, 0)).getUTCDate()
  return `${nextYear}-${String(month).padStart(2, '0')}-${String(Math.min(day, lastDayOfMonth)).padStart(2, '0')}`
}

function canCreateNextYear(year: Year, today: string): boolean {
  const match = /^(\d{4})-(\d{4})$/.exec(year.code)
  if (!match || Number(match[2]) !== Number(match[1]) + 1 || Number(match[2]) < Number(today.slice(0, 4))) return false
  const nextStart = addOneYear(year.startDate)
  const nextEnd = addOneYear(year.endDate)
  return (!nextStart || nextStart >= today) && (!nextEnd || nextEnd >= today)
}

export function AcademicYears() {
  const cache = useQueryClient()
  const today = schoolToday()
  const currentYear = Number(today.slice(0, 4))
  const [search, setSearch] = useState('')
  const years = useQuery({ queryKey: ['admin-academic-years'], queryFn: async () => (await api.get<Year[]>('/admin/academic-years')).data })
  const [target, setTarget] = useState<Year | null>(null)
  const [code, setCode] = useState('')
  const [sourceCode, setSourceCode] = useState<string | null>(null)
  const [start, setStart] = useState('')
  const [end, setEnd] = useState('')
  const yearCodeMatch = /^(\d{4})-(\d{4})$/.exec(code)
  const yearCodeIsValid = !!yearCodeMatch && Number(yearCodeMatch[2]) === Number(yearCodeMatch[1]) + 1 && Number(yearCodeMatch[1]) >= currentYear
  const datesAreValid = !!start && !!end && start >= today && end >= today && end >= start
  const preview = useMutation({ mutationFn: async (yearCode: string) => (await api.get<Preview>(`/admin/academic-years/${encodeURIComponent(yearCode)}/next`)).data,
    onSuccess: data => {
      if (data.isConfigured) { toast.error('Năm học tiếp theo đã được thiết lập.'); return }
      setTarget({ code: data.code, startDate: null, endDate: null }); setCode(data.code); setSourceCode(data.sourceYearCode); setStart(data.startDate); setEnd(data.endDate)
    }, onError: error => toast.error(apiErrorMessage(error)) })
  function open(year: Year) { setTarget(year); setCode(year.code); setSourceCode(null); setStart(''); setEnd('') }
  const save = useMutation({ mutationFn: () => api.put(`/admin/academic-years/${encodeURIComponent(code)}`, { startDate: start, endDate: end, sourceYearCode: sourceCode }),
    onSuccess: async () => { setTarget(null); toast.success('Đã thiết lập mốc năm học.'); await Promise.all([
      cache.invalidateQueries({ queryKey: ['admin-academic-years'] }), cache.invalidateQueries({ queryKey: ['academic-years'] }), cache.invalidateQueries({ queryKey: ['parent-students'] })]) },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })
  let targetTitle = 'Tạo năm học'
  if (target?.code) targetTitle = `Năm học ${target.code}`
  if (sourceCode) targetTitle = `Tạo năm học ${code}`
  return <section className="panel workflow-lists"><div className="panel-head"><div><h2>Năm học dùng chung</h2><p>Nhập lịch trường một lần cho năm đầu. Các lớp dùng chung; năm sau sao chép lịch cũ, kiểm tra và lưu. Mốc đã lưu cần đối chiếu dữ liệu trước khi thay đổi.</p></div>
    <button type="button" className="button primary" disabled={preview.isPending || years.isPending || years.isError} onClick={() => open({ code: '', startDate: null, endDate: null })}>Tạo năm học</button></div>
    <FilterPanel activeCount={search ? 1 : 0}><div className="list-toolbar"><label className="field">Tìm năm học<input placeholder="Ví dụ: 2026-2027" value={search} onChange={e => setSearch(e.target.value)} /></label></div></FilterPanel>
    <QueryState loading={years.isPending} error={years.isError} loadingMessage="Đang tải…" errorMessage={years.isError ? apiErrorMessage(years.error) : ''} onRetry={() => void years.refetch()}><div className="table-wrap"><ResponsiveTable><thead><tr><th scope="col">Năm học</th><th scope="col">Bắt đầu</th><th scope="col">Kết thúc</th><th scope="col">Trạng thái</th><th scope="col">Thao tác</th></tr></thead><tbody>
      {years.data?.filter(year => year.code.includes(search.trim())).map(year => <tr key={year.code}><td><strong>{year.code}</strong></td><td>{year.startDate ? schoolDate(year.startDate) : '—'}</td><td>{year.endDate ? schoolDate(year.endDate) : '—'}</td><td>{year.startDate ? 'Đã thiết lập' : 'Chưa thiết lập'}</td><td>
      {!year.startDate ? <button type="button" className="button secondary" disabled={preview.isPending || Number(year.code.slice(0, 4)) < currentYear} onClick={() => open(year)}>Thiết lập ngày</button> :
        <button type="button" className="button secondary" disabled={preview.isPending || !canCreateNextYear(year, today)} onClick={() => preview.mutate(year.code)}>Tạo năm tiếp theo</button>}</td></tr>)}
      {!years.data?.some(year => year.code.includes(search.trim())) && <tr><td colSpan={5} className="empty compact">Không có năm học phù hợp.</td></tr>}
    </tbody></ResponsiveTable></div></QueryState>
    {target && <Modal title={targetTitle} description={sourceCode ? `Lịch đề xuất sao chép từ ${sourceCode} và tăng một năm. Kiểm tra ngày thực tế trước khi lưu.` : 'Nhập ngày bắt đầu và kết thúc thực tế của trường. Chỉ cần nhập một lần cho toàn trường.'} busy={save.isPending} onClose={() => setTarget(null)}>
      <form className="workflow-form" onSubmit={e => { e.preventDefault(); if (!save.isPending && yearCodeIsValid && datesAreValid) save.mutate() }}>
        <label className="field">Niên khóa<input required pattern="[0-9]{4}-[0-9]{4}" placeholder={`${currentYear}-${currentYear + 1}`} value={code} disabled={save.isPending} readOnly={!!target.code} onChange={e => setCode(e.target.value)} /></label>
        {code && !yearCodeIsValid && <p className="form-help">Chỉ tạo niên khóa từ năm hiện tại ({currentYear}) trở đi, theo định dạng {currentYear}-{currentYear + 1}.</p>}
        <label className="field">Ngày bắt đầu<DateInput required min={today} disabled={save.isPending} value={start} onChange={value => { setStart(value); if (end && end < value) setEnd('') }} /></label>
        <label className="field">Ngày kết thúc<DateInput required min={start && start >= today ? start : today} disabled={save.isPending} value={end} onChange={setEnd} /></label>
        {!datesAreValid && (start || end) && <p className="form-help">Ngày bắt đầu và kết thúc phải từ hôm nay ({today}) trở đi; ngày kết thúc không được trước ngày bắt đầu.</p>}
        {sourceCode && <label className="form-help"><input type="checkbox" required disabled={save.isPending} /> Tôi đã kiểm tra ngày bắt đầu và kết thúc theo lịch trường.</label>}
        <div className="form-actions"><button type="button" className="button secondary" disabled={save.isPending} onClick={() => setTarget(null)}>Hủy</button><button type="submit" className="button primary" data-compact-label="Lưu năm học" aria-label="Lưu mốc năm học" disabled={save.isPending || !yearCodeIsValid || !datesAreValid}>Lưu mốc năm học</button></div>
      </form></Modal>}
  </section>
}
