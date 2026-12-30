import { useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api, apiErrorMessage } from '../../lib/api'
import { Modal } from '../../components/Modal'
import { DateInput } from '../../components/DateInput'
import { ClassPicker } from '../../components/ClassPicker'
import { StudentDirectory } from './StudentDirectory'
import { AcademicYears } from './AcademicYears'
import { SchoolYearPicker } from '../../components/SchoolYearPicker'
import { toast } from 'sonner'
import { StudentImportForm } from './StudentImportForm'
import { StudentProfileFields } from './StudentProfileFields'
import { StudentImportHistory } from './StudentImportHistory'
import { preferredSchoolYear } from './preferredSchoolYear'

type Student = { id: string; fullName: string; classId: string }
type NotificationResult = { status: string; message: string; providerMessageId: string | null }
type LinkResult = { parentId: string; fullName: string; email: string | null; phoneNumber: string | null; created: boolean; temporaryPassword: string | null; notification: NotificationResult | null }

function notificationMessage(result: NotificationResult) {
  if (result.status === 'ACCEPTED') return 'Yêu cầu gửi tin đã được tiếp nhận. Hãy kiểm tra nội dung trên WhatsApp của phụ huynh.'
  if (result.status === 'UNKNOWN') return 'Hồ sơ đã lưu; chưa xác định được kết quả gửi tin. Hãy nhờ quản trị viên kiểm tra trước khi gửi lại.'
  if (result.status === 'RATE_LIMITED') return 'Hồ sơ đã lưu; vui lòng đợi ít nhất 60 giây trước lần gửi tiếp theo.'
  return 'Hồ sơ đã lưu nhưng chưa gửi được tin. Hãy liên hệ quản trị viên để được hỗ trợ.'
}

function classCreationMessage(isPending: boolean, isError: boolean, schoolYear: string): string | undefined {
  if (isPending) return 'Đang tải danh sách năm học…'
  if (isError) return 'Không tải được danh sách năm học.'
  if (!schoolYear) return 'Chưa có niên khóa còn hiệu lực hoặc sắp tới được cấu hình.'
  return undefined
}
function prepareClassCreation(isPending: boolean, isError: boolean, schoolYear: string, retry: () => void, requestSetup: () => void): boolean {
  if (isPending) return false
  if (isError) { retry(); return false }
  if (!schoolYear) {
    requestSetup()
    toast.error('Cần cấu hình ngày bắt đầu và kết thúc cho niên khóa trước khi tạo lớp.')
    return false
  }
  return true
}
export function ClassesPage({ isAdmin = true }: Readonly<{ isAdmin?: boolean }>) {
  const queryClient = useQueryClient()
  const notifications = useQuery({ queryKey: ['notification-settings'], queryFn: async () =>
    (await api.get<{ enabled: boolean }>('/notifications/settings')).data })

  const years = useQuery({ queryKey: ['admin-academic-years'], enabled: isAdmin,
    queryFn: async () => (await api.get<{ code: string; startDate: string | null; endDate: string | null }[]>('/admin/academic-years')).data })

  const [tab, setTab] = useState<'students' | 'classes' | 'years'>('students')
  const [importing, setImporting] = useState(false)
  const [importHistory, setImportHistory] = useState(false)
  const [importBusy, setImportBusy] = useState(false)
  const [creating, setCreating] = useState<'class' | 'student' | null>(null)
  const [name, setName] = useState('')
  const [schoolYear, setSchoolYear] = useState('')
  const [studentName, setStudentName] = useState('')
  const [birth, setBirth] = useState('')
  const [gender, setGender] = useState('')
  const [studentCode, setStudentCode] = useState('')
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh' }).format(new Date())
  const defaultSchoolYear = preferredSchoolYear(years.data ?? [], today)
  const [startDate, setStartDate] = useState(today)
  const [selectedStudentName, setSelectedStudentName] = useState('')
  const [classId, setClassId] = useState('')
  const [selectedStudentId, setSelectedStudentId] = useState('')
  const [parentPhone, setParentPhone] = useState('')
  const [parentName, setParentName] = useState('')
  const [credentialPhone, setCredentialPhone] = useState('')
  const [temporaryPassword, setTemporaryPassword] = useState('')
  const [sendRegistrationNotification, setSendRegistrationNotification] = useState(false)
  const [notificationResult, setNotificationResult] = useState<NotificationResult | null>(null)
  const addClass = useMutation({ mutationFn: () => api.post('/classes', { name, schoolYear }),
    onSuccess: async () => { setCreating(null); setName(''); toast.success('Đã tạo lớp.'); await Promise.all([queryClient.invalidateQueries({ queryKey: ['classes'] }), queryClient.invalidateQueries({ queryKey: ['scope-options'] }), queryClient.invalidateQueries({ queryKey: ['admin-academic-years'] })]) },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })
  const addStudent = useMutation({ mutationFn: () => api.post<Student>('/students', { fullName: studentName, classId, studentCode: studentCode || null, startDate, dateOfBirth: birth || null, gender: gender || null }),
    onSuccess: async () => { setCreating(null); setStudentName(''); setStudentCode(''); toast.success('Đã thêm trẻ và ghi danh vào lớp. Có thể liên kết phụ huynh sau khi có SĐT.'); await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['students'] }), queryClient.invalidateQueries({ queryKey: ['classes'] }),
      queryClient.invalidateQueries({ queryKey: ['scope-options'] })]) },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })
  const linkParent = useMutation({ mutationFn: async () => (await api.post<LinkResult>(`/admin/students/${selectedStudentId}/parents`,
    { phoneNumber: parentPhone, fullName: parentName, sendRegistrationNotification })).data,
    onSuccess: async result => {
      setTemporaryPassword(result.temporaryPassword ?? ''); setCredentialPhone(result.phoneNumber ?? result.email ?? '')
      setNotificationResult(result.notification)
      setParentPhone(''); setParentName('')
      toast.success(result.created ? 'Đã tạo tài khoản phụ huynh và liên kết trẻ.' : 'Đã liên kết trẻ với tài khoản phụ huynh hiện có.', { toasterId: 'edit-modal' })
      await Promise.all([queryClient.invalidateQueries({ queryKey: ['students'] }),
        queryClient.invalidateQueries({ queryKey: ['admin-users'] }), queryClient.invalidateQueries({ queryKey: ['scope-options'] })])
    },
    onError: error => toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) })

  function openCreate() {
    if (isAdmin && tab === 'classes') {
      if (!prepareClassCreation(years.isPending, years.isError, defaultSchoolYear, () => { void years.refetch() }, () => setTab('years'))) return
      setSchoolYear(defaultSchoolYear)
    }
    setCreating(isAdmin && tab === 'classes' ? 'class' : 'student')
    setName(''); setStudentName(''); setStudentCode(''); setBirth(''); setGender(''); setStartDate(today)
  }
  function submitClass(event: FormEvent) { event.preventDefault(); addClass.mutate() }
  function submitStudent(event: FormEvent) { event.preventDefault(); addStudent.mutate() }
  function submitLink(event: FormEvent) { event.preventDefault(); if (linkParent.isPending) { return }; setTemporaryPassword(''); setNotificationResult(null); linkParent.mutate() }
  function openParent(student: Student | { id: string; fullName: string }) {
    setSelectedStudentId(student.id); setSelectedStudentName(student.fullName); setParentPhone(''); setParentName(''); setTemporaryPassword(''); setNotificationResult(null); setSendRegistrationNotification(false)
  }

  return <>
    <div className="eyebrow">DỮ LIỆU NỀN</div><h1>Lớp và trẻ</h1>
    <p className="lead">Thêm trẻ vào lớp ngay cả khi chưa có SĐT phụ huynh. Liên kết phụ huynh sau khi có thông tin; một trẻ có thể có nhiều người giám hộ.</p>
    {isAdmin && <div className="list-tabs" aria-label="Danh mục quản lý">
      <button type="button" aria-pressed={tab === 'students'} onClick={() => setTab('students')}>Trẻ</button>
      <button type="button" aria-pressed={tab === 'classes'} onClick={() => setTab('classes')}>Lớp</button>
      <button type="button" aria-pressed={tab === 'years'} onClick={() => setTab('years')}>Năm học</button>
    </div>}
    {importing && isAdmin && <Modal title="Nhập trẻ từ Excel" busy={importBusy} onClose={() => setImporting(false)}><StudentImportForm initialClassId={classId} onDone={() => setImporting(false)} onBusy={setImportBusy} /></Modal>}
    {importHistory && isAdmin && <Modal wide title="Lịch sử nhập trẻ" onClose={() => setImportHistory(false)}><StudentImportHistory /></Modal>}
    {isAdmin && tab === 'years' ? <AcademicYears /> : <StudentDirectory onImportHistory={() => setImportHistory(true)} onImport={() => setImporting(true)} isAdmin={isAdmin} view={isAdmin ? tab as 'classes' | 'students' : 'students'} onCreate={openCreate} onViewStudents={id => { setClassId(id); setTab('students') }} initialClassId={classId} onLink={openParent}
      createDisabled={isAdmin && tab === 'classes' && (years.isPending || years.isError || !defaultSchoolYear)}
      createMessage={isAdmin && tab === 'classes' ? classCreationMessage(years.isPending, years.isError, defaultSchoolYear) : undefined}
      onRetryCreateSetup={years.isError ? () => { void years.refetch() } : undefined} />}
    {creating === 'class' && <Modal title="Tạo lớp" busy={addClass.isPending} onClose={() => setCreating(null)}><form className="workflow-form" onSubmit={submitClass}>
        <label className="field">Tên lớp<input required maxLength={100} value={name} onChange={e => setName(e.target.value)} /></label>
        <SchoolYearPicker configuredOnly excludeEnded value={schoolYear} onChange={setSchoolYear} />
        <button type="submit" className="button primary" disabled={addClass.isPending}>Lưu lớp</button>
      </form></Modal>}
    {creating === 'student' && <Modal title="Thêm trẻ" busy={addStudent.isPending} onClose={() => setCreating(null)}><form className="workflow-form" onSubmit={submitStudent}>
        <p className="form-help">Chưa cần SĐT hoặc tài khoản phụ huynh. Trẻ vẫn được ghi danh vào lớp; bạn có thể dùng “Liên kết phụ huynh” khi đã có thông tin.</p>
        <ClassPicker assignedOnly={!isAdmin} required value={classId} onChange={setClassId} />
        <label className="field">Họ tên trẻ<input required maxLength={150} value={studentName} onChange={e => setStudentName(e.target.value)} /></label>
        <StudentProfileFields birth={birth} gender={gender} onBirth={setBirth} onGender={setGender} />
        <label className="field">Mã trẻ (bỏ trống để tự tạo)<input maxLength={40} value={studentCode} onChange={e => setStudentCode(e.target.value)} placeholder="HS-2026-0012" /></label>
        <label className="field">Ngày bắt đầu học<DateInput required min={today} value={startDate} onChange={setStartDate} /></label>
        <button type="submit" className="button primary" disabled={addStudent.isPending}>Lưu trẻ</button>
      </form></Modal>}
    {selectedStudentId && <Modal title={`Liên kết phụ huynh cho ${selectedStudentName || 'trẻ vừa tạo'}`} busy={linkParent.isPending} onClose={() => { setSelectedStudentId(''); setParentPhone(''); setParentName(''); setTemporaryPassword('') }}>
      <form className="workflow-form" onSubmit={submitLink}><p className="form-help">Nhập SĐT đã có tài khoản để liên kết ngay. Nếu SĐT chưa tồn tại, nhập thêm họ tên để tạo tài khoản phụ huynh mới; mật khẩu tạm chỉ hiển thị một lần.</p>
        <div className="workflow-fields"><label className="field">SĐT phụ huynh<input required type="tel" maxLength={30} value={parentPhone} onChange={e => setParentPhone(e.target.value)} /></label>
          <label className="field">Họ tên nếu tạo mới<input maxLength={120} value={parentName} onChange={e => setParentName(e.target.value)} /></label>
          <label className="switch-line"><input type="checkbox" disabled={!notifications.data?.enabled} checked={sendRegistrationNotification} onChange={e => setSendRegistrationNotification(e.target.checked)} /> Gửi hướng dẫn đăng nhập qua WhatsApp</label>
          <button type="submit" className="button primary" disabled={linkParent.isPending}>Liên kết</button></div></form>

      {notificationResult && <output className={notificationResult.status === 'ACCEPTED' ? 'form-help' : 'error'} aria-live="polite">{notificationMessage(notificationResult)}</output>}
      {temporaryPassword && <div className="credential-once"><strong>Đăng nhập: {credentialPhone} · Mật khẩu tạm:</strong> <code>{temporaryPassword}</code><button type="button" onClick={() => setTemporaryPassword('')}>Đã lưu, ẩn mật khẩu</button><small>Chỉ hiển thị một lần. Chuyển riêng cho phụ huynh qua kênh an toàn.</small></div>}
    </Modal>}
  </>
}
