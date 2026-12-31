import { displayBirth, displayGender } from './StudentProfileFields'
import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ClassPicker } from '../../components/ClassPicker'
import { DateInput } from '../../components/DateInput'
import { SchoolYearPicker } from '../../components/SchoolYearPicker'
import { api, apiErrorMessage } from '../../lib/api'
import { toast } from 'sonner'
import { Modal } from '../../components/Modal'

type Preview = { sheetName: string; ignoredColumns: string[]; canImport: boolean; rows: { row: number; fullName: string; dateOfBirth?: string | null; gender?: string | null; parentPhoneNumber?: string | null; error: string | null }[] }
type ImportRow = Preview['rows'][number]
type Year = { code: string; startDate: string | null; endDate: string | null }
type Room = { id: string; name: string; schoolYear: string }

function previewErrorLabel(error: string | null) {
  return error && /trùng|duplicate/i.test(error) ? 'Dữ liệu trùng' : 'Cần kiểm tra'
}

export function StudentImportForm({ initialClassId = '', onDone, onBusy }: Readonly<{ initialClassId?: string; onDone: () => void; onBusy: (busy: boolean) => void }>) {
  const client = useQueryClient()
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date())
  const years = useQuery({ queryKey: ['admin-academic-years'], queryFn: async () => (await api.get<Year[]>('/admin/academic-years')).data })
  const rooms = useQuery({ queryKey: ['classes'], queryFn: async () => (await api.get<Room[]>('/classes')).data, enabled: !!initialClassId })
  const [schoolYear, setSchoolYear] = useState('')
  const [classId, setClassId] = useState('')
  const [startDate, setStartDate] = useState('')
  const [file, setFile] = useState<File | null>(null)
  const [preview, setPreview] = useState<Preview | null>(null)
  const [confirmed, setConfirmed] = useState(false)
  const [detail, setDetail] = useState<ImportRow | null>(null)
  const selectedYear = years.data?.find(year => year.code === schoolYear)
  useEffect(() => {
    if (!initialClassId || !rooms.data || !years.data) return
    const room = rooms.data.find(item => item.id === initialClassId)
    if (!room) return
    const roomYear = years.data.find(year => year.code === room.schoolYear && year.startDate && year.endDate && year.endDate >= today)
    if (!roomYear) return
    setSchoolYear(current => current || room.schoolYear)
    setStartDate(current => current || effectiveStartDate(roomYear.startDate, today))
  }, [initialClassId, rooms.data, years.data, today])
  const upload = useMutation({
    mutationFn: async (commit: boolean) => {
      const form = new FormData()
      form.append('file', file!); form.append('classId', classId); form.append('startDate', startDate)
      return (await api.post<Preview | { created: number }>(`/admin/students/import/${commit ? 'confirm' : 'preview'}`, form)).data
    },
    onMutate: () => onBusy(true),
    onSuccess: async result => {
      if ('created' in result) {
        await Promise.all(['students', 'classes', 'scope-options', 'student-import-history'].map(key => client.invalidateQueries({ queryKey: [key] })))
        toast.success(`Đã nhập ${result.created} trẻ và ghi danh vào lớp.`)
        onDone()
      } else {
        setPreview(result); setConfirmed(false)
        if (!result.canImport) toast.error('Danh sách có dòng lỗi hoặc trùng. Kiểm tra các dòng được đánh dấu trước khi nhập.', { toasterId: 'edit-modal' })
      }
    },
    onError: failure => { setPreview(null); setConfirmed(false); toast.error(apiErrorMessage(failure), { toasterId: 'edit-modal' }) },
    onSettled: () => onBusy(false),
  })
  function reset() { setPreview(null); setConfirmed(false); setDetail(null) }
  function chooseYear(code: string) {
    setSchoolYear(code)
    setClassId('')
    const year = years.data?.find(item => item.code === code)
    setStartDate(effectiveStartDate(year?.startDate, today))
    reset()
  }
  function submit(event: FormEvent) {
    event.preventDefault()
    if (!file || !classId || !startDate || upload.isPending) return
    if (!file.name.toLowerCase().endsWith('.xlsx') || file.size > 5 * 1024 * 1024 || file.size === 0) { toast.error('Chọn file XLSX không rỗng, tối đa 5 MB.', { toasterId: 'edit-modal' }); return }
    upload.mutate(false)
  }
  return <form className="workflow-form" onSubmit={submit}>
    <p className="form-help">Chọn niên khóa trước, rồi chọn lớp trong niên khóa đó. Ngày bắt đầu mặc định là ngày đầu niên khóa hoặc hôm nay, tùy ngày nào đến sau.</p>
    <SchoolYearPicker configuredOnly excludeEnded disabled={upload.isPending} value={schoolYear} onChange={chooseYear} />
    <ClassPicker compact required assignedOnly schoolYear={schoolYear} disabled={upload.isPending} value={classId} onChange={value => { setClassId(value); reset() }} />
    <label className="field">Ngày bắt đầu học<DateInput required min={selectedYear?.startDate && selectedYear.startDate > today ? selectedYear.startDate : today} max={selectedYear?.endDate ?? undefined} disabled={upload.isPending || !selectedYear?.startDate || !selectedYear?.endDate || selectedYear.endDate < today} value={startDate} onChange={value => { setStartDate(value); reset() }} /></label>
    <label className="field">File danh sách XLSX<input type="file" required accept=".xlsx" disabled={upload.isPending} onChange={event => { setFile(event.target.files?.[0] ?? null); reset() }} /></label>
    <p className="form-help">Một sheet, tối đa 500 trẻ, 5 MB. Cần cột “Họ tên” hoặc “Họ tên trẻ”; có thể có tiêu đề phía trên. Dòng lỗi/trùng phải sửa trước khi nhập.</p>
    <button className="button secondary" type="submit" disabled={upload.isPending || !file || !classId || !startDate || startDate < today || !selectedYear?.endDate || startDate > selectedYear.endDate}>Xem trước danh sách</button>
    {preview && <Modal wide title="Kiểm tra danh sách trẻ" description={`${preview.rows.length} trẻ · ${preview.sheetName} · Ngày bắt đầu: ${displayBirth(startDate)}`} busy={upload.isPending} onClose={reset}><section aria-label="Danh sách nhập thử" className="student-import-preview">
      <details className="student-import-help"><summary>Hướng dẫn kiểm tra</summary><p className="form-help">Kiểm tra thông tin trẻ trước khi nhập. Hiện file chỉ xem trước SĐT phụ huynh để đối chiếu; SĐT chưa được lưu thành hồ sơ người bảo trợ. Liên kết tài khoản phụ huynh sau khi nhập trẻ.</p>
      {preview.ignoredColumns.length > 0 && <p className="form-help">Các cột không nhập: {preview.ignoredColumns.join(', ')}.</p>}
      </details>
      {!preview.canImport && <p role="alert" className="error">Có dòng lỗi hoặc trùng. Sửa file rồi xem trước lại; chưa lưu trẻ nào.</p>}
      <div className="student-import-table"><table><thead><tr><th scope="col">Dòng</th><th scope="col">Họ tên trẻ</th><th scope="col">Ngày sinh</th><th scope="col">Giới tính</th><th scope="col">SĐT phụ huynh (xem trước)</th><th scope="col">Kiểm tra</th></tr></thead><tbody>{preview.rows.map(row => <tr key={row.row} className={row.error ? 'import-row-error' : ''}><td>{row.row}</td><td><strong>{row.fullName || '(Thiếu họ tên)'}</strong></td><td>{displayBirth(row.dateOfBirth)}</td><td>{displayGender(row.gender)}</td><td>{row.parentPhoneNumber || 'Chưa có'}</td><td>{row.error ? <><span className="status suspended">{previewErrorLabel(row.error)}</span><small className="import-row-error-detail">{row.error}</small></> : <span className="status active">Hợp lệ</span>}</td></tr>)}</tbody></table></div>
      <ul className="student-import-cards" aria-label="Danh sách trẻ rút gọn">{preview.rows.map(row => {
        const accessibleName = row.fullName || `dòng ${row.row}`
        return <li key={row.row}><button type="button" className="student-import-card" aria-label={`Xem chi tiết ${accessibleName}`} onClick={() => setDetail(row)}><strong>{row.fullName || '(Thiếu họ tên)'}</strong><span className={`status ${row.error ? 'suspended' : 'active'}`}>{row.error ? previewErrorLabel(row.error) : 'Hợp lệ'}</span><span className="student-import-phone">SĐT phụ huynh (xem trước): {row.parentPhoneNumber || 'Chưa có'}</span><span className="student-import-detail-link">Xem chi tiết ›</span></button></li>
      })}</ul>
      <div className="student-import-footer">
      <label className="switch-line"><input type="checkbox" disabled={!preview.canImport || upload.isPending} checked={confirmed} onChange={event => setConfirmed(event.target.checked)} /> Tôi đã kiểm tra danh sách và lớp nhận trẻ</label>
      <div className="form-actions"><button className="button secondary" type="button" data-compact-label="Chọn lại file" aria-label="Quay lại chọn file" title="Quay lại chọn file" disabled={upload.isPending} onClick={reset}>Quay lại chọn file</button><button className="button primary" type="button" disabled={!preview.canImport || !confirmed || upload.isPending} onClick={() => upload.mutate(true)}>{upload.isPending ? 'Đang xử lý…' : `Nhập ${preview.rows.length} trẻ`}</button></div>
      </div>
    </section></Modal>}
    {detail && <Modal title="Chi tiết trẻ nhập từ Excel" onClose={() => setDetail(null)}><dl className="student-import-detail"><div><dt>Họ tên trẻ</dt><dd>{detail.fullName || 'Chưa có'}</dd></div><div><dt>Dòng trong file</dt><dd>{detail.row}</dd></div><div><dt>Ngày sinh</dt><dd>{displayBirth(detail.dateOfBirth)}</dd></div><div><dt>Giới tính</dt><dd>{displayGender(detail.gender)}</dd></div><div><dt>SĐT phụ huynh (xem trước)</dt><dd>{detail.parentPhoneNumber || 'Chưa có'}</dd></div><div><dt>Kiểm tra</dt><dd>{detail.error ? `${previewErrorLabel(detail.error)}: ${detail.error}` : 'Hợp lệ'}</dd></div></dl><p className="form-help">SĐT trong bản xem trước hiện chưa được lưu thành thông tin người bảo trợ.</p><div className="student-import-detail-actions"><button type="button" className="button secondary" onClick={() => setDetail(null)}>Quay lại danh sách</button></div></Modal>}
  </form>
}

function effectiveStartDate(startDate: string | null | undefined, today: string) {
  if (!startDate) return ''
  if (startDate < today) return today
  return startDate
}
