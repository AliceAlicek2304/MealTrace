import { ClaySelect } from '../../components/ClaySelect'
import { FilterPanel } from '../../components/FilterPanel'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { useDebouncedValue } from '../../lib/useDebouncedValue'
import { SearchFeedback } from '../../components/SearchFeedback'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { KeyRound, Pencil, Plus, Users } from 'lucide-react'
import { DetailValues } from '../../components/DetailValues'
import { RecordActions } from '../../components/RecordActions'
import { api, apiErrorMessage } from '../../lib/api'
import { schoolDate } from '../../lib/schoolTime'
import { createUser, getScopeOptions, listUsers, resetUserPassword, updateUser, type UserPage } from './authApi'
import { roles, type Role, type UserDraft, type SchoolUser } from './model'
import { UserForm } from './UserForm'
import { Modal } from '../../components/Modal'
import { ClassPicker } from '../../components/ClassPicker'
import { toast } from 'sonner'
import { QueryState } from '../../components/QueryState'

const roleName = (id: Role) => roles.find(role => role.id === id)?.label ?? id

export function AccountsPage() {
  const [detailPending, setDetailPending] = useState(false)
  async function openDetail(id: string) {
    if (detailPending) return
    setDetailPending(true)
    try { setDetail((await api.get(`/admin/users/${encodeURIComponent(id)}`)).data) }
    catch (error) { toast.error(apiErrorMessage(error)) }
    finally { setDetailPending(false) }
  }
  const [detail, setDetail] = useState<unknown>(null)
  const queryClient = useQueryClient()
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const searchTerm = useDebouncedValue(search.trim())
  const searchWaiting = search.trim() !== searchTerm
  const [roleFilter, setRoleFilter] = useState<Role | 'ALL'>('ALL')
  const [classFilter, setClassFilter] = useState('')
  const [current, setCurrent] = useState<SchoolUser | null>(null)
  const [editSaving, setEditSaving] = useState(false)
  const [formOpen, setFormOpen] = useState(false)
  const [resetTarget, setResetTarget] = useState<SchoolUser | null>(null)
  const [resetReason, setResetReason] = useState('')
  const [resetPending, setResetPending] = useState(false)
  const [credentialLabel, setCredentialLabel] = useState('')
  const [temporaryPassword, setTemporaryPassword] = useState('')
  const userQuery = useQuery({ queryKey: ['admin-users', page, classFilter, searchTerm, roleFilter], enabled: !searchWaiting, queryFn: () => listUsers(page, classFilter, searchTerm, roleFilter) })
  useEffect(() => {
    if (userQuery.data) setPage(previous => Math.min(previous, Math.max(1, Math.ceil(userQuery.data.total / 25))))
  }, [userQuery.data])
  const selectedClassIds = (userQuery.data?.items ?? []).flatMap(user => user.classIds).join(',')
  const selectedStudentIds = (userQuery.data?.items ?? []).flatMap(user => user.studentIds).join(',')
  const scopeQuery = useQuery({ queryKey: ['scope-options', selectedClassIds, selectedStudentIds], queryFn: () => getScopeOptions({ selectedClassIds, selectedStudentIds }) })
  const users = userQuery.data?.items ?? []
  const scopes = scopeQuery.data ?? { classes: [], students: [] }


  async function save(draft: UserDraft) {
    const cleaned = {
      ...draft,
      classIds: draft.roles.includes('TEACHER') ? draft.classIds : [],
      studentIds: draft.roles.includes('PARENT') ? draft.studentIds : [],
    }
    try {
      if (current) {
        const previousUsers = queryClient.getQueriesData<UserPage>({ queryKey: ['admin-users'] })
        queryClient.setQueriesData<UserPage>({ queryKey: ['admin-users'] }, old => old ? {
          ...old,
          items: old.items.map(item => item.id === current.id ? {
            ...item,
            fullName: cleaned.fullName,
            phoneNumber: cleaned.phoneNumber,
            email: cleaned.email,
            roles: cleaned.roles,
            status: cleaned.status,
            classIds: cleaned.classIds,
            studentIds: cleaned.studentIds,
            inspectorAccessUntil: cleaned.inspectorAccessUntil,
          } : item),
        } : old)
        try {
          await updateUser(current.id, cleaned)
          setTemporaryPassword('')
          toast.success('Đã cập nhật tài khoản.')
        } catch (error) {
          for (const [key, data] of previousUsers) queryClient.setQueryData(key, data)
          throw new Error(apiErrorMessage(error))
        } finally {
          void queryClient.invalidateQueries({ queryKey: ['admin-users'] })
        }
        setFormOpen(false)
        setCurrent(null)
        return
      }
      const result = await createUser(cleaned)
      setTemporaryPassword(result.temporaryPassword)
      setCredentialLabel(`${result.user.fullName} · ${result.user.phoneNumber || result.user.email}`)
      toast.success(`Đã tạo ${result.user.phoneNumber || result.user.email}. Mật khẩu tạm hiển thị bên dưới.`)
      setPage(1)
      await queryClient.invalidateQueries({ queryKey: ['admin-users'] })
      setFormOpen(false)
      setCurrent(null)
    } catch (error) { throw new Error(apiErrorMessage(error)) }
  }

  async function confirmReset() {
    if (!resetTarget || resetPending || !resetReason.trim()) return
    setResetPending(true)
    setTemporaryPassword('')
    try {
      const result = await resetUserPassword(resetTarget.id, resetReason.trim())
      setCredentialLabel(`${result.fullName} · ${result.phoneNumber || result.email || ''}`)
      setTemporaryPassword(result.temporaryPassword)
      setResetTarget(null); setResetReason('')
      toast.success(result.isActive ? 'Đã đặt lại mật khẩu và thu hồi phiên cũ.' : 'Đã đặt lại mật khẩu. Tài khoản vẫn đang tạm khóa.')
    } catch (error) { toast.error(apiErrorMessage(error), { toasterId: 'edit-modal' }) }
    finally { setResetPending(false) }
  }

  const total = userQuery.data?.total ?? 0
  return <><div className="page-head"><div><div className="eyebrow">QUẢN LÝ TRUY CẬP</div><h1>Quản lý tài khoản</h1><p className="lead">Gán nhiều vai trò và giới hạn dữ liệu theo lớp, học sinh hoặc quyền thanh tra có thời hạn.</p></div><button type="button" className="button primary" onClick={() => { setResetTarget(null); setCurrent(null); setFormOpen(true); setTemporaryPassword('') }}><Plus size={17} /> Thêm tài khoản</button></div>
    {temporaryPassword && <Modal title="Thông tin đăng nhập" description={credentialLabel} onClose={() => setTemporaryPassword('')}><div className="credential-once"><strong>{credentialLabel} · Mật khẩu tạm:</strong> <code>{temporaryPassword}</code><button type="button" onClick={() => setTemporaryPassword('')}>Đã lưu, ẩn mật khẩu</button><small>Hãy chuyển riêng cho người dùng qua kênh an toàn. Tải lại trang sẽ không xem lại được.</small></div></Modal>}
    {resetTarget && <Modal title={`Đặt lại mật khẩu: ${resetTarget.fullName}`} description={resetTarget.phoneNumber || resetTarget.email} busy={resetPending} onClose={() => { setResetTarget(null); setResetReason('') }}>
      <form className="workflow-form" onSubmit={event => { event.preventDefault(); void confirmReset() }}>
        <p className="password-reset-note">Mật khẩu cũ và các phiên đăng nhập cũ sẽ mất hiệu lực. Nhà trường đối chiếu hồ sơ người dùng trước khi cấp lại.</p>
        <label className="field">Lý do<input required maxLength={500} value={resetReason} disabled={resetPending} onChange={event => setResetReason(event.target.value)} placeholder="Phụ huynh quên mật khẩu, đã đối chiếu hồ sơ" /></label>
        <div className="form-actions"><button type="button" className="button secondary" disabled={resetPending} onClick={() => { setResetTarget(null); setResetReason('') }}>Hủy</button><button type="submit" className="button primary" data-compact-label={resetPending ? "Đang cấp…" : "Cấp mật khẩu"} aria-label={resetPending ? "Đang đặt lại…" : "Cấp mật khẩu tạm mới"} disabled={resetPending || !resetReason.trim()}>{resetPending ? 'Đang đặt lại…' : 'Cấp mật khẩu tạm mới'}</button></div>
      </form></Modal>}
    {formOpen && <Modal title={current ? `Chỉnh sửa ${current.fullName}` : 'Thêm tài khoản mới'} description="Vai trò và phạm vi được kiểm tra trước khi lưu." wide busy={editSaving} onClose={() => { setFormOpen(false); setCurrent(null) }}>
      <QueryState loading={scopeQuery.isPending} error={scopeQuery.isError} loadingMessage="Đang tải lớp và học sinh…" errorMessage="Không tải được danh mục phạm vi." onRetry={() => void scopeQuery.refetch()}><UserForm key={current?.id ?? 'new'} current={current} users={users} onSave={save} onSavingChange={setEditSaving} onCancel={() => { setFormOpen(false); setCurrent(null) }} /></QueryState>
    </Modal>}
    <section className="panel"><div className="panel-head"><div><h2>Danh sách tài khoản</h2><p>{total} tài khoản · trang {page}</p></div><Users size={20} /></div><FilterPanel activeCount={[searchTerm, classFilter, roleFilter !== 'ALL'].filter(Boolean).length}><div className="list-toolbar"><label className="field"><span>Tìm tài khoản</span><input aria-label="Tìm tài khoản" placeholder="Tên, email hoặc số điện thoại" value={search} onChange={event => { setSearch(event.target.value); setPage(1) }} /></label><label className="field"><span>Vai trò</span><ClaySelect ariaLabel="Lọc theo vai trò" value={roleFilter} options={[{ value: 'ALL', label: 'Tất cả vai trò' }, ...roles.map(role => ({ value: role.id, label: role.label }))]} onChange={value => { setRoleFilter(value as Role | 'ALL'); setPage(1) }} /></label><ClassPicker compact value={classFilter} label="Lớp giáo viên phụ trách" onChange={id => { setClassFilter(id); setPage(1) }} /></div></FilterPanel>
      <SearchFeedback waiting={searchWaiting} fetching={userQuery.isFetching} />
    <QueryState loading={userQuery.isPending} error={userQuery.isError} loadingMessage="Đang tải tài khoản…" errorMessage={apiErrorMessage(userQuery.error)} onRetry={() => void userQuery.refetch()}><div className="table-wrap"><ResponsiveTable><thead><tr><th scope="col">Tài khoản</th><th scope="col">Vai trò</th><th scope="col">Phạm vi</th><th scope="col">Trạng thái</th><th scope="col">Thao tác</th></tr></thead><tbody>{users.map(user => <tr key={user.id}><td><button type="button" className="parent-summary" disabled={detailPending} onClick={() => { void openDetail(user.id) }}>{user.fullName}</button><small>{[user.phoneNumber, user.email].filter(Boolean).join(' · ')}</small></td><td><div className="chips">{user.roles.map(role => <span key={role}>{roleName(role)}</span>)}{user.inspectorAccessUntil && <span className="inspector-chip">Thanh tra đến {schoolDate(user.inspectorAccessUntil)}</span>}</div></td><td className="scope-cell">{user.roles.includes('TEACHER') && <span>Lớp: {user.classIds.map(id => (scopes.selectedClasses ?? scopes.classes).find(item => item.id === id)?.name ?? id).join(', ') || 'Chưa gán'}</span>}{user.roles.includes('PARENT') && <span>Con: {user.studentIds.map(id => (scopes.selectedStudents ?? scopes.students).find(item => item.id === id)?.name ?? id).join(', ') || 'Chưa liên kết'}</span>}{!user.roles.includes('TEACHER') && !user.roles.includes('PARENT') && <span>{user.inspectorAccessUntil && !user.roles.length ? 'Chỉ đọc có hạn' : 'Phạm vi trường'}</span>}</td><td><span className={user.status === 'ACTIVE' ? 'status active' : 'status suspended'}>{user.status === 'ACTIVE' ? 'Hoạt động' : 'Tạm khóa'}</span></td><td><RecordActions label={user.fullName}>{close => <><button type="button" className="icon-button" title={`Sửa ${user.fullName}`} aria-label={`Sửa ${user.fullName}`} onClick={() => { close(); setResetTarget(null); setCurrent(user); setFormOpen(true); setTemporaryPassword('') }}><Pencil size={16} /><span>Sửa</span></button><button type="button" className="icon-button" disabled={resetPending} title={`Đặt lại mật khẩu ${user.fullName}`} aria-label={`Đặt lại mật khẩu ${user.fullName}`} onClick={() => { close(); setResetTarget(user); setResetReason(''); setFormOpen(false); setCurrent(null); setTemporaryPassword('') }}><KeyRound size={16} /><span>Đặt lại mật khẩu</span></button></>}</RecordActions></td></tr>)}</tbody></ResponsiveTable>{!users.length && <div className="empty compact">{searchTerm || roleFilter !== 'ALL' || classFilter ? 'Không có tài khoản phù hợp bộ lọc.' : 'Chưa có tài khoản.'}</div>}</div></QueryState>
      <div className="pagination"><button type="button" disabled={searchWaiting || userQuery.isFetching || page <= 1} onClick={() => setPage(value => value - 1)}>Trang trước</button><span>{page} / {Math.max(1, Math.ceil(total / 25))}</span><button type="button" disabled={searchWaiting || userQuery.isFetching || page * 25 >= total} onClick={() => setPage(value => value + 1)}>Trang sau</button></div></section>
  {detail !== null && <Modal title="Chi tiết tài khoản" onClose={() => setDetail(null)}><DetailValues value={detail} /></Modal>}</>
}
