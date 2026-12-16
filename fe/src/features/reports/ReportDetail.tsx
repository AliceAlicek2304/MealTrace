import { useRef, useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { FileDown, FileSpreadsheet, Link2, Loader2, Search } from 'lucide-react'
import { toast } from 'sonner'
import { QueryState } from '../../components/QueryState'
import { DateTimeInput } from '../../components/DateTimeInput'
import { Modal } from '../../components/Modal'
import { schoolDate, schoolDateTime, schoolToday } from '../../lib/schoolTime'
import { listUsers } from '../access/authApi'
import { className, type ClassNames, MealProjection, ReportComparison, ReportData, stateName } from './ReportData'
import { monthlyReportApi as reports, reportError, reportErrorStatus, validReportId, type ApprovedReport, type ReportDraft, type ReportPayload, type ReportScope, type ScopeGrant } from './monthlyReportApi'

type DetailProps = Readonly<{
  id: string; isAdmin: boolean; names: ClassNames; initialArtifact: string
  onBack: () => void; onArtifact: (id: string) => void
}>
type Review = 'reject' | 'approve' | 'revise'
const reviewNames: Record<Review, string> = { approve: 'Phê duyệt', reject: 'Từ chối', revise: 'Tạo bản mới' }
function compareIngredientIds(left: string, right: string) {
  if (left < right) return -1
  if (left > right) return 1
  return 0
}

export function ReportDetail({ id, isAdmin, names, initialArtifact, onBack, onArtifact }: DetailProps) {
  const current = useQuery({ queryKey: ['monthly-reports', 'draft', id], queryFn: ({ signal }) => reports.draft(id, signal), enabled: isAdmin })
  const [version, setVersion] = useState<number | null>(null)
  const [versionInput, setVersionInput] = useState('')
  const previous = useQuery({
    queryKey: ['monthly-reports', 'version', id, version],
    queryFn: ({ signal }) => reports.version(id, version!, signal), enabled: isAdmin && version !== null,
  })
  const draft = current.data
  const showApproved = !isAdmin || draft?.state === 'APPROVED'
  return <div className="report-stack">
    <div><button type="button" className="button secondary" onClick={onBack}>{isAdmin ? 'Về danh sách' : 'Mở báo cáo khác'}</button></div>
    {isAdmin && <QueryState loading={current.isPending} error={current.isError} loadingMessage="Đang tải báo cáo…"
      errorMessage={reportError(current.error)} onRetry={() => void current.refetch()}>
      {draft && draft.state !== 'APPROVED' && <div className="panel report-card report-stack">
        <h2>{stateName(draft.state)} · Phiên bản {draft.version}</h2>
        <ReportData payload={draft.payload} names={names} />
        <ReviewActions draft={draft} reload={current.refetch} />
      </div>}
    </QueryState>}
    {showApproved && <FrozenViews id={id} isAdmin={isAdmin} names={names} artifact={initialArtifact} onArtifact={onArtifact} />}
    <details className="report-line">
      <summary>Thông tin báo cáo</summary>
      <div className="report-stack">
        <p className="report-id">Mã báo cáo {id}</p>
        {draft && draft.version > 1 && <form className="report-actions" onSubmit={event => {
          event.preventDefault()
          const value = Number(versionInput)
          if (Number.isInteger(value) && value > 0 && value < draft.version) setVersion(value)
        }}>
          <label className="field"><span>Phiên bản trước</span><input type="number" min={1} max={draft.version - 1} required value={versionInput} onChange={event => setVersionInput(event.target.value)} /></label>
          <button type="submit" className="button secondary">Xem phiên bản</button>
        </form>}
      </div>
    </details>
    {version !== null && <Modal title={`Phiên bản ${version}`} onClose={() => setVersion(null)} wide>
      <QueryState loading={previous.isPending} error={previous.isError} loadingMessage="Đang tải phiên bản…" errorMessage={reportError(previous.error)} onRetry={() => void previous.refetch()}>
        {previous.data && <ReportData payload={previous.data.payload} names={names} />}
      </QueryState>
    </Modal>}
  </div>
}

function ReviewActions({ draft, reload }: Readonly<{ draft: ReportDraft; reload: () => Promise<unknown> }>) {
  const cache = useQueryClient()
  const [action, setAction] = useState<Review | null>(null)
  const [reason, setReason] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const lock = useRef(false)
  const canConfirm = action === 'revise' || draft.state === 'DRAFT'
  async function confirm(event: FormEvent) {
    event.preventDefault()
    if (!action || !canConfirm || lock.current) return
    if (action !== 'revise' && !reason.trim()) { setError('Nhập lý do để tiếp tục.'); return }
    lock.current = true
    setBusy(true); setError('')
    const guard = { expectedVersion: draft.version, inputsHash: draft.inputsHash }
    try {
      if (action === 'revise') await reports.revise(draft.id, guard)
      else await reports[action](draft.id, { ...guard, reason: reason.trim() })
      setAction(null)
      toast.success(action === 'revise' ? 'Đã tạo phiên bản mới.' : `Đã ${reviewNames[action].toLowerCase()} báo cáo.`)
      await reload()
      void cache.invalidateQueries({ queryKey: ['monthly-reports', 'list'] })
    } catch (error_) {
      toast.error(reportError(error_), { toasterId: 'edit-modal' })
      if (reportErrorStatus(error_) === 409) { await reload(); void cache.invalidateQueries({ queryKey: ['monthly-reports', 'list'] }) }
    } finally { setBusy(false); lock.current = false }
  }
  const options: Review[] = draft.state === 'REJECTED' ? ['revise'] : ['revise', 'reject', 'approve']
  return <>
    <div className={`report-actions${options.length > 1 ? ' report-actions-review' : ''}`}>{options.map(option =>
      <button key={option} type="button"
        className={`button ${option === 'approve' ? 'primary' : 'secondary'}`} onClick={() => { setAction(option); setReason(''); setError('') }}>
        {reviewNames[option]}
      </button>)}</div>
    {action && <Modal title={reviewNames[action]} onClose={() => setAction(null)} busy={busy}>
      <form className="report-stack" onSubmit={event => void confirm(event)}>
        <p>Thao tác trên phiên bản {draft.version}.</p>
        {action !== 'revise' && <label className="field">Lý do<textarea required disabled={busy} maxLength={2000} value={reason} onChange={event => setReason(event.target.value)} /></label>}
        {error && <p role="alert" className="error">{error}</p>}
        <div><button type="submit" className="button primary" disabled={busy || !canConfirm}>{reviewNames[action]}</button></div>
      </form>
    </Modal>}
  </>
}

function FrozenViews({ id, isAdmin, artifact, names, onArtifact }: Readonly<{
  id: string; isAdmin: boolean; artifact: string; names: ClassNames; onArtifact: (id: string) => void
}>) {
  const [artifactInput, setArtifactInput] = useState('')
  const [artifactError, setArtifactError] = useState('')
  const full = useQuery({ queryKey: ['monthly-reports', 'approved-admin', id], queryFn: ({ signal }) => reports.approved(id, signal), enabled: isAdmin })
  const redacted = useQuery({ queryKey: ['monthly-reports', 'approved-scoped', id], queryFn: ({ signal }) => reports.frozen(id, '', signal), enabled: !isAdmin })
  const recalculated = useQuery({
    queryKey: ['monthly-reports', 'recomputed', id, artifact], queryFn: ({ signal }) => reports.frozen(id, artifact, signal), enabled: !!artifact,
  })
  const source = isAdmin ? full : redacted
  const frozen = isAdmin ? full.data?.document.payload : redacted.data?.payload
  const approvedAt = isAdmin ? full.data?.document.approvedAt : redacted.data?.at
  const approvedReason = isAdmin ? full.data?.document.reason : redacted.data?.reason
  return <QueryState loading={source.isPending} error={source.isError} loadingMessage="Đang tải bản đã duyệt…"
    errorMessage={reportError(source.error)} onRetry={() => void source.refetch()}>
    {frozen && <>
      <div className="panel report-card report-stack">
        <div className="report-toolbar"><h2>Bản đã duyệt</h2>{full.data && <span className="status active">Phiên bản {full.data.document.version}</span>}</div>
        <ReportData payload={frozen} names={names} />
        <FrozenActions id={id} artifact="" names={names} />
        {(approvedAt || approvedReason) && <details className="report-line">
          <summary>Thông tin phê duyệt</summary>
          <div className="report-stack">
            {approvedAt && <p>Ngày duyệt · {schoolDateTime(approvedAt)}</p>}
            {approvedReason && <p>{approvedReason}</p>}
          </div>
        </details>}
        {isAdmin && full.data && <><RecomputeForm id={id} approved={full.data} latestMealDate={latestReportMealDate(frozen)} onRecomputed={onArtifact} reload={full.refetch} />
          <InspectorScopes id={id} scope={frozen.projection.scope} names={names} /></>}
      </div>
      <div className="panel report-card report-stack">
        <h2>Bản tính lại</h2>
        <details className="report-line">
          <summary>Mở bản tính lại theo mã</summary>
          <form className="report-actions" onSubmit={event => {
            event.preventDefault()
            const key = artifactInput.trim()
            if (!validReportId(key)) { setArtifactError('Nhập mã bản tính lại hợp lệ.'); return }
            setArtifactError(''); onArtifact(key)
          }}>
            <label className="field">Mã bản tính lại<input required value={artifactInput} onChange={event => setArtifactInput(event.target.value)} /></label>
            <button type="submit" className="button secondary">Mở bản tính lại</button>
          </form>
          {artifactError && <p role="alert" className="error">{artifactError}</p>}
        </details>
        {artifact && <QueryState loading={recalculated.isPending} error={recalculated.isError} loadingMessage="Đang tải bản tính lại…"
          errorMessage={reportError(recalculated.error, 'Không tìm thấy bản tính lại của báo cáo này.')} onRetry={() => void recalculated.refetch()}>
          {recalculated.data && <>
            <details className="report-line">
              <summary>Thông tin bản tính lại</summary>
              <div className="report-stack">
                <p className="report-id">Mã bản tính lại {artifact}</p>
                {recalculated.data.validAt && <p>Hiệu lực tại · {schoolDateTime(recalculated.data.validAt)}</p>}
                {recalculated.data.knownAt && <p>Dữ liệu biết đến · {schoolDateTime(recalculated.data.knownAt)}</p>}
              </div>
            </details>
            {recalculated.data.referenceStatus === 'UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE' && <p>Phạm vi báo cáo chưa có nhóm tuổi để đối chiếu chuẩn dinh dưỡng.</p>}
            <ReportData payload={recalculated.data.payload} names={names} />
            {recalculated.data.comparison && <ReportComparison comparison={recalculated.data.comparison} />}
            <FrozenActions id={id} artifact={artifact} names={names} />
          </>}
        </QueryState>}
      </div>
    </>}
  </QueryState>
}

function FrozenActions({ id, artifact, names }: Readonly<{ id: string; artifact: string; names: ClassNames }>) {
  const [traceOpen, setTraceOpen] = useState(false)
  const [download, setDownload] = useState<'' | 'csv' | 'pdf'>('')
  const trace = useQuery({
    queryKey: ['monthly-reports', 'trace', id, artifact], queryFn: ({ signal }) => reports.trace(id, artifact, signal),
    enabled: traceOpen,
  })
  const ingredientIds = trace.data ? [...new Set(trace.data.meals.flatMap(meal =>
    meal.serving?.dishes.flatMap(dish => dish.ingredientUses.map(use => use.ingredientId)) ?? []
  ))].sort(compareIngredientIds) : []
  const ingredientNames = useQuery({
    queryKey: ['monthly-reports', 'ingredient-names', ingredientIds],
    queryFn: ({ signal }) => reports.ingredientNames(ingredientIds, signal),
    enabled: traceOpen && trace.isSuccess && ingredientIds.length > 0,
    staleTime: 5 * 60 * 1000,
  })
  async function exportFile(format: 'csv' | 'pdf') {
    if (download) return
    setDownload(format)
    try {
      await reports.download(id, format, artifact)
      toast.success(format === 'pdf' ? 'Đã tải xuống báo cáo PDF.' : 'Đã tải xuống báo cáo CSV.')
    }
    catch (error_) { toast.error(reportError(error_, 'Chưa có bản xuất tương ứng với báo cáo này.')) }
    finally { setDownload('') }
  }
  async function copyLink() {
    const params = new URLSearchParams({ reportId: id })
    if (artifact) params.set('artifactId', artifact)
    const url = new URL(window.location.href)
    url.hash = `/reports?${params}`
    try { await navigator.clipboard.writeText(url.href); toast.success('Đã sao chép liên kết báo cáo.') }
    catch { toast.error('Không sao chép được liên kết. Bạn có thể sao chép mã trong Thông tin báo cáo.') }
  }
  return <>
    <div className="report-actions report-actions-export">
      <button type="button" className="button secondary" onClick={() => setTraceOpen(true)}>
        <Search size={16} aria-hidden="true" />
        <span>Truy nguồn</span>
      </button>
      <button type="button" className="button secondary" disabled={!!download} aria-busy={download === 'csv'} onClick={() => void exportFile('csv')}>
        {download === 'csv' ? <Loader2 size={16} className="report-spin" aria-hidden="true" /> : <FileSpreadsheet size={16} aria-hidden="true" />}
        <span>{download === 'csv' ? 'Đang xuất CSV…' : 'Xuất CSV'}</span>
      </button>
      <button type="button" className="button secondary" disabled={!!download} aria-busy={download === 'pdf'} onClick={() => void exportFile('pdf')}>
        {download === 'pdf' ? <Loader2 size={16} className="report-spin" aria-hidden="true" /> : <FileDown size={16} aria-hidden="true" />}
        <span>{download === 'pdf' ? 'Đang xuất PDF…' : 'Xuất PDF'}</span>
      </button>
      <button type="button" className="button secondary" onClick={() => void copyLink()}>
        <Link2 size={16} aria-hidden="true" />
        <span>Sao chép liên kết</span>
      </button>
    </div>
    {traceOpen && <Modal title={artifact ? 'Truy nguồn · Bản tính lại' : 'Truy nguồn · Bản đã duyệt'} onClose={() => setTraceOpen(false)} wide>
      <QueryState loading={trace.isPending} error={trace.isError} loadingMessage="Đang tải thông tin nguồn…" errorMessage={reportError(trace.error)} onRetry={() => void trace.refetch()}>
        {trace.data && <>
          {ingredientNames.isError && <output aria-live="polite" className="error">Không tải được tên nguyên liệu; mã đầy đủ vẫn có trong mục đối chiếu.</output>}
          <MealProjection projection={trace.data} names={names} trace ingredientNames={ingredientNames.data}
            ingredientNamesLoading={ingredientNames.isPending && ingredientIds.length > 0} />
        </>}
      </QueryState>
    </Modal>}
  </>
}

function RecomputeForm({ id, approved, latestMealDate, onRecomputed, reload }: Readonly<{
  id: string; approved: ApprovedReport; latestMealDate: string | null; onRecomputed: (id: string) => void; reload: () => Promise<unknown>
}>) {
  const [open, setOpen] = useState(false)
  const [valid, setValid] = useState('')
  const [known, setKnown] = useState('')
  const [validInputIsValid, setValidInputIsValid] = useState(true)
  const [knownInputIsValid, setKnownInputIsValid] = useState(true)
  const [reason, setReason] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const lock = useRef(false)
  function currentSchoolDateTime() {
    return new Date(Date.now() + 7 * 60 * 60 * 1000).toISOString().slice(0, 16)
  }
  function suggestedValidAt() {
    return latestMealDate ? `${latestMealDate}T23:59` : currentSchoolDateTime()
  }
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (lock.current) return
    if (!validInputIsValid || !knownInputIsValid || !valid || !known) {
      setError('Nhập đủ ngày và giờ theo định dạng dd/mm/yyyy HH:mm. Ví dụ: 30/11/2026 23:59.')
      return
    }
    const validAt = `${valid}+07:00`
    const knownAt = `${known}+07:00`
    const effective = Date.parse(validAt)
    const recorded = Date.parse(knownAt)
    if (!Number.isFinite(effective) || !Number.isFinite(recorded) || effective > recorded || recorded > Date.now() || !reason.trim()) {
      setError('Chọn thời điểm hiệu lực không sau thời điểm biết dữ liệu, không vượt giờ hiện tại, và nhập lý do.'); return
    }
    if (latestMealDate && valid.slice(0, 10) < latestMealDate) {
      setError(`Thời điểm hiệu lực phải từ ngày bữa ăn cuối trong báo cáo (${schoolDate(latestMealDate)}) trở đi. Mốc này chưa bảo đảm dữ liệu lịch sử đã đầy đủ.`); return
    }
    lock.current = true
    setBusy(true); setError('')
    try {
      const artifact = await reports.recompute(id, {
        expectedVersion: approved.document.version, approvedHash: approved.approvedHash,
        validAt: new Date(effective).toISOString(), knownAt: new Date(recorded).toISOString(), reason: reason.trim(),
      })
      onRecomputed(artifact); setOpen(false)
      toast.success('Đã tạo bản tính lại.')
    } catch (error_) {
      toast.error(reportError(error_), { toasterId: 'edit-modal' })
      if (reportErrorStatus(error_) === 409) await reload()
    } finally { setBusy(false); lock.current = false }
  }
  function openForm() {
    setError('')
    setValid(suggestedValidAt())
    setKnown(currentSchoolDateTime())
    setValidInputIsValid(true)
    setKnownInputIsValid(true)
    setOpen(true)
  }
  return <div>
    <button type="button" className="button primary" onClick={openForm}>Tính lại báo cáo</button>
    {open && <Modal title="Tính lại báo cáo" onClose={() => setOpen(false)} busy={busy}>
      <form className="report-stack" noValidate onSubmit={event => void submit(event)}>
        <p>Thời gian theo giờ Việt Nam (UTC+7).</p>
        {latestMealDate && <p className="form-help">Ngày bữa ăn cuối trong bản đã duyệt: {schoolDate(latestMealDate)}. Mốc hiệu lực cần bao phủ ngày này; hệ thống vẫn kiểm tra tính đầy đủ của dữ liệu lịch sử.</p>}
        <div className="field">
          <label className="field">Hiệu lực tại<DateTimeInput required validationMode="manual" ariaLabel="" value={valid} onChange={setValid} onValidityChange={setValidInputIsValid} /></label>
          <small className={validInputIsValid ? 'form-help' : 'form-error'}>{validInputIsValid
            ? `Nhập đủ ngày và giờ (dd/mm/yyyy HH:mm).${latestMealDate ? ` Mốc phải từ ${schoolDate(latestMealDate)} trở đi.` : ''}`
            : 'Ngày hoặc giờ chưa hợp lệ. Ví dụ: 30/11/2026 23:59.'}</small>
        </div>
        <div className="field">
          <label className="field">Dữ liệu biết đến<DateTimeInput required validationMode="manual" ariaLabel="" value={known} onChange={setKnown} onValidityChange={setKnownInputIsValid} /></label>
          <small className={knownInputIsValid ? 'form-help' : 'form-error'}>{knownInputIsValid
            ? 'Nhập thời điểm hệ thống đã ghi nhận dữ liệu; không sau hiện tại và không trước mốc hiệu lực.'
            : 'Ngày hoặc giờ chưa hợp lệ. Nhập theo dạng dd/mm/yyyy HH:mm.'}</small>
        </div>
        <label className="field">Lý do tính lại<textarea required maxLength={2000} value={reason} onChange={event => setReason(event.target.value)} /></label>
        {error && <p role="alert" className="error">{error}</p>}
        <div><button type="submit" disabled={busy} className="button primary">Tạo bản tính lại</button></div>
      </form>
    </Modal>}
  </div>
}

function latestReportMealDate(payload: ReportPayload): string | null {
  const dates = payload.projection.meals.map(meal => meal.date).filter(value => {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false
    const parsed = new Date(`${value}T00:00:00Z`)
    return Number.isFinite(parsed.getTime()) && parsed.toISOString().slice(0, 10) === value
  })
  return dates.reduce<string | null>(
    (latest, value) => latest === null || value > latest ? value : latest,
    null,
  )
}

function InspectorScopes({ id, scope, names }: Readonly<{ id: string; scope: ReportScope; names: ClassNames }>) {
  const [userId, setUserId] = useState('')
  const [classId, setClassId] = useState('')
  const [search, setSearch] = useState('')
  const [searchTerm, setSearchTerm] = useState('')
  const [revokeId, setRevokeId] = useState('')
  const [grants, setGrants] = useState<ScopeGrant[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const lock = useRef(false)
  const inspectors = useQuery({
    queryKey: ['monthly-reports', 'inspector-search', searchTerm],
    queryFn: () => listUsers(1, '', searchTerm), enabled: !!searchTerm,
  })
  const choices = inspectors.data?.items.filter(user => user.roles.length === 0 && user.status === 'ACTIVE' &&
    user.inspectorAccessUntil && user.inspectorAccessUntil >= schoolToday()) ?? []
  async function change(mode: 'grant' | 'revoke', target: string) {
    if (lock.current) return
    if (!validReportId(target.trim()) || (mode === 'grant' && !scope.classIds.includes(classId))) {
      setError('Chọn lớp trong báo cáo và nhập mã hợp lệ.'); return
    }
    lock.current = true
    setBusy(true); setError('')
    try {
      if (mode === 'grant') {
        const grant = await reports.grant(id, { userId: target.trim(), classId, fromDate: scope.periodStart, throughDate: scope.periodEnd })
        setGrants(items => [...items, grant]); toast.success('Đã cấp quyền đọc cho lớp đã chọn.')
      } else {
        await reports.revoke(id, target.trim())
        setGrants(items => items.filter(item => item.id !== target.trim()))
        setRevokeId(''); toast.success('Đã thu hồi quyền.')
      }
    } catch (error_) { setError(reportError(error_, 'Không tìm thấy báo cáo hoặc quyền truy cập còn hiệu lực.')) }
    finally { lock.current = false; setBusy(false) }
  }
  return <details className="report-line">
    <summary>Quyền đọc của thanh tra</summary>
    <div className="report-stack">
      <p>Tài khoản phải còn hạn thanh tra và có quyền đọc tất cả lớp trong suốt kỳ báo cáo.</p>
      <form className="report-actions" onSubmit={event => { event.preventDefault(); setSearchTerm(search.trim()) }}>
        <label className="field">Tìm tài khoản thanh tra<input required value={search} onChange={event => setSearch(event.target.value)} placeholder="Tên hoặc email" /></label>
        <button type="submit" className="button secondary">Tìm tài khoản</button>
      </form>
      {searchTerm && <QueryState loading={inspectors.isPending} error={inspectors.isError} loadingMessage="Đang tìm tài khoản…"
        errorMessage={reportError(inspectors.error)} onRetry={() => void inspectors.refetch()}>
        {choices.length ? <div className="report-options">{choices.map(user => <button type="button" className="button secondary" key={user.id}
          onClick={() => setUserId(user.id)}>{user.fullName} · {user.email}</button>)}</div>
          : <p>Không tìm thấy tài khoản thanh tra còn hạn trong trang kết quả. Hãy thử email chính xác hoặc nhập mã tài khoản.</p>}
      </QueryState>}
      <form className="report-actions" onSubmit={event => { event.preventDefault(); void change('grant', userId) }}>
        <label className="field">Mã tài khoản thanh tra<input disabled={busy} required value={userId} onChange={event => setUserId(event.target.value)} /></label>
        <label className="field">Lớp cấp quyền<select disabled={busy} required value={classId} onChange={event => setClassId(event.target.value)}>
          <option value="">Chọn lớp</option>{scope.classIds.map(value => <option key={value} value={value}>{className(names, value)}</option>)}
        </select></label>
        <button type="submit" className="button primary" disabled={busy}>Cấp quyền</button>
      </form>
      {grants.length > 0 && <ul className="report-issues">{grants.map(grant => <li key={grant.id}>
        {className(names, grant.classId)} · <span className="report-id">{grant.id}</span>
      </li>)}</ul>}
      <form className="report-actions" onSubmit={event => { event.preventDefault(); void change('revoke', revokeId) }}>
        <label className="field">Mã quyền đã cấp<input disabled={busy} required value={revokeId} onChange={event => setRevokeId(event.target.value)} /></label>
        <button type="submit" className="button secondary" disabled={busy}>Thu hồi quyền</button>
      </form>
      {error && <p role="alert" className="error">{error}</p>}
    </div>
  </details>
}
