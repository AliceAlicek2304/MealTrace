import './workflow.css'
import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, CircleAlert, Info, Lock, Search } from 'lucide-react'
import { toast } from 'sonner'
import { QueryState } from '../../components/QueryState'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { DateInput } from '../../components/DateInput'
import { api, apiErrorMessage } from '../../lib/api'
import { mealTypeLabel } from '../../lib/mealTypes'
import { portionsHash, type PortionsDeepLink } from '../../lib/navigation'
import { schoolTime, schoolToday } from '../../lib/schoolTime'

type AttendanceStatus = 'PRESENT' | 'LATE' | 'ABSENT' | 'UNMARKED'
type ParentAbsenceStatus = 'NONE' | 'TIMELY' | 'LATE' | 'CANCELLED_LATE'
type AttendanceDiscrepancy =
  | 'NONE'
  | 'ABSENT_UNREPORTED_HAS_PORTION'
  | 'ABSENT_LATE_REPORT_HAS_PORTION'
  | 'PRESENT_WITHOUT_PORTION'
type DayAbsenceSummary = 'NONE' | 'ALL_TIMELY' | 'PARTIAL_LATE' | 'ALL_LATE'

type AttendanceSessionStatus = {
  mealDayId: string
  mealType: string
  cutoffAt: string
  isSettled: boolean
  isPreparationLocked: boolean
  hasServing: boolean
  willEat: boolean
  parentAbsenceStatus: ParentAbsenceStatus
  parentAbsenceReportedAt: string | null
  discrepancy: AttendanceDiscrepancy
}

type Classroom = { id: string; name: string; schoolYear: string; studentCount: number }
type AttendanceStudent = {
  studentId: string
  studentCode: string
  fullName: string
  status: Exclude<AttendanceStatus, 'UNMARKED'> | null
  note: string | null
  markedAt: string | null
  dayAbsenceSummary?: DayAbsenceSummary
  sessions?: AttendanceSessionStatus[]
}
type AttendanceResponse = { classId: string; className: string; date: string; students: AttendanceStudent[] }
type AttendanceDraft = { studentId: string; status: AttendanceStatus; note: string }

const statusLabels: Record<AttendanceStatus, string> = {
  PRESENT: 'Có mặt',
  LATE: 'Đi muộn',
  ABSENT: 'Vắng mặt',
  UNMARKED: 'Chưa điểm danh',
}

const daySummaryBadges: Record<Exclude<DayAbsenceSummary, 'NONE'>, { label: string; className: string }> = {
  ALL_TIMELY: { label: 'PH báo vắng đúng hạn', className: 'wf-pill--green' },
  PARTIAL_LATE: { label: 'PH báo trễ một phần', className: 'wf-pill--amber' },
  ALL_LATE: { label: 'PH báo vắng trễ', className: 'wf-pill--amber' },
}

const discrepancyBadges: Record<Exclude<AttendanceDiscrepancy, 'NONE'>, { label: string; className: string }> = {
  ABSENT_UNREPORTED_HAS_PORTION: { label: 'Vắng không báo · còn suất', className: 'wf-pill--rose' },
  ABSENT_LATE_REPORT_HAS_PORTION: { label: 'Vắng báo trễ · còn suất', className: 'wf-pill--amber' },
  PRESENT_WITHOUT_PORTION: { label: 'Có mặt · thiếu suất', className: 'wf-pill--rose' },
}

function hasStudentDiscrepancy(student: AttendanceStudent): boolean {
  return (student.sessions ?? []).some(session => session.discrepancy !== 'NONE')
}

function parentAbsenceLabel(session: AttendanceSessionStatus): string | null {
  if (session.parentAbsenceStatus === 'TIMELY') {
    return `PH báo vắng đúng hạn${session.parentAbsenceReportedAt ? ` (${schoolTime(session.parentAbsenceReportedAt)})` : ''}`
  }
  if (session.parentAbsenceStatus === 'LATE') {
    return `PH báo trễ${session.parentAbsenceReportedAt ? ` (${schoolTime(session.parentAbsenceReportedAt)})` : ''}`
  }
  if (session.parentAbsenceStatus === 'CANCELLED_LATE') {
    return 'Hủy vắng sau giờ chốt'
  }
  return null
}

export function AttendancePage({
  roles = ['TEACHER'],
  onOpenPortions,
}: Readonly<{
  roles?: string[]
  onOpenPortions?: (intent: PortionsDeepLink) => void
}>) {
  const queryClient = useQueryClient()
  const isAdmin = roles.includes('ADMIN')
  const canEdit = roles.includes('TEACHER') && !isAdmin
  const [date, setDate] = useState(schoolToday)
  const [classId, setClassId] = useState('')
  const [search, setSearch] = useState('')
  const [onlyDiscrepancy, setOnlyDiscrepancy] = useState(false)
  const [draft, setDraft] = useState<AttendanceDraft[]>([])
  const [draftKey, setDraftKey] = useState('')
  const [nowTick, setNowTick] = useState(() => Date.now())

  useEffect(() => {
    const timer = window.setInterval(() => setNowTick(Date.now()), 60000)
    return () => window.clearInterval(timer)
  }, [])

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
    setNowTick(Date.now())
    setDraft(attendance.data.students.map(item => ({
      studentId: item.studentId,
      status: item.status ?? 'UNMARKED',
      note: item.note ?? '',
    })))
    setDraftKey(scopeKey)
  }, [attendance.data, scopeKey])

  const draftReady = !!attendance.data && draftKey === scopeKey
  const isDirty = canEdit && draftReady && attendance.data!.students.some((item, index) =>
    draft[index]?.studentId !== item.studentId ||
    (draft[index]?.status ?? 'UNMARKED') !== (item.status ?? 'UNMARKED') ||
    (draft[index]?.note ?? '') !== (item.note ?? ''))
  const presentCount = draft.filter(item => item.status === 'PRESENT' || item.status === 'LATE').length
  const lateCount = draft.filter(item => item.status === 'LATE').length
  const absentCount = draft.filter(item => item.status === 'ABSENT').length
  const unmarkedCount = draft.filter(item => item.status === 'UNMARKED').length
  const discrepancyCount = draftReady ? attendance.data!.students.filter(hasStudentDiscrepancy).length : 0

  const filtered = draft.filter(item => {
    const student = attendance.data?.students.find(row => row.studentId === item.studentId)
    if (!student) return false
    if (onlyDiscrepancy && !hasStudentDiscrepancy(student)) return false
    return `${student.fullName} ${student.studentCode}`.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi'))
  })

  const save = useMutation({
    mutationFn: async () => {
      if (!canEdit) return
      return api.put('/teacher/attendance', {
        classId,
        date,
        records: draft.map(item => ({
          studentId: item.studentId,
          status: item.status === 'UNMARKED' ? null : item.status,
          note: item.note.trim() || null,
        })),
      })
    },
    onSuccess: async () => {
      if (!canEdit) return
      toast.success('Đã lưu điểm danh lớp.')
      await queryClient.invalidateQueries({ queryKey: ['teacher-attendance', classId, date] })
    },
    onError: error => toast.error(apiErrorMessage(error)),
  })

  function setStatus(studentId: string, status: AttendanceStatus) {
    if (!canEdit) return
    setDraft(previous => previous.map(item => item.studentId === studentId ? { ...item, status, note: status === 'UNMARKED' ? '' : item.note } : item))
  }

  function markAllPresent() {
    if (!canEdit) return
    setDraft(previous => previous.map(item => ({ ...item, status: 'PRESENT' })))
  }

  function updateNote(studentId: string, note: string) {
    if (!canEdit) return
    setDraft(previous => previous.map(item => item.studentId === studentId ? { ...item, note } : item))
  }

  function openPortions(intent: PortionsDeepLink) {
    if (onOpenPortions) onOpenPortions(intent)
    else window.location.hash = portionsHash(intent)
  }

  return <section className="attendance-page">
    <div className="eyebrow">NGHIỆP VỤ LỚP</div>
    <h1>Điểm danh trẻ</h1>
    <p className="lead">Ghi nhận tình trạng có mặt, đi muộn hoặc vắng mặt theo lớp và ngày học.</p>
    <p className="attendance-scope-note"><CircleAlert size={17} /> Điểm danh chỉ ghi nhận hiện diện thực tế của trẻ, không tự động thay đổi số suất ăn. Nếu cần thay đổi suất ăn, hãy dùng thao tác Ghi ngoại lệ (trước giờ chốt) hoặc Đề xuất điều chỉnh (sau giờ chốt).</p>
    {!canEdit && (
      <div className="wf-banner wf-banner--info att-readonly-banner" role="note">
        <Info size={18} />
        <div className="wf-banner-body">
          <p>Chế độ chỉ xem (Quản trị viên): Admin được xem điểm danh và đối chiếu suất của các lớp; chỉ Giáo viên phụ trách mới được ghi hoặc sửa điểm danh.</p>
        </div>
      </div>
    )}

    <QueryState loading={classes.isPending} error={classes.isError} loadingMessage={canEdit ? 'Đang tải lớp được phân công…' : 'Đang tải danh sách lớp…'} errorMessage={apiErrorMessage(classes.error)} onRetry={() => { void classes.refetch() }}>
      {!classOptions.length ? <p className="empty compact">{isAdmin ? 'Chưa có lớp học nào trong hệ thống.' : 'Tài khoản chưa được phân công lớp.'}</p> : <>
        <section className="stats attendance-stats att-stats-grid" aria-label="Tổng hợp điểm danh">
          <div><span>Sĩ số lớp</span><strong>{attendance.data?.students.length ?? '—'}</strong><small>{attendance.data?.className ?? classOptions.find(item => item.id === classId)?.name}</small></div>
          <div><span>Có mặt</span><strong>{draftReady ? presentCount : '—'}</strong><small>{draftReady ? `${lateCount} trẻ đi muộn` : 'Đang tải điểm danh'}</small></div>
          <div><span>Vắng mặt</span><strong>{draftReady ? absentCount : '—'}</strong><small>Ghi nhận theo ngày học</small></div>
          <div><span>Chưa điểm danh</span><strong>{draftReady ? unmarkedCount : '—'}</strong><small>Cần cập nhật trạng thái</small></div>
          <div><span>Chênh lệch suất</span><strong>{draftReady ? discrepancyCount : '—'}</strong><small>Cần đối chiếu theo bữa</small></div>
        </section>

        <section className="panel attendance-panel">
          <div className="panel-head attendance-head">
            <div><h2>Danh sách điểm danh</h2><p>{canEdit ? 'Chọn lớp, ngày học và cập nhật trạng thái từng trẻ.' : 'Chọn lớp và ngày học để theo dõi hiện diện và đối chiếu suất theo bữa.'}</p></div>
            {canEdit && <button type="button" className="button secondary" disabled={!draftReady || save.isPending} onClick={markAllPresent}><Check size={16} /> Đánh dấu cả lớp có mặt</button>}
          </div>
          <div className="list-toolbar attendance-toolbar">
            <label className="field"><span>{canEdit ? 'Lớp được phân công' : 'Lớp học'}</span><select value={classId} onChange={event => setClassId(event.target.value)}>{classOptions.map(item => <option key={item.id} value={item.id}>{item.name} · {item.schoolYear}</option>)}</select></label>
            <label className="field"><span>Ngày học</span><DateInput value={date} max={schoolToday()} onChange={setDate} /></label>
            <label className="field attendance-search"><span>Tìm trẻ</span><span className="attendance-input"><Search size={16} /><input value={search} onChange={event => setSearch(event.target.value)} placeholder="Họ tên hoặc mã trẻ" /></span></label>
            <label className="att-filter-toggle">
              <input type="checkbox" checked={onlyDiscrepancy} onChange={event => setOnlyDiscrepancy(event.target.checked)} />
              <span>Chỉ hiện trẻ có chênh lệch</span>
            </label>
          </div>
          <QueryState loading={attendance.isPending || !draftReady} error={attendance.isError} loadingMessage="Đang tải danh sách trẻ và điểm danh…" errorMessage={apiErrorMessage(attendance.error)} onRetry={() => { void attendance.refetch() }}>
            <div className="table-wrap"><ResponsiveTable aria-label="Danh sách điểm danh trẻ">
              <thead><tr><th>Trẻ / mã trẻ</th><th>Tình trạng điểm danh</th><th>Ghi chú</th><th>Đối chiếu suất theo bữa</th></tr></thead>
              <tbody>{filtered.map(item => {
                const student = attendance.data!.students.find(row => row.studentId === item.studentId)!
                const daySummary = student.dayAbsenceSummary ?? 'NONE'
                const sessions = student.sessions ?? []
                return <tr key={item.studentId}>
                  <td><strong>{student.fullName}</strong><small>{student.studentCode}</small></td>
                  <td><select className={`attendance-status attendance-status-${item.status}`} aria-label={`Điểm danh ${student.fullName}`} value={item.status} disabled={!canEdit || save.isPending} onChange={event => setStatus(item.studentId, event.target.value as AttendanceStatus)}>
                    {Object.entries(statusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
                  </select></td>
                  <td><input aria-label={`Ghi chú ${student.fullName}`} className="attendance-note" maxLength={500} value={item.note} disabled={!canEdit || save.isPending || item.status === 'UNMARKED'} placeholder="Ghi chú tùy chọn" onChange={event => updateNote(item.studentId, event.target.value)} /></td>
                  <td className="att-reconciliation-cell">
                    <div className="att-reconciliation-cell-body">
                      {daySummary !== 'NONE' && (
                        <span className={`wf-pill ${daySummaryBadges[daySummary].className}`}>
                          {daySummaryBadges[daySummary].label}
                        </span>
                      )}
                      {!sessions.length ? (
                        <span className="att-empty-sessions">Chưa có lịch bữa ăn trong ngày.</span>
                      ) : (
                        <div className="att-reconciliation-list">
                          {sessions.map(session => {
                            const absenceTag = parentAbsenceLabel(session)
                            const discrepancyInfo = session.discrepancy === 'NONE' ? null : discrepancyBadges[session.discrepancy]
                            const cutoffMs = Date.parse(session.cutoffAt)
                            const beforeCutoff = Number.isFinite(cutoffMs) && nowTick < cutoffMs
                            const needsAction = session.discrepancy !== 'NONE' || session.parentAbsenceStatus === 'LATE' || session.parentAbsenceStatus === 'CANCELLED_LATE'
                            const cardStateClass = session.discrepancy !== 'NONE'
                              ? 'att-session-card--mismatch'
                              : student.status !== null
                                ? 'att-session-card--synced'
                                : ''

                            return (
                              <article key={session.mealDayId || session.mealType} className={`att-session-card ${cardStateClass}`}>
                                <div className="att-session-card-head">
                                  <strong>{mealTypeLabel(session.mealType)}</strong>
                                  <span className={`wf-pill ${session.willEat ? 'wf-pill--violet' : 'wf-pill--slate'}`}>
                                    {session.willEat ? 'Có suất' : 'Không có suất'}
                                  </span>
                                </div>
                                <div className="att-session-card-meta">
                                  {absenceTag && <span>{absenceTag}</span>}
                                  {discrepancyInfo ? (
                                    <span className={`wf-pill ${discrepancyInfo.className}`}>{discrepancyInfo.label}</span>
                                  ) : (
                                    student.status !== null && <span className="wf-pill wf-pill--green">Khớp</span>
                                  )}
                                </div>
                                {(needsAction || session.hasServing || session.isPreparationLocked) && (
                                  <div className="att-session-card-actions">
                                    {session.hasServing ? (
                                      <span className="wf-pill wf-pill--slate"><Lock size={13} /> Đã ghi nhận phục vụ</span>
                                    ) : session.isPreparationLocked ? (
                                      <span className="wf-pill wf-pill--slate"><Lock size={13} /> Bếp đã khóa chế biến</span>
                                    ) : needsAction && !session.isSettled && beforeCutoff ? (
                                      <button
                                        type="button"
                                        className="button secondary"
                                        onClick={() => openPortions({ mealId: session.mealDayId, date, classId, tab: 'exceptions', q: student.studentCode })}
                                      >
                                        Ghi ngoại lệ
                                      </button>
                                    ) : needsAction && session.isSettled && !session.isPreparationLocked && !session.hasServing ? (
                                      <button
                                        type="button"
                                        className="button secondary"
                                        onClick={() => openPortions({ mealId: session.mealDayId, date, classId, tab: 'amendments', q: student.studentCode })}
                                      >
                                        Đề xuất điều chỉnh
                                      </button>
                                    ) : needsAction && !session.isSettled && !beforeCutoff ? (
                                      <span className="wf-pill wf-pill--amber">Chờ chốt suất</span>
                                    ) : null}
                                  </div>
                                )}
                              </article>
                            )
                          })}
                        </div>
                      )}
                    </div>
                  </td>
                </tr>
              })}{!filtered.length && <tr><td colSpan={4} className="empty compact">{onlyDiscrepancy && !search ? 'Không có trẻ nào có chênh lệch suất.' : search || onlyDiscrepancy ? 'Không tìm thấy trẻ phù hợp.' : 'Lớp chưa có trẻ ghi danh trong ngày này.'}</td></tr>}</tbody>
            </ResponsiveTable></div>
          </QueryState>
          <div className="attendance-actions">
            <p className={!canEdit ? 'attendance-saved' : isDirty ? 'attendance-unsaved' : attendance.isError ? 'attendance-error' : 'attendance-saved'} role="status">
              {!canEdit ? 'Chế độ chỉ xem (Quản trị viên).' : isDirty ? 'Có thay đổi chưa lưu.' : attendance.isError ? 'Không thể đồng bộ dữ liệu điểm danh.' : 'Dữ liệu đã đồng bộ với máy chủ.'}
            </p>
            {canEdit && <button type="button" className="button primary" disabled={!draftReady || !isDirty || save.isPending} onClick={() => save.mutate()}>{save.isPending ? 'Đang lưu…' : 'Lưu điểm danh'}</button>}
          </div>
        </section>
      </>}
    </QueryState>
  </section>
}
