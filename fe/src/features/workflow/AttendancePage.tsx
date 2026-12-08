import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, CircleAlert, Search } from 'lucide-react'
import { toast } from 'sonner'
import { QueryState } from '../../components/QueryState'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { DateInput } from '../../components/DateInput'
import { api, apiErrorMessage } from '../../lib/api'

type AttendanceStatus = 'PRESENT' | 'LATE' | 'ABSENT' | 'UNMARKED'
type Classroom = { id: string; name: string; schoolYear: string; studentCount: number }
type AttendanceStudent = { studentId: string; studentCode: string; fullName: string; status: Exclude<AttendanceStatus, 'UNMARKED'> | null; note: string | null; markedAt: string | null }
type AttendanceResponse = { classId: string; className: string; date: string; students: AttendanceStudent[] }
type AttendanceDraft = { studentId: string; status: AttendanceStatus; note: string }

const statusLabels: Record<AttendanceStatus, string> = {
  PRESENT: 'Có mặt',
  LATE: 'Đi muộn',
  ABSENT: 'Vắng mặt',
  UNMARKED: 'Chưa điểm danh',
}

function schoolToday() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date())
}

export function AttendancePage() {
  const queryClient = useQueryClient()
  const [date, setDate] = useState(schoolToday)
  const [classId, setClassId] = useState('')
  const [search, setSearch] = useState('')
  const [draft, setDraft] = useState<AttendanceDraft[]>([])
  const [draftKey, setDraftKey] = useState('')
  const classes = useQuery({
    queryKey: ['teacher-attendance-classes'],
    queryFn: async () => (await api.get<Classroom[]>('/classes')).data,
  })
  const classOptions = classes.data ?? []
  const loadedClasses = classes.data

  useEffect(() => {
    if (!loadedClasses) return
    setClassId(current => loadedClasses.some(item => item.id === current) ? current : loadedClasses[0]?.id ?? '')
  }, [loadedClasses])

  const scopeKey = `${classId}:${date}`
  const attendance = useQuery({
    queryKey: ['teacher-attendance', classId, date],
    enabled: !!classId && !!date,
    queryFn: async () => (await api.get<AttendanceResponse>('/teacher/attendance', { params: { classId, date } })).data,
  })

  useEffect(() => {
    if (!attendance.data) return
    setDraft(attendance.data.students.map(item => ({
      studentId: item.studentId,
      status: item.status ?? 'UNMARKED',
      note: item.note ?? '',
    })))
    setDraftKey(scopeKey)
  }, [attendance.data, scopeKey])

  const draftReady = !!attendance.data && draftKey === scopeKey
  const isDirty = draftReady && attendance.data!.students.some((item, index) =>
    draft[index]?.studentId !== item.studentId ||
    (draft[index]?.status ?? 'UNMARKED') !== (item.status ?? 'UNMARKED') ||
    (draft[index]?.note ?? '') !== (item.note ?? ''))
  const presentCount = draft.filter(item => item.status === 'PRESENT' || item.status === 'LATE').length
  const lateCount = draft.filter(item => item.status === 'LATE').length
  const absentCount = draft.filter(item => item.status === 'ABSENT').length
  const unmarkedCount = draft.filter(item => item.status === 'UNMARKED').length
  const filtered = draft.filter(item => {
    const student = attendance.data?.students.find(row => row.studentId === item.studentId)
    return student && `${student.fullName} ${student.studentCode}`.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi'))
  })

  const save = useMutation({
    mutationFn: async () => api.put('/teacher/attendance', {
      classId,
      date,
      records: draft.map(item => ({
        studentId: item.studentId,
        status: item.status === 'UNMARKED' ? null : item.status,
        note: item.note.trim() || null,
      })),
    }),
    onSuccess: async () => {
      toast.success('Đã lưu điểm danh lớp.')
      await queryClient.invalidateQueries({ queryKey: ['teacher-attendance', classId, date] })
    },
    onError: error => toast.error(apiErrorMessage(error)),
  })

  function setStatus(studentId: string, status: AttendanceStatus) {
    setDraft(previous => previous.map(item => item.studentId === studentId ? { ...item, status, note: status === 'UNMARKED' ? '' : item.note } : item))
  }

  function markAllPresent() {
    setDraft(previous => previous.map(item => ({ ...item, status: 'PRESENT' })))
  }

  function updateNote(studentId: string, note: string) {
    setDraft(previous => previous.map(item => item.studentId === studentId ? { ...item, note } : item))
  }

  return <section className="attendance-page">
    <div className="eyebrow">NGHIỆP VỤ LỚP</div>
    <h1>Điểm danh trẻ</h1>
    <p className="lead">Ghi nhận tình trạng có mặt, đi muộn hoặc vắng mặt theo lớp và ngày học.</p>
    <p className="attendance-scope-note"><CircleAlert size={17} /> Điểm danh ghi nhận hiện diện thực tế của trẻ, độc lập với số suất ăn dự kiến và các báo vắng của phụ huynh.</p>

    <QueryState loading={classes.isPending} error={classes.isError} loadingMessage="Đang tải lớp được phân công…" errorMessage={apiErrorMessage(classes.error)} onRetry={() => { void classes.refetch() }}>
      {!classOptions.length ? <p className="empty compact">Tài khoản chưa được phân công lớp.</p> : <>
        <section className="stats attendance-stats" aria-label="Tổng hợp điểm danh">
          <div><span>Sĩ số lớp</span><strong>{attendance.data?.students.length ?? '—'}</strong><small>{attendance.data?.className ?? classOptions.find(item => item.id === classId)?.name}</small></div>
          <div><span>Có mặt</span><strong>{draftReady ? presentCount : '—'}</strong><small>{draftReady ? `${lateCount} trẻ đi muộn` : 'Đang tải điểm danh'}</small></div>
          <div><span>Vắng mặt</span><strong>{draftReady ? absentCount : '—'}</strong><small>Ghi nhận theo ngày học</small></div>
          <div><span>Chưa điểm danh</span><strong>{draftReady ? unmarkedCount : '—'}</strong><small>Cần cập nhật trạng thái</small></div>
        </section>

        <section className="panel attendance-panel">
          <div className="panel-head attendance-head">
            <div><h2>Danh sách điểm danh</h2><p>Chọn lớp, ngày học và cập nhật trạng thái từng trẻ.</p></div>
            <button type="button" className="button secondary" disabled={!draftReady || save.isPending} onClick={markAllPresent}><Check size={16} /> Đánh dấu cả lớp có mặt</button>
          </div>
          <div className="list-toolbar attendance-toolbar">
            <label className="field"><span>Lớp được phân công</span><select value={classId} onChange={event => setClassId(event.target.value)}>{classOptions.map(item => <option key={item.id} value={item.id}>{item.name} · {item.schoolYear}</option>)}</select></label>
            <label className="field"><span>Ngày học</span><DateInput value={date} max={schoolToday()} onChange={setDate} /></label>
            <label className="field attendance-search"><span>Tìm trẻ</span><span className="attendance-input"><Search size={16} /><input value={search} onChange={event => setSearch(event.target.value)} placeholder="Họ tên hoặc mã trẻ" /></span></label>
          </div>
          <QueryState loading={attendance.isPending || !draftReady} error={attendance.isError} loadingMessage="Đang tải danh sách trẻ và điểm danh…" errorMessage={apiErrorMessage(attendance.error)} onRetry={() => { void attendance.refetch() }}>
            <div className="table-wrap"><ResponsiveTable aria-label="Danh sách điểm danh trẻ">
              <thead><tr><th>Trẻ / mã trẻ</th><th>Tình trạng điểm danh</th><th>Ghi chú</th></tr></thead>
              <tbody>{filtered.map(item => {
                const student = attendance.data!.students.find(row => row.studentId === item.studentId)!
                return <tr key={item.studentId}>
                  <td><strong>{student.fullName}</strong><small>{student.studentCode}</small></td>
                  <td><select className={`attendance-status attendance-status-${item.status}`} aria-label={`Điểm danh ${student.fullName}`} value={item.status} disabled={save.isPending} onChange={event => setStatus(item.studentId, event.target.value as AttendanceStatus)}>
                    {Object.entries(statusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                  </select></td>
                  <td><input aria-label={`Ghi chú ${student.fullName}`} className="attendance-note" maxLength={500} value={item.note} disabled={save.isPending || item.status === 'UNMARKED'} placeholder="Ghi chú tùy chọn" onChange={event => updateNote(item.studentId, event.target.value)} /></td>
                </tr>
              })}{!filtered.length && <tr><td colSpan={3} className="empty compact">{search ? 'Không tìm thấy trẻ phù hợp.' : 'Lớp chưa có trẻ ghi danh trong ngày này.'}</td></tr>}</tbody>
            </ResponsiveTable></div>
          </QueryState>
          <div className="attendance-actions">
            <p className={isDirty ? 'attendance-unsaved' : attendance.isError ? 'attendance-error' : 'attendance-saved'} role="status">{isDirty ? 'Có thay đổi chưa lưu.' : attendance.isError ? 'Không thể đồng bộ dữ liệu điểm danh.' : 'Dữ liệu đã đồng bộ với máy chủ.'}</p>
            <button type="button" className="button primary" disabled={!draftReady || !isDirty || save.isPending} onClick={() => save.mutate()}>{save.isPending ? 'Đang lưu…' : 'Lưu điểm danh'}</button>
          </div>
        </section>
      </>}
    </QueryState>
  </section>
}
