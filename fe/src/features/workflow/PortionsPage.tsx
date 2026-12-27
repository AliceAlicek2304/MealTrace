import './workflow.css'
import { FilterPanel } from '../../components/FilterPanel'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { SectionSwitcher } from '../../components/SectionSwitcher'
import { useDeadline } from '../../lib/useDeadline'
import { parsePortionsHashIntent } from '../../lib/navigation'
import { schoolDate, schoolDateTime, schoolTime } from '../../lib/schoolTime'
import { useEffect, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiErrorMessage } from '../../lib/api'
import { toast } from 'sonner'
import { MealExceptions } from './MealExceptions'
import { PortionAmendments } from './PortionAmendments'
import { SchoolYearPicker } from '../../components/SchoolYearPicker'
import { Pagination } from '../../components/Pagination'
import { Modal } from '../../components/Modal'
import { DateInput } from '../../components/DateInput'
import { QueryState } from '../../components/QueryState'
import { mealTypeLabel } from '../../lib/mealTypes'

type Day = {
  id: string
  date: string
  mealType: string
  schoolYear: string | null
  cutoffAt: string
  isSettled: boolean
  isCancelled: boolean
  cancellationReason: string | null
  pendingAmendmentCount?: number
}
type DayPage = { items: Day[]; total: number }
type Room = { classId: string; className: string; schoolYear: string; studentIds: string[]; studentNames: string[]; absentStudentIds: string[]; isSettled: boolean; version: number; originalCount: number | null; count: number | null; kitchenAdjustment: number }
type Portions = { id: string; date: string; mealType: string; cutoffAt: string; classes: Room[]; isCancelled: boolean; cancellationReason: string | null; isSettled: boolean; publishedMenu?: { version: number; dishes: string[] } | null }
const mealTypeOptions = [
  { value: 'Breakfast', label: 'Bữa sáng' },
  { value: 'Lunch', label: 'Bữa trưa' },
  { value: 'Snack', label: 'Bữa phụ' },
]
function workflowStatusLabel(day: Day): string {
  if (day.isCancelled) return 'Đã hủy'
  if (day.isSettled) return 'Đã chốt'
  return 'Chưa chốt'
}
function workflowStatusClass(day: Day): string {
  if (day.isCancelled) return 'suspended'
  if (day.isSettled) return 'active'
  return ''
}

export function PortionsPage({ roles }: Readonly<{ roles: string[] }>) {
  const queryClient = useQueryClient()
  const isAdmin = roles.includes('ADMIN')
  const isTeacher = roles.includes('TEACHER')
  const [initialIntent] = useState(() => parsePortionsHashIntent())
  const [selected, setSelected] = useState(() => initialIntent.mealId ?? '')
  const [picked, setPicked] = useState<Day | null>(null)
  const [dayPage, setDayPage] = useState(1)
  const [filterDate, setFilterDate] = useState(() => initialIntent.date ?? '')
  const [date, setDate] = useState('')
  const [mealType, setMealType] = useState('')
  const [schoolYear, setSchoolYear] = useState('')
  const [createOpen, setCreateOpen] = useState(false)
  const [detailTab, setDetailTab] = useState<'portions' | 'exceptions' | 'amendments'>(() => initialIntent.tab ?? 'portions')
  const [deepLinkClassId, setDeepLinkClassId] = useState(() => initialIntent.classId ?? '')
  const [deepLinkSearch, setDeepLinkSearch] = useState(() => initialIntent.q ?? '')
  const [roster, setRoster] = useState<Room | null>(null)
  const [confirmSettle, setConfirmSettle] = useState(false)

  useEffect(() => {
    const syncIntent = () => {
      const intent = parsePortionsHashIntent()
      if (!intent.mealId) return
      if (intent.date !== undefined) {
        setFilterDate(intent.date)
        setDayPage(1)
      }
      setSelected(intent.mealId)
      setPicked(null)
      setDetailTab(intent.tab ?? 'portions')
      setDeepLinkClassId(intent.classId ?? '')
      setDeepLinkSearch(intent.q ?? '')
    }
    window.addEventListener('hashchange', syncIntent)
    return () => window.removeEventListener('hashchange', syncIntent)
  }, [])

  const days = useQuery({ queryKey: ['workflow-days', filterDate, dayPage], queryFn: async () => (await api.get<DayPage>('/meal-days/workflow', { params: { date: filterDate || undefined, page: dayPage } })).data })
  const portions = useQuery({ queryKey: ['portions', selected], enabled: !!selected, refetchInterval: 15000,
    queryFn: async () => (await api.get<Portions>(`/meal-days/${selected}/portions`)).data })
  const createDay = useMutation({ mutationFn: () => api.post<Day>('/meal-days', { date, mealType, schoolYear }),
    onSuccess: async response => {
      setCreateOpen(false)
      setDeepLinkClassId('')
      setDeepLinkSearch('')
      setDetailTab('portions')
      setSelected(response.data.id)
      setPicked(response.data)
      toast.success('Đã tạo phiên ăn.')
      await queryClient.invalidateQueries({ queryKey: ['workflow-days'] })
    },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })
  const settle = useMutation({ mutationFn: () => api.post(`/meal-days/${selected}/settle`),
    onSuccess: async () => { setConfirmSettle(false); toast.success('Đã lưu bản chốt suất ăn. Nhà bếp có thể tra cứu bản chốt trong phiên ăn.', { toasterId: 'edit-modal' }); await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['kitchen-settlements'] }),
      queryClient.invalidateQueries({ queryKey: ['workflow-days'] }), queryClient.invalidateQueries({ queryKey: ['portions', selected] }), queryClient.invalidateQueries({ queryKey: ['meal-decisions', selected] })]) },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })
  function submitDay(event: FormEvent) { event.preventDefault(); createDay.mutate() }

  function openDayModal(day: Day, tab: 'portions' | 'exceptions' | 'amendments') {
    setDeepLinkClassId('')
    setDeepLinkSearch('')
    setSelected(day.id)
    setPicked(day)
    setDetailTab(tab)
  }

  function closeDetailModal() {
    setSelected('')
    setPicked(null)
    setRoster(null)
    setConfirmSettle(false)
    setDeepLinkClassId('')
    setDeepLinkSearch('')
    if (window.location.hash.startsWith('#/portions?')) {
      window.history.replaceState(null, '', '#/portions')
    }
  }

  const current = days.data?.items.find(day => day.id === selected) ?? picked
  const modalMealType = current?.mealType ?? portions.data?.mealType
  const modalDate = current?.date ?? portions.data?.date
  const modalCutoffAt = portions.data?.cutoffAt ?? current?.cutoffAt
  const cutoffPassed = useDeadline(modalCutoffAt)
  const cancelled = portions.data?.isCancelled ?? current?.isCancelled
  const settled = portions.data?.isSettled ?? current?.isSettled
  const total = portions.data?.classes.reduce((sum, room) => sum + (room.count ?? room.studentIds.length), 0) ?? 0

  return <><div className="eyebrow">QUẢN LÝ SUẤT ĂN</div><h1>Số suất theo phiên ăn</h1>
    <p className="lead">{isTeacher && !isAdmin ? 'Mở phiên đã chốt rồi chọn “Tạo yêu cầu” để đề xuất điều chỉnh suất trong lớp được phân công. Số suất chỉ đổi sau khi Admin duyệt.' : 'Tổng hợp suất ăn theo lớp từ ghi danh, báo vắng đúng hạn và các ngoại lệ. Sau giờ chốt, bản số liệu được lưu làm căn cứ chuẩn bị bữa ăn.'}</p>
    {createOpen && <Modal title="Tạo phiên ăn" busy={createDay.isPending} onClose={() => setCreateOpen(false)}><form className="workflow-form" onSubmit={submitDay}>
      <label className="field">Ngày ăn<DateInput required value={date} onChange={setDate} /></label>
      <label className="field meal-type-field">Phiên ăn<select aria-label="Phiên ăn" required value={mealType} onChange={e => setMealType(e.target.value)}><option value="" disabled>Chọn bữa ăn</option>{mealTypeOptions.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}</select></label>
      <p className="form-help">Giờ chốt: bữa sáng 21:00 hôm trước; bữa trưa và bữa phụ 07:00 trong ngày.</p>
      <SchoolYearPicker value={schoolYear} onChange={setSchoolYear} configuredOnly />
      <button type="submit" className="button primary" disabled={createDay.isPending}>Tạo phiên</button>
    </form></Modal>}
    <section className="panel workflow-lists"><div className="panel-head"><h2>Danh sách phiên ăn</h2>{isAdmin && <button type="button" className="button primary" onClick={() => setCreateOpen(true)}>Tạo phiên ăn</button>}</div><FilterPanel activeCount={filterDate ? 1 : 0}><div className="list-toolbar">
      <label className="field">Lọc ngày ăn<DateInput value={filterDate} onChange={value => { setFilterDate(value); setDayPage(1) }} /></label>
      <button type="button" className="button secondary" onClick={() => { setFilterDate(''); setDayPage(1) }}>Bỏ lọc</button></div></FilterPanel>
      <QueryState loading={days.isPending} error={days.isError} loadingMessage="Đang tải phiên ăn…" errorMessage="Không tải được phiên ăn." onRetry={() => void days.refetch()}><div className="table-wrap"><ResponsiveTable><thead><tr><th scope="col">Ngày ăn</th><th scope="col">Bữa ăn</th><th scope="col">Năm học</th><th scope="col">Giờ chốt</th><th scope="col">Trạng thái</th><th scope="col">Thao tác</th></tr></thead><tbody>
        {days.data?.items.map(day => {
          const pendingCount = day.pendingAmendmentCount ?? 0
          return <tr key={day.id}><td>{schoolDate(day.date)}</td><td><strong>{mealTypeLabel(day.mealType)}</strong></td><td>{day.schoolYear ?? 'Chưa gắn năm học'}</td><td>{schoolTime(day.cutoffAt)}</td>
            <td><div className="wf-status-group"><span className={`status ${workflowStatusClass(day)}`}>{workflowStatusLabel(day)}</span>{pendingCount > 0 && <span className="wf-pill wf-pill--amber">{pendingCount} chờ duyệt</span>}</div></td>
            <td className="actions">
              {isTeacher && !isAdmin && day.isSettled && !day.isCancelled && <button type="button" className="button secondary" data-compact-label="Điều chỉnh" aria-label={`Tạo yêu cầu điều chỉnh ${mealTypeLabel(day.mealType)} ngày ${schoolDate(day.date)}`} onClick={() => openDayModal(day, 'amendments')}>Tạo yêu cầu</button>}
              {isAdmin && day.isSettled && !day.isCancelled && <button type="button" className="button secondary" data-compact-label={pendingCount > 0 ? 'Xử lý' : 'Điều chỉnh'} aria-label={`${pendingCount > 0 ? 'Xử lý điều chỉnh' : 'Điều chỉnh'} ${mealTypeLabel(day.mealType)} ngày ${schoolDate(day.date)}`} onClick={() => openDayModal(day, 'amendments')}>{pendingCount > 0 ? 'Xử lý điều chỉnh' : 'Điều chỉnh'}</button>}
              <button type="button" className="button secondary" onClick={() => openDayModal(day, 'portions')}>Xem / Quản lý</button>
            </td></tr>
        })}
        {!days.data?.items.length && <tr><td colSpan={6} className="empty compact">Không có phiên ăn phù hợp.</td></tr>}
      </tbody></ResponsiveTable></div></QueryState>
      <Pagination page={dayPage} total={days.data?.total ?? 0} pageSize={25} busy={days.isFetching} onChange={setDayPage} />
    </section>
    {selected && <Modal wide title={`${modalMealType ? mealTypeLabel(modalMealType) : 'Phiên ăn'} · ${modalDate ? schoolDate(modalDate) : ''}`} busy={settle.isPending} onClose={closeDetailModal}>
      <SectionSwitcher label="Nội dung phiên ăn" value={detailTab} onChange={setDetailTab} options={[
        { value: 'portions', label: 'Suất theo lớp' },
        ...(isAdmin || isTeacher ? [{ value: 'exceptions' as const, label: settled ? 'Nguồn trước điều chỉnh' : 'Nguồn / Ngoại lệ' }] : []),
        ...(settled && !cancelled ? [{ value: 'amendments' as const, label: 'Điều chỉnh sau chốt' }] : []),
      ]} />
    {portions.data && !cancelled && <p className="entry">{portions.data.publishedMenu
      ? `Thực đơn đã công bố · Bản ${portions.data.publishedMenu.version} · ${portions.data.publishedMenu.dishes.join(' · ')}`
      : 'Chưa có thực đơn công bố.'}</p>}
    {detailTab === 'portions' && <section className="workflow-lists"><div className="panel-head"><div><h2>Suất ăn theo lớp</h2>
      <p>Giờ chốt: {modalCutoffAt ? schoolDateTime(modalCutoffAt) : '—'} · {total} suất</p>{cancelled && <p className="error">Đã hủy: {portions.data?.cancellationReason ?? current?.cancellationReason}</p>}</div>
      {isAdmin && (current || portions.data) && !settled && !cancelled && <button type="button" className="button primary" disabled={settle.isPending || !cutoffPassed} onClick={() => setConfirmSettle(true)}>Chốt suất ăn</button>}</div>
      <QueryState loading={portions.isPending} error={portions.isError} loadingMessage="Đang tính số suất…" errorMessage="Không tải được danh sách." onRetry={() => void portions.refetch()}><div className="table-wrap"><ResponsiveTable><thead><tr><th scope="col">Lớp</th><th scope="col">Năm học</th><th scope="col">Số suất</th><th scope="col">Trạng thái / phiên bản</th><th scope="col">Thao tác</th></tr></thead><tbody>{portions.data?.classes.map(room =>
        <tr key={room.classId}><td><strong>{room.className}</strong></td><td>{room.schoolYear}</td><td>{room.count ?? room.studentIds.length}{room.kitchenAdjustment !== 0 && <small>{room.studentIds.length} trẻ · điều chỉnh tổng suất {room.kitchenAdjustment > 0 ? "+" : ""}{room.kitchenAdjustment}</small>}</td><td>{room.isSettled ? `Bản ${room.version} · gốc ${room.originalCount} suất` : `${room.absentStudentIds.length} trẻ không có suất dự kiến`}</td>
          <td><button type="button" className="button secondary" onClick={() => setRoster(room)}>Danh sách trẻ</button></td></tr>)}
        {!portions.data?.classes.length && <tr><td colSpan={5} className="empty compact">Chưa có suất theo lớp.</td></tr>}</tbody></ResponsiveTable></div></QueryState></section>}
    {detailTab === 'exceptions' && (isAdmin || isTeacher) && <MealExceptions key={selected} mealId={selected} initialClassId={deepLinkClassId || undefined} initialSearch={deepLinkSearch || undefined} />}
    {detailTab === 'amendments' && settled && !cancelled && portions.data && <PortionAmendments key={selected} mealId={selected} rooms={portions.data.classes} roles={roles} initialView={isTeacher && !isAdmin ? 'candidates' : 'requests'} initialClassId={deepLinkClassId || undefined} initialSearch={deepLinkSearch || undefined} />}
    </Modal>}
    {roster && <Modal title={`Danh sách trẻ có suất · ${roster.className}`} onClose={() => setRoster(null)}><p className="workflow-form">{roster.studentIds.length} trẻ có suất · tổng số suất cần chuẩn bị: {roster.count ?? roster.studentIds.length} · điều chỉnh tổng suất: {roster.kitchenAdjustment > 0 ? "+" : ""}{roster.kitchenAdjustment}</p><div className="table-wrap"><ResponsiveTable><thead><tr><th scope="col">STT</th><th scope="col">Họ tên trẻ</th></tr></thead><tbody>{roster.studentNames.map((name, index) => <tr key={roster.studentIds[index]}><td>{index + 1}</td><td>{name}</td></tr>)}{!roster.studentNames.length && <tr><td colSpan={2} className="empty compact">Không có trẻ có suất.</td></tr>}</tbody></ResponsiveTable></div></Modal>}
    {confirmSettle && <Modal title="Xác nhận chốt suất ăn" busy={settle.isPending} onClose={() => setConfirmSettle(false)}><div className="workflow-form"><p>Chốt {total} suất cho {modalMealType ? mealTypeLabel(modalMealType) : 'phiên ăn'} ngày {modalDate ? schoolDate(modalDate) : '—'}? Bản chốt được lưu làm căn cứ để nhà bếp chuẩn bị. Thay đổi sau giờ chốt cần có yêu cầu điều chỉnh được quản lý duyệt.</p><div className="form-actions"><button type="button" className="button secondary" disabled={settle.isPending} onClick={() => setConfirmSettle(false)}>Quay lại</button><button type="button" className="button primary" disabled={settle.isPending || !cutoffPassed || cancelled || settled || portions.isPending || portions.isError} onClick={() => settle.mutate()}>Xác nhận chốt</button></div></div></Modal>}
  </>
}
