import './workflow.css'
import { FilterPanel } from '../../components/FilterPanel'
import { DateInput } from '../../components/DateInput'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { canonicalMealType, mealTypeLabel } from '../../lib/mealTypes'
import {
  earlierSchoolDate,
  isUnavailableMealPeriod,
  laterSchoolDate,
  previewAbsenceCutoffs,
  schoolDate,
  schoolDateTime,
  schoolTime,
  schoolToday,
  type AbsenceCutoffPreview,
  type AbsenceCutoffSessionPreview,
  type MealSessionCode,
  type ScheduledMealSession,
} from '../../lib/schoolTime'
import { useDebouncedValue } from '../../lib/useDebouncedValue'
import { SearchFeedback } from '../../components/SearchFeedback'
import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiErrorMessage } from '../../lib/api'
import { CircleAlert, CircleCheck, Info, X } from 'lucide-react'
import { toast } from 'sonner'
import { Modal } from '../../components/Modal'
import { Pagination } from '../../components/Pagination'
import { QueryState } from '../../components/QueryState'

type Child = { studentId: string; fullName: string; className: string; schoolYear: string; yearStartDate: string | null; yearEndDate: string | null; unavailableMealDates?: string[] }
type Year = { code: string; startDate: string; endDate: string }
type Absence = { id: string; studentId: string; studentName: string; fromDate: string; toDate: string; reason: string; reportedAt: string; cancelledAt: string | null; schoolYear: string | null }
type AffectedAbsenceSession = { mealDayId: string; date: string; mealType: string; cutoffAt: string; impact: 'APPLIED_BEFORE_CUTOFF' | 'LATE_AFTER_CUTOFF' }
type AbsenceImpactSummary = { action: 'create' | 'replace'; studentName: string; fromDate: string; toDate: string; affectedSessions: AffectedAbsenceSession[] }
type ParentMenuPreviewItem = { mealDayId?: string; date: string; mealType: string }

const statusLabels: Record<string, string> = { CANCELLED: 'Đã hủy / thay thế', EXPIRED: 'Đã hết hạn', UPCOMING: 'Sắp áp dụng', ACTIVE: 'Đang hiệu lực' }
const statusPillClasses: Record<string, string> = { CANCELLED: 'wf-pill--slate', EXPIRED: 'wf-pill--slate', UPCOMING: 'wf-pill--violet', ACTIVE: 'wf-pill--green' }
const driftCutoffMessage = 'Một hoặc nhiều bữa ăn vừa qua giờ chốt trong lúc bạn đang mở biểu mẫu. Hệ thống đã cập nhật lại cảnh báo ở trên — vui lòng kiểm tra lại và bấm gửi lại nếu vẫn muốn tiếp tục.'
const driftMidnightMessage = 'Đã sang ngày mới theo giờ trường học trong lúc mở biểu mẫu. Vui lòng chọn lại khoảng ngày hợp lệ.'

function toMealSessionCode(value: string): MealSessionCode | null {
  const canonical = canonicalMealType(value)
  return canonical === 'Breakfast' || canonical === 'Lunch' || canonical === 'Snack' ? canonical : null
}

function periodEnd(start: string, period: 'week' | 'month') {
  const date = new Date(`${start}T00:00:00Z`)
  if (!Number.isFinite(date.getTime())) return ''
  if (period === 'week') date.setUTCDate(date.getUTCDate() + 6)
  else {
    const day = date.getUTCDate()
    date.setUTCDate(1)
    date.setUTCMonth(date.getUTCMonth() + 1)
    const last = new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth() + 1, 0)).getUTCDate()
    date.setUTCDate(Math.min(day, last) - 1)
  }
  return date.toISOString().slice(0, 10)
}

function formatSessionPreview(session: AbsenceCutoffSessionPreview): string {
  return `${mealTypeLabel(session.mealType)} ngày ${schoolDate(session.date)} (chốt ${schoolTime(session.cutoffAt)})`
}

function inclusiveDayCount(fromDate: string, toDate: string): number {
  const start = Date.parse(`${fromDate}T00:00:00Z`)
  const end = Date.parse(`${toDate}T00:00:00Z`)
  if (!Number.isFinite(start) || !Number.isFinite(end) || end < start) return 0
  return Math.round((end - start) / 86400000) + 1
}

function hasCutoffWorsened(before: AbsenceCutoffPreview, after: AbsenceCutoffPreview): boolean {
  const beforeLateKeys = new Set(before.lateSessions.map(item => `${item.date}|${item.mealType}`))
  if (after.lateSessions.some(item => !beforeLateKeys.has(`${item.date}|${item.mealType}`))) {
    return true
  }
  if (before.status !== 'ALL_LATE' && after.status === 'ALL_LATE') return true
  if (before.status === 'ALL_TIMELY' && after.status === 'PARTIAL_LATE') return true
  return false
}

function CutoffPreviewNotice({ fromDate, toDate, preview }: Readonly<{ fromDate: string; toDate: string; preview: AbsenceCutoffPreview }>) {
  if (preview.status === 'NONE') return null
  const totalSessions = preview.timelySessionsCount + preview.lateSessions.length
  const scheduledServingDays = Math.max(0, preview.servingDays - preview.unscheduledServingDays)
  const shownLate = preview.lateSessions.slice(0, 6)
  const extraLateCount = preview.lateSessions.length - shownLate.length
  const nextTimelyText = preview.nextTimelySessions.map(formatSessionPreview).join(', ')

  return <>
    {fromDate !== toDate && (
      <p className="form-help">
        {preview.mode === 'ACTUAL' && (
          <>Khoảng {preview.totalDays} ngày · {preview.servingDays} ngày có phục vụ bữa ăn ({totalSessions} phiên đã công bố). Một lần gửi sẽ áp dụng cho toàn bộ các bữa trong khoảng ngày này.</>
        )}
        {preview.mode === 'PARTIAL_ACTUAL' && (
          <>Khoảng {preview.totalDays} ngày · {totalSessions} phiên đã công bố ({scheduledServingDays} ngày đã có lịch), còn {preview.unscheduledServingDays} ngày chưa mở lịch. Một lần gửi sẽ áp dụng cho toàn bộ các bữa trong khoảng ngày này.</>
        )}
        {preview.mode === 'ESTIMATED_SCHEDULE' && (
          <>Khoảng {preview.totalDays} ngày · {preview.servingDays} ngày có lịch phục vụ theo lịch trường. Một lần gửi sẽ áp dụng cho toàn bộ các bữa nhà trường mở trong khoảng ngày này.</>
        )}
      </p>
    )}

    {preview.status === 'PARTIAL_LATE' && (
      <div className="wf-banner wf-banner--warn" role="alert">
        <CircleAlert size={18} />
        <div className="wf-banner-body">
          {preview.mode === 'ESTIMATED_SCHEDULE' ? (
            <>
              <strong>Dự kiến theo khung giờ chốt chuẩn: có mốc bữa đã qua giờ chốt nên sẽ giữ nguyên suất nếu nhà trường mở phiên:</strong>
              <ul>
                {shownLate.map(session => (
                  <li key={`${session.date}-${session.mealType}`}>{formatSessionPreview(session)}</li>
                ))}
              </ul>
              {extraLateCount > 0 && <p>… và {extraLateCount} mốc khung giờ khác đã qua.</p>}
              <p>
                Các mốc khung giờ còn lại chưa tới giờ chốt sẽ tự động trừ suất nếu có phiên mở
                {nextTimelyText ? ` (sắp tới: ${nextTimelyText})` : ''}.
              </p>
              <p>Chưa lấy được lịch thực đơn cụ thể nên chỉ đối chiếu theo các mốc giờ chốt chuẩn; số bữa áp dụng thực tế phụ thuộc số phiên nhà trường mở trong từng ngày (xem kết quả chính thức ngay sau khi gửi).</p>
            </>
          ) : (
            <>
              <strong>Có {preview.lateSessions.length} phiên đã công bố đã qua giờ chốt nên vẫn giữ nguyên suất ăn:</strong>
              <ul>
                {shownLate.map(session => (
                  <li key={`${session.date}-${session.mealType}`}>{formatSessionPreview(session)}</li>
                ))}
              </ul>
              {extraLateCount > 0 && <p>… và {extraLateCount} phiên khác đã qua giờ chốt.</p>}
              {preview.timelySessionsCount > 0 && (
                <p>
                  Còn <strong>{preview.timelySessionsCount} phiên đúng hạn</strong> sẽ áp dụng trừ suất
                  {nextTimelyText ? ` (tiếp theo: ${nextTimelyText})` : ''}.
                </p>
              )}
              {preview.mode === 'PARTIAL_ACTUAL' && preview.unscheduledServingDays > 0 && (
                <p>
                  {preview.timelySessionsCount === 0
                    ? `Các phiên đã công bố đều đã qua giờ chốt; còn ${preview.unscheduledServingDays} ngày phục vụ chưa công bố thực đơn sẽ áp dụng theo giờ chốt từng bữa khi nhà trường mở lịch.`
                    : `Còn ${preview.unscheduledServingDays} ngày phục vụ chưa công bố thực đơn sẽ áp dụng theo giờ chốt từng bữa khi nhà trường mở lịch.`}
                </p>
              )}
              {preview.mode === 'ACTUAL' && (
                <p>Đối chiếu theo lịch thực đơn đã công bố; kết quả áp dụng chính thức sẽ hiển thị ngay sau khi gửi.</p>
              )}
            </>
          )}
        </div>
      </div>
    )}

    {preview.status === 'ALL_LATE' && (
      <div className="wf-banner wf-banner--warn" role="alert">
        <CircleAlert size={18} />
        <div className="wf-banner-body">
          {preview.mode === 'ESTIMATED_SCHEDULE' ? (
            <>
              <strong>Dự kiến theo khung giờ chốt chuẩn: toàn bộ các mốc giờ chốt trong khoảng đã qua</strong>
              <ul>
                {shownLate.map(session => (
                  <li key={`${session.date}-${session.mealType}`}>{formatSessionPreview(session)}</li>
                ))}
              </ul>
              {extraLateCount > 0 && <p>… và {extraLateCount} mốc khung giờ khác đã qua.</p>}
              <p>Chưa lấy được lịch thực đơn cụ thể nên chỉ đối chiếu theo các mốc giờ chốt chuẩn; hệ thống không tự trừ suất đối với các phiên đã qua giờ chốt và phụ huynh vẫn có thể gửi đơn để giáo viên nắm khi điểm danh (xem kết quả chính thức ngay sau khi gửi).</p>
            </>
          ) : (
            <>
              <strong>Tất cả {preview.lateSessions.length} phiên đã công bố trong khoảng đã qua giờ chốt</strong>
              <ul>
                {shownLate.map(session => (
                  <li key={`${session.date}-${session.mealType}`}>{formatSessionPreview(session)}</li>
                ))}
              </ul>
              {extraLateCount > 0 && <p>… và {extraLateCount} phiên khác đã qua giờ chốt.</p>}
              <p>Hệ thống không tự trừ suất đối với các phiên đã qua giờ chốt; phụ huynh vẫn có thể gửi đơn để giáo viên nắm khi điểm danh.</p>
              {preview.mode === 'ACTUAL' && (
                <p>Đối chiếu theo lịch thực đơn đã công bố; kết quả áp dụng chính thức sẽ hiển thị ngay sau khi gửi.</p>
              )}
            </>
          )}
        </div>
      </div>
    )}

    {preview.status === 'ALL_TIMELY' && (
      <div className="wf-banner wf-banner--info">
        <Info size={18} />
        <div className="wf-banner-body">
          {preview.mode === 'ESTIMATED_SCHEDULE' ? (
            <>
              <strong>Dự kiến theo khung giờ chốt chuẩn: các mốc giờ chốt trong khoảng vẫn còn trong hạn</strong>
              <p>Chưa lấy được lịch thực đơn cụ thể nên chỉ đối chiếu theo các mốc giờ chốt chuẩn; số bữa áp dụng thực tế phụ thuộc số phiên nhà trường mở trong từng ngày (xem kết quả chính thức ngay sau khi gửi).</p>
            </>
          ) : preview.mode === 'PARTIAL_ACTUAL' ? (
            <>
              <strong>Tất cả {preview.timelySessionsCount} phiên đã công bố đều còn trong hạn trước giờ chốt</strong>
              <p>Còn {preview.unscheduledServingDays} ngày phục vụ chưa công bố thực đơn sẽ tự động áp dụng theo giờ chốt từng bữa khi nhà trường mở lịch.</p>
            </>
          ) : (
            <>
              <strong>Toàn bộ {preview.timelySessionsCount} phiên đã công bố trong khoảng vẫn còn trong hạn trước giờ chốt</strong>
              <p>Hệ thống sẽ tự động trừ suất cho các phiên đã công bố trong khoảng ngày đã chọn.</p>
              <p>Đối chiếu theo lịch thực đơn đã công bố; kết quả áp dụng chính thức sẽ hiển thị ngay sau khi gửi.</p>
            </>
          )}
        </div>
      </div>
    )}
  </>
}

export function AbsencesPage() {
  const queryClient = useQueryClient()
  const [createOpen, setCreateOpen] = useState(false)
  const [cancelTarget, setCancelTarget] = useState<Absence | null>(null)
  const [search, setSearch] = useState('')
  const searchTerm = useDebouncedValue(search.trim())
  const searchWaiting = search.trim() !== searchTerm
  const [filterStudent, setFilterStudent] = useState('')
  const [filterStatus, setFilterStatus] = useState('')
  const [page, setPage] = useState(1)
  const [studentId, setStudentId] = useState('')
  const [fromDate, setFromDate] = useState(() => schoolToday())
  const [toDate, setToDate] = useState(() => schoolToday())
  const [reason, setReason] = useState('')
  const [editing, setEditing] = useState<Absence | null>(null)
  const [editFrom, setEditFrom] = useState('')
  const [editTo, setEditTo] = useState('')
  const [editReason, setEditReason] = useState('')
  const [lastImpact, setLastImpact] = useState<AbsenceImpactSummary | null>(null)
  const [cutoffDriftNotice, setCutoffDriftNotice] = useState('')
  const [nowTick, setNowTick] = useState(() => Date.now())

  const anyModalOpen = createOpen || !!editing || !!cancelTarget
  useEffect(() => {
    if (!anyModalOpen) return
    const syncNow = () => setNowTick(Date.now())
    syncNow()
    const timer = window.setInterval(syncNow, 60000)
    const onVisibilityChange = () => {
      if (document.visibilityState === 'visible') syncNow()
    }
    window.addEventListener('focus', syncNow)
    document.addEventListener('visibilitychange', onVisibilityChange)
    return () => {
      window.clearInterval(timer)
      window.removeEventListener('focus', syncNow)
      document.removeEventListener('visibilitychange', onVisibilityChange)
    }
  }, [anyModalOpen])

  const today = schoolToday(new Date(nowTick))
  const children = useQuery({ queryKey: ['parent-students'], queryFn: async () => (await api.get<Child[]>('/parent/students')).data })
  const years = useQuery({ queryKey: ['academic-years'], queryFn: async () => (await api.get<Year[]>('/academic-years')).data })

  const child = children.data?.find(x => x.studentId === studentId)
  const unavailable = isUnavailableMealPeriod(fromDate, toDate, child?.unavailableMealDates)
  const editChild = children.data?.find(x => x.studentId === editing?.studentId)
  const editEffectiveFrom = editing ? laterSchoolDate(editFrom, today) : ''
  const editUnavailable = editing ? isUnavailableMealPeriod(editEffectiveFrom, editTo, editChild?.unavailableMealDates) : false
  const editYear = years.data?.find(x => x.code === editing?.schoolYear)
  const cancelChild = children.data?.find(x => x.studentId === cancelTarget?.studentId)
  const cancelEffectiveFrom = cancelTarget ? laterSchoolDate(cancelTarget.fromDate, today) : ''

  const activeModalKind = createOpen ? 'create' : editing ? 'edit' : cancelTarget ? 'cancel' : null
  const targetStudentId = createOpen ? studentId : editing ? editing.studentId : cancelTarget ? cancelTarget.studentId : ''
  const queryFrom = createOpen ? fromDate : editing ? editEffectiveFrom : cancelTarget ? cancelEffectiveFrom : ''
  const queryTo = createOpen ? toDate : editing ? editTo : cancelTarget ? cancelTarget.toDate : ''
  const queryDays = queryFrom && queryTo && queryFrom <= queryTo ? inclusiveDayCount(queryFrom, queryTo) : 0
  const previewMenusEnabled =
    !!activeModalKind &&
    !!targetStudentId &&
    queryDays >= 1 &&
    queryDays <= 62 &&
    !(activeModalKind === 'create' && unavailable) &&
    !(activeModalKind === 'edit' && (editUnavailable || !editYear))

  const previewMenus = useQuery({
    queryKey: ['parent-absence-preview-sessions', activeModalKind, targetStudentId, queryFrom, queryTo],
    enabled: previewMenusEnabled,
    retry: false,
    queryFn: async () => {
      const response = await api.get<{ items?: ParentMenuPreviewItem[] }>(`/parent/students/${targetStudentId}/menus`, {
        params: { from: queryFrom, to: queryTo },
      })
      const rawItems = Array.isArray(response.data?.items) ? response.data.items : []
      const sessions: ScheduledMealSession[] = []
      for (const item of rawItems) {
        if (typeof item?.date !== 'string' || typeof item?.mealType !== 'string') continue
        const mealType = toMealSessionCode(item.mealType)
        if (!mealType) continue
        sessions.push({ date: item.date, mealType })
      }
      return sessions
    },
  })

  const activeActualSessions =
    previewMenusEnabled && previewMenus.isSuccess && (previewMenus.data?.length ?? 0) > 0
      ? previewMenus.data
      : undefined
  const createActualSessions = activeModalKind === 'create' ? activeActualSessions : undefined
  const editActualSessions = activeModalKind === 'edit' ? activeActualSessions : undefined
  const cancelActualSessions = activeModalKind === 'cancel' ? activeActualSessions : undefined

  const createPreview = previewAbsenceCutoffs(fromDate, toDate, child?.unavailableMealDates, new Date(nowTick), createActualSessions)
  const editPreview = editing
    ? previewAbsenceCutoffs(editEffectiveFrom, editTo, editChild?.unavailableMealDates, new Date(nowTick), editActualSessions)
    : null
  const cancelPreview = cancelTarget
    ? previewAbsenceCutoffs(cancelEffectiveFrom, cancelTarget.toDate, cancelChild?.unavailableMealDates, new Date(nowTick), cancelActualSessions)
    : null
  const cancelTotalDays = cancelTarget ? inclusiveDayCount(cancelTarget.fromDate, cancelTarget.toDate) : 0

  const absences = useQuery({
    queryKey: ['parent-absences', page, filterStudent, filterStatus, searchTerm],
    enabled: !searchWaiting,
    queryFn: async () => (await api.get<{ items: Absence[]; total: number; students: { studentId: string; name: string }[] }>('/parent/absences/search', {
      params: { page, studentId: filterStudent || undefined, status: filterStatus || undefined, search: searchTerm || undefined },
    })).data,
  })
  useEffect(() => {
    if (absences.data) setPage(previous => Math.min(previous, Math.max(1, Math.ceil(absences.data.total / 25))))
  }, [absences.data])

  const report = useMutation({
    mutationFn: () => api.post<{ id: string; affectedSessions?: AffectedAbsenceSession[] }>('/parent/absences', { studentId, fromDate, toDate, reason }),
    onSuccess: async response => {
      const studentName = child?.fullName ?? children.data?.find(x => x.studentId === studentId)?.fullName ?? 'Trẻ'
      setLastImpact({
        action: 'create',
        studentName,
        fromDate,
        toDate,
        affectedSessions: response.data?.affectedSessions ?? [],
      })
      setCutoffDriftNotice('')
      setCreateOpen(false)
      setReason('')
      toast.success('Đã lưu đăng ký. Phiên đã qua giờ chốt giữ nguyên số suất; phiên chưa chốt sẽ áp dụng thay đổi.')
      await queryClient.invalidateQueries({ queryKey: ['parent-absences'] })
    },
    onError: async error => { toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }); await children.refetch() },
  })

  const cancel = useMutation({
    mutationFn: (id: string) => api.post(`/parent/absences/${id}/cancel`),
    onSuccess: async () => {
      setCutoffDriftNotice('')
      setCancelTarget(null)
      toast.success('Đã hủy báo vắng. Phiên đã qua giờ chốt vẫn giữ nguyên số suất; phiên chưa chốt sẽ tính theo đăng ký hiện tại.')
      await queryClient.invalidateQueries({ queryKey: ['parent-absences'] })
    },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }),
  })

  const update = useMutation({
    mutationFn: () => api.post<{ id: string; replacedId: string; affectedSessions?: AffectedAbsenceSession[] }>(`/parent/absences/${editing!.id}/replace`, {
      studentId: editing!.studentId,
      fromDate: editFrom,
      toDate: editTo,
      reason: editReason,
    }),
    onSuccess: async response => {
      if (editing) {
        setLastImpact({
          action: 'replace',
          studentName: editing.studentName,
          fromDate: editFrom,
          toDate: editTo,
          affectedSessions: response.data?.affectedSessions ?? [],
        })
      }
      setCutoffDriftNotice('')
      setEditing(null)
      toast.success('Đã cập nhật đăng ký. Phiên đã qua giờ chốt giữ nguyên số suất; phiên chưa chốt sẽ áp dụng thay đổi.')
      await queryClient.invalidateQueries({ queryKey: ['parent-absences'] })
    },
    onError: async error => { toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }); await children.refetch() },
  })

  function submitCreate(event: FormEvent) {
    event.preventDefault()
    if (report.isPending || unavailable || !child?.yearEndDate) return
    const submitNow = new Date()
    const freshToday = schoolToday(submitNow)
    if (fromDate < freshToday) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftMidnightMessage)
      return
    }
    const freshPreview = previewAbsenceCutoffs(fromDate, toDate, child.unavailableMealDates, submitNow, createActualSessions)
    if (hasCutoffWorsened(createPreview, freshPreview)) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftCutoffMessage)
      return
    }
    setCutoffDriftNotice('')
    report.mutate()
  }

  function submitEdit(event: FormEvent) {
    event.preventDefault()
    if (!editing || update.isPending || editUnavailable || !editReason.trim() || !editYear) return
    const submitNow = new Date()
    const freshToday = schoolToday(submitNow)
    if (editTo < freshToday || (editFrom < freshToday && editFrom !== editing.fromDate)) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftMidnightMessage)
      return
    }
    const freshEffectiveFrom = laterSchoolDate(editFrom, freshToday)
    const freshPreview = previewAbsenceCutoffs(freshEffectiveFrom, editTo, editChild?.unavailableMealDates, submitNow, editActualSessions)
    if (editPreview && hasCutoffWorsened(editPreview, freshPreview)) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftCutoffMessage)
      return
    }
    setCutoffDriftNotice('')
    update.mutate()
  }

  function confirmCancel() {
    if (!cancelTarget || cancel.isPending) return
    const submitNow = new Date()
    const freshToday = schoolToday(submitNow)
    if (cancelTarget.toDate < freshToday) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftMidnightMessage)
      return
    }
    const freshCancelFrom = laterSchoolDate(cancelTarget.fromDate, freshToday)
    const freshPreview = previewAbsenceCutoffs(freshCancelFrom, cancelTarget.toDate, cancelChild?.unavailableMealDates, submitNow, cancelActualSessions)
    if (cancelPreview && hasCutoffWorsened(cancelPreview, freshPreview)) {
      setNowTick(submitNow.getTime())
      setCutoffDriftNotice(driftCutoffMessage)
      return
    }
    setCutoffDriftNotice('')
    cancel.mutate(cancelTarget.id)
  }

  function openCreate() {
    const now = Date.now()
    const freshToday = schoolToday(new Date(now))
    setNowTick(now)
    setCutoffDriftNotice('')
    setFromDate(freshToday)
    setToDate(freshToday)
    void children.refetch()
    setCreateOpen(true)
  }

  function closeCreate() {
    setCutoffDriftNotice('')
    setCreateOpen(false)
  }

  function openEdit(item: Absence) {
    setNowTick(Date.now())
    setCutoffDriftNotice('')
    setEditing(item)
    setEditFrom(item.fromDate)
    setEditTo(item.toDate)
    setEditReason(item.reason)
  }

  function closeEdit() {
    setCutoffDriftNotice('')
    setEditing(null)
  }

  function openCancel(item: Absence) {
    setNowTick(Date.now())
    setCutoffDriftNotice('')
    setCancelTarget(item)
  }

  function closeCancel() {
    setCutoffDriftNotice('')
    setCancelTarget(null)
  }

  const statusOf = (item: Absence) => {
    if (item.cancelledAt) return 'CANCELLED'
    if (item.toDate < today) return 'EXPIRED'
    if (item.fromDate > today) return 'UPCOMING'
    return 'ACTIVE'
  }
  const rows = absences.data?.items ?? []
  const impactAppliedCount = lastImpact?.affectedSessions.filter(item => item.impact === 'APPLIED_BEFORE_CUTOFF').length ?? 0
  const impactLateCount = lastImpact?.affectedSessions.filter(item => item.impact === 'LATE_AFTER_CUTOFF').length ?? 0

  return <>
    <div className="eyebrow">PHỤ HUYNH</div>
    <h1>Báo vắng / Không ăn tại trường</h1>
    <p className="lead">Trẻ vẫn đi học có thể đăng ký không ăn tại trường theo tuần, tháng hoặc đến hết năm học. Khoảng ngày nằm trong niên khóa của trẻ; không tự kéo dài sang năm học mới. Việc đăng ký không thay đổi ghi danh học.</p>
    {children.data?.length === 0 && <p>Bạn chưa có trẻ được liên kết. <a href="#/links">Gửi yêu cầu liên kết trẻ</a> để nhà trường duyệt.</p>}

    {createOpen && <Modal title="Đăng ký không ăn" busy={report.isPending} onClose={closeCreate}><form className="workflow-form" onSubmit={submitCreate}>
      <div className="workflow-fields">
        <label className="field">Trẻ<select required value={studentId} onChange={e => {
          const freshToday = schoolToday()
          setCutoffDriftNotice('')
          setStudentId(e.target.value)
          setFromDate(freshToday)
          setToDate(freshToday)
        }}><option value="">Chọn trẻ</option>
          {children.data?.map(item => <option key={item.studentId} value={item.studentId}>{item.fullName} · {item.className}</option>)}</select></label>
        <label className="field">Từ ngày<DateInput required min={child?.yearStartDate && child.yearStartDate > today ? child.yearStartDate : today} max={child?.yearEndDate ?? undefined} value={fromDate} onChange={value => {
          setCutoffDriftNotice('')
          setFromDate(value)
          if (toDate < value) setToDate(value)
        }} /></label>
        <label className="field">Đến ngày<DateInput required min={fromDate} max={child?.yearEndDate ?? undefined} value={toDate} onChange={value => {
          setCutoffDriftNotice('')
          setToDate(value)
        }} /></label>
      </div>
      <div className="form-actions">
        {(['week', 'month'] as const).map((period, index) => <button type="button" className="button secondary" key={period} disabled={!child?.yearEndDate || !fromDate} onClick={() => {
          const end = periodEnd(fromDate, period)
          setCutoffDriftNotice('')
          setToDate(earlierSchoolDate(end, child!.yearEndDate!))
        }}>{['1 tuần', '1 tháng'][index]}</button>)}
        <button type="button" className="button secondary" data-compact-label="Cả năm" aria-label="Đến hết năm học" title="Đến hết năm học" disabled={!child?.yearEndDate} onClick={() => {
          setCutoffDriftNotice('')
          setToDate(child!.yearEndDate!)
        }}>Đến hết năm học</button>
      </div>
      {child && <p className="form-help">Năm học {child.schoolYear}: {child.yearStartDate && child.yearEndDate ? `${schoolDate(child.yearStartDate)} đến ${schoolDate(child.yearEndDate)}` : 'Chưa thiết lập ngày bắt đầu/kết thúc. Liên hệ nhà trường.'}</p>}
      <p className="form-help">Tính cả ngày bắt đầu và kết thúc. Đăng ký áp dụng cho tất cả bữa có phục vụ trong khoảng ngày đã chọn. Mỗi phiên được xét theo giờ chốt: bữa sáng 21:00 hôm trước; bữa trưa và bữa phụ 07:00 trong ngày. Phiên đã qua giờ chốt giữ nguyên số suất.</p>
      {!unavailable && child && <CutoffPreviewNotice fromDate={fromDate} toDate={toDate} preview={createPreview} />}
      <label className="field">Lý do<textarea required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
      {unavailable && <output aria-live="polite" className="form-help">Nhà trường không phục vụ ăn trong khoảng ngày đã chọn. Không cần đăng ký không ăn cho trẻ.</output>}
      {cutoffDriftNotice && (
        <div className="wf-banner wf-banner--danger" role="alert">
          <CircleAlert size={18} />
          <div className="wf-banner-body"><p>{cutoffDriftNotice}</p></div>
        </div>
      )}
      <button type="submit" className="button primary" disabled={report.isPending || !child?.yearEndDate || unavailable}>Gửi đăng ký</button>
      {children.isError ? <div className="form-error" role="alert"><p>Không tải được danh sách trẻ.</p><button type="button" className="button secondary" onClick={() => void children.refetch()}>Thử lại danh sách trẻ</button></div> : !children.isPending && !children.data?.length && <p className="form-error">Tài khoản chưa được liên kết với trẻ. Vào mục Liên kết trẻ để gửi yêu cầu.</p>}
    </form></Modal>}

    {lastImpact && <section className="panel form-panel" aria-label="Kết quả áp dụng đăng ký không ăn">
      <div className="panel-head">
        <div>
          <h2>{lastImpact.action === 'replace' ? 'Kết quả cập nhật đăng ký' : 'Kết quả đăng ký không ăn'} · {lastImpact.studentName}</h2>
          <p>
            Khoảng ngày: {lastImpact.fromDate === lastImpact.toDate ? schoolDate(lastImpact.fromDate) : `${schoolDate(lastImpact.fromDate)} – ${schoolDate(lastImpact.toDate)}`}
            {lastImpact.affectedSessions.length > 0 && ` · ${impactAppliedCount} bữa đúng hạn đã trừ suất · ${impactLateCount} bữa trễ giờ chốt vẫn giữ suất`}
          </p>
        </div>
        <button type="button" className="button secondary" onClick={() => setLastImpact(null)}><X size={16} /> Đóng thông báo</button>
      </div>
      <div className="workflow-form">
        {!lastImpact.affectedSessions.length ? (
          <div className="wf-banner wf-banner--info">
            <Info size={18} />
            <div className="wf-banner-body">
              <p>Nhà trường chưa mở lịch bữa ăn cụ thể trong khoảng ngày này; hệ thống sẽ tự áp dụng theo giờ chốt khi tạo lịch bữa.</p>
            </div>
          </div>
        ) : (
          <div className="wf-session-grid">
            {lastImpact.affectedSessions.map(session => {
              const applied = session.impact === 'APPLIED_BEFORE_CUTOFF'
              return (
                <article
                  key={session.mealDayId || `${session.date}-${session.mealType}`}
                  className={`wf-session-card ${applied ? 'wf-session-card--timely' : 'wf-session-card--late'}`}
                >
                  <div className="wf-session-card-head">
                    <strong>{mealTypeLabel(session.mealType)} · {schoolDate(session.date)}</strong>
                    <span className={`wf-pill ${applied ? 'wf-pill--green' : 'wf-pill--amber'}`}>
                      {applied ? <CircleCheck size={14} /> : <CircleAlert size={14} />}
                      {applied ? 'Đúng hạn · Đã trừ suất' : 'Trễ giờ chốt · Vẫn giữ suất'}
                    </span>
                  </div>
                  <div className="wf-session-card-meta">
                    <span>Chốt: {schoolDateTime(session.cutoffAt)}</span>
                    {!applied && <span>Liên hệ giáo viên nếu cần hỗ trợ</span>}
                  </div>
                </article>
              )
            })}
          </div>
        )}
      </div>
    </section>}

    <section className="panel workflow-lists">
      <div className="panel-head"><h2>Đăng ký đã gửi</h2><button type="button" className="button primary" onClick={openCreate}>Đăng ký không ăn</button></div>
      <FilterPanel activeCount={[searchTerm, filterStudent, filterStatus].filter(Boolean).length}>
        <div className="list-toolbar">
          <label className="field">Tìm kiếm<input placeholder="Tên trẻ hoặc lý do" value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
          <label className="field">Trẻ<select value={filterStudent} onChange={e => { setFilterStudent(e.target.value); setPage(1) }}><option value="">Tất cả trẻ</option>{absences.data?.students.map(item => <option key={item.studentId} value={item.studentId}>{item.name}</option>)}</select></label>
          <label className="field">Trạng thái<select value={filterStatus} onChange={e => { setFilterStatus(e.target.value); setPage(1) }}><option value="">Tất cả</option>{Object.entries(statusLabels).map(([id, label]) => <option key={id} value={id}>{label}</option>)}</select></label>
        </div>
      </FilterPanel>
      <SearchFeedback waiting={searchWaiting} fetching={absences.isFetching} />
      <QueryState loading={absences.isPending} error={absences.isError} loadingMessage="Đang tải…" errorMessage="Không tải được đăng ký." onRetry={() => void absences.refetch()}>
        <div className="table-wrap"><ResponsiveTable>
          <thead><tr><th scope="col">Trẻ</th><th scope="col">Từ ngày</th><th scope="col">Đến ngày</th><th scope="col">Ngày báo</th><th scope="col">Lý do</th><th scope="col">Trạng thái</th><th scope="col">Thao tác</th></tr></thead>
          <tbody>{rows.map(item => {
            const status = statusOf(item)
            return <tr key={item.id}>
              <td><strong>{item.studentName}</strong></td>
              <td>{schoolDate(item.fromDate)}</td>
              <td>{schoolDate(item.toDate)}</td>
              <td>{schoolDateTime(item.reportedAt)}</td>
              <td>{item.reason}</td>
              <td><span className={`wf-pill ${statusPillClasses[status]}`}>{statusLabels[status]}</span></td>
              <td>{!item.cancelledAt && item.toDate >= today ? <div className="table-actions"><button type="button" className="button secondary" onClick={() => openEdit(item)} disabled={cancel.isPending}>Sửa</button><button type="button" className="button danger" onClick={() => openCancel(item)} disabled={cancel.isPending}>Hủy / Ăn lại</button></div> : '—'}</td>
            </tr>
          })}
          {!rows.length && <tr><td colSpan={7} className="empty compact">{searchTerm || filterStudent || filterStatus ? 'Không có đăng ký phù hợp bộ lọc.' : 'Chưa có đăng ký không ăn.'}</td></tr>}</tbody>
        </ResponsiveTable></div>
      </QueryState>
      <Pagination page={page} total={absences.data?.total ?? 0} pageSize={25} busy={searchWaiting || absences.isFetching} onChange={setPage} />
    </section>

    {cancelTarget && cancelPreview && <Modal title={`Hủy đăng ký: ${cancelTarget.studentName}`} busy={cancel.isPending} onClose={closeCancel}>
      <div className="workflow-form">
        <p>Hủy khoảng không ăn từ {schoolDate(cancelTarget.fromDate)} đến {schoolDate(cancelTarget.toDate)}? Số suất đã qua giờ chốt giữ nguyên; lịch sử đăng ký vẫn được lưu.</p>
        {cancelTarget.fromDate !== cancelTarget.toDate && (
          <p className="form-help">Khoảng hủy gồm {cancelTotalDays} ngày ({schoolDate(cancelTarget.fromDate)} – {schoolDate(cancelTarget.toDate)}).</p>
        )}
        {(cancelPreview.lateSessions.length > 0 || cancelTarget.fromDate < today) && (
          <div className="wf-banner wf-banner--warn" role="alert">
            <CircleAlert size={18} />
            <div className="wf-banner-body">
              <strong>
                {cancelPreview.mode === 'ESTIMATED_SCHEDULE'
                  ? 'Dự kiến theo khung giờ chốt chuẩn: các mốc bữa đã qua giờ chốt vẫn giữ nguyên suất đã chốt'
                  : cancelPreview.lateSessions.length > 0
                    ? `Có ${cancelPreview.lateSessions.length} phiên đã qua giờ chốt vẫn giữ nguyên suất đã chốt`
                    : 'Những phiên của ngày đã qua vẫn giữ nguyên suất đã chốt'}
              </strong>
              {cancelPreview.lateSessions.length > 0 && (
                <ul>
                  {cancelPreview.lateSessions.slice(0, 6).map(session => (
                    <li key={`${session.date}-${session.mealType}`}>{formatSessionPreview(session)}</li>
                  ))}
                </ul>
              )}
              <p>Nếu trẻ đi học lại, hãy báo giáo viên để được hỗ trợ kịp thời.</p>
            </div>
          </div>
        )}
        {(cancelPreview.timelySessionsCount > 0 || (cancelPreview.mode === 'PARTIAL_ACTUAL' && cancelPreview.unscheduledServingDays > 0)) && (
          <div className="wf-banner wf-banner--success">
            <CircleCheck size={18} />
            <div className="wf-banner-body">
              {cancelPreview.mode === 'ACTUAL' && (
                <strong>{cancelPreview.timelySessionsCount} phiên chưa qua giờ chốt sẽ được khôi phục suất ăn tự động.</strong>
              )}
              {cancelPreview.mode === 'PARTIAL_ACTUAL' && (
                <strong>
                  {cancelPreview.timelySessionsCount > 0
                    ? `${cancelPreview.timelySessionsCount} phiên đã công bố chưa qua giờ chốt sẽ được khôi phục suất ăn tự động; còn ${cancelPreview.unscheduledServingDays} ngày chưa mở lịch sẽ áp dụng theo giờ chốt khi nhà trường mở phiên.`
                    : `Còn ${cancelPreview.unscheduledServingDays} ngày chưa mở lịch thực đơn sẽ áp dụng theo giờ chốt khi nhà trường mở phiên.`}
                </strong>
              )}
              {cancelPreview.mode === 'ESTIMATED_SCHEDULE' && (
                <strong>Dự kiến theo khung giờ chốt chuẩn: các phiên chưa qua giờ chốt trong khoảng ngày còn lại sẽ được khôi phục suất ăn tự động (phụ thuộc lịch phiên thực tế nhà trường mở).</strong>
              )}
            </div>
          </div>
        )}
        {cutoffDriftNotice && (
          <div className="wf-banner wf-banner--danger" role="alert">
            <CircleAlert size={18} />
            <div className="wf-banner-body"><p>{cutoffDriftNotice}</p></div>
          </div>
        )}
        <div className="form-actions">
          <button type="button" className="button secondary" disabled={cancel.isPending} onClick={closeCancel}>Quay lại</button>
          <button type="button" className="button danger" disabled={cancel.isPending} onClick={confirmCancel}>Xác nhận hủy</button>
        </div>
      </div>
    </Modal>}

    {editing && <Modal title={`Cập nhật: ${editing.studentName}`} description="Bản cũ được giữ trong lịch sử. Đăng ký áp dụng cho tất cả bữa có phục vụ trong khoảng ngày; phiên đã qua giờ chốt không thay đổi." busy={update.isPending} onClose={closeEdit}>
      <form className="workflow-form" onSubmit={submitEdit}>
        <label className="field">Từ ngày<DateInput required disabled={update.isPending} min={earlierSchoolDate(editing.fromDate, today)} value={editFrom} onChange={value => {
          setCutoffDriftNotice('')
          setEditFrom(value)
        }} /></label>
        <p className="form-help">Nếu ngày bắt đầu đã qua, giữ nguyên ngày đó hoặc chọn một ngày từ hôm nay.</p>
        <p className="form-help">{editYear ? `Năm học ${editYear.code}: ${schoolDate(editYear.startDate)} đến ${schoolDate(editYear.endDate)}` : 'Nhà trường chưa thiết lập mốc năm học. Bạn vẫn có thể hủy đăng ký để ăn lại.'}</p>
        <label className="field">Đến ngày<DateInput required disabled={update.isPending} min={laterSchoolDate(editFrom, today)} max={editYear?.endDate} value={editTo} onChange={value => {
          setCutoffDriftNotice('')
          setEditTo(value)
        }} /></label>
        {!editUnavailable && editYear && editPreview && <CutoffPreviewNotice fromDate={editEffectiveFrom} toDate={editTo} preview={editPreview} />}
        <label className="field">Lý do<textarea required maxLength={500} disabled={update.isPending} value={editReason} onChange={e => setEditReason(e.target.value)} /></label>
        {editUnavailable && <output aria-live="polite" className="form-help">Nhà trường không phục vụ ăn trong khoảng ngày đã chọn. Không cần đăng ký không ăn cho trẻ.</output>}
        {cutoffDriftNotice && (
          <div className="wf-banner wf-banner--danger" role="alert">
            <CircleAlert size={18} />
            <div className="wf-banner-body"><p>{cutoffDriftNotice}</p></div>
          </div>
        )}
        <div className="form-actions"><button type="button" className="button secondary" disabled={update.isPending} onClick={closeEdit}>Hủy</button><button type="submit" className="button primary" disabled={update.isPending || !editReason.trim() || !editYear || editUnavailable}>Lưu cập nhật</button></div>
      </form>
    </Modal>}
  </>
}
