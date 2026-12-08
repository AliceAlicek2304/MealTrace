import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { FileChartColumn, Plus } from 'lucide-react'
import { toast } from 'sonner'
import { FilterPanel } from '../../components/FilterPanel'
import { DateInput } from '../../components/DateInput'
import { Modal } from '../../components/Modal'
import { Pagination } from '../../components/Pagination'
import { QueryState } from '../../components/QueryState'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { schoolToday } from '../../lib/schoolTime'
import { className, day, mealName, mealTypes, ReportIssues, stateName } from './ReportData'
import { monthlyReportApi as reports, reportError, validReportId, type ReportFilters, type ReportPreview, type ReportScope } from './monthlyReportApi'
import { ReportDetail } from './ReportDetail'
import './reports.css'

const emptyFilters: ReportFilters = { periodStart: '', periodEnd: '', classId: '', state: '' }
const noClasses = new Map<string, string>()
const readLocation = () => {
  const params = new URLSearchParams(window.location.hash.split('?')[1])
  const id = params.get('reportId') ?? ''
  const artifact = params.get('artifactId') ?? ''
  return { id: validReportId(id) ? id : '', artifact: validReportId(artifact) ? artifact : '' }
}

export function MonthlyReportsPage({ isAdmin }: Readonly<{ isAdmin: boolean }>) {
  const [selection, setSelection] = useState(readLocation)
  const [lookup, setLookup] = useState('')
  const [lookupError, setLookupError] = useState('')
  useEffect(() => {
    const change = () => setSelection(readLocation())
    window.addEventListener('hashchange', change)
    return () => window.removeEventListener('hashchange', change)
  }, [])

  function open(id: string, artifact = '', replace = false) {
    const params = new URLSearchParams()
    if (id) params.set('reportId', id)
    if (artifact) params.set('artifactId', artifact)
    const hash = '#/reports' + (id ? `?${params}` : '')
    if (replace) window.history.replaceState(null, '', hash)
    else window.location.hash = hash
    setSelection({ id, artifact })
  }

  if (isAdmin) return <AdminReports selection={selection} open={open} />
  return <section className="report-workspace">
    <ReportHeading />
    {selection.id ? <ReportDetail key={selection.id} id={selection.id} initialArtifact={selection.artifact} isAdmin={false} names={noClasses}
      onArtifact={artifact => open(selection.id, artifact, true)} onBack={() => open('')} />
      : <div className="panel report-card">
        <h2>Mở báo cáo được cấp quyền</h2>
        <form className="report-stack" onSubmit={event => {
          event.preventDefault()
          if (!validReportId(lookup.trim())) { setLookupError('Nhập mã báo cáo hợp lệ.'); return }
          setLookupError(''); open(lookup.trim())
        }}>
          <label className="field">Mã báo cáo<input required value={lookup} onChange={event => setLookup(event.target.value)} /></label>
          {lookupError && <p role="alert" className="error">{lookupError}</p>}
          <div><button type="submit" className="button primary">Mở báo cáo</button></div>
        </form>
      </div>}
  </section>
}

function ReportHeading() {
  return <div className="report-heading"><span className="report-heading-icon"><FileChartColumn size={24} /></span>
    <h1>Báo cáo tháng</h1>
  </div>
}

type Selection = ReturnType<typeof readLocation>
function AdminReports({ selection, open }: Readonly<{ selection: Selection; open: (id: string, artifact?: string, replace?: boolean) => void }>) {
  const cache = useQueryClient()
  const [values, setValues] = useState(emptyFilters)
  const [filters, setFilters] = useState(emptyFilters)
  const [page, setPage] = useState(1)
  const [create, setCreate] = useState(false)
  const [filterError, setFilterError] = useState('')
  const attempts = useRef(new Map<string, string>())
  const classes = useQuery({ queryKey: ['monthly-reports', 'classes'], queryFn: ({ signal }) => reports.classes(signal) })
  const result = useQuery({
    queryKey: ['monthly-reports', 'list', filters, page],
    queryFn: ({ signal }) => reports.list(filters, page, signal), enabled: !selection.id,
  })
  const names = new Map(classes.data?.map(item => [item.id, item.name]))
  const update = (key: keyof ReportFilters, value: string) => setValues(current => ({ ...current, [key]: value }))
  function filter(event: FormEvent) {
    event.preventDefault()
    if (values.periodStart && values.periodEnd && values.periodStart > values.periodEnd) {
      setFilterError('Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.'); return
    }
    setFilterError(''); setFilters(values); setPage(1)
  }
  return <section className="report-workspace">
    <div className="report-toolbar">
      <ReportHeading />
      {!selection.id && <button type="button" className="button primary" onClick={() => setCreate(true)}><Plus size={18} /> Tạo bản nháp</button>}
    </div>
    {selection.id ? <ReportDetail key={selection.id} id={selection.id} initialArtifact={selection.artifact} isAdmin names={names}
      onArtifact={artifact => open(selection.id, artifact, true)} onBack={() => open('')} />
      : <div className="panel report-card report-stack">
        <FilterPanel activeCount={Object.values(filters).filter(Boolean).length}>
          <form className="report-stack" onSubmit={filter}>
            <div className="report-fields">
              <label className="field"><span>Ngày bắt đầu kỳ</span><DateInput value={values.periodStart} onChange={value => update('periodStart', value)} /></label>
              <label className="field"><span>Ngày kết thúc kỳ</span><DateInput value={values.periodEnd} onChange={value => update('periodEnd', value)} /></label>
              <label className="field"><span>Lớp</span><select value={values.classId} onChange={event => update('classId', event.target.value)}>
                <option value="">Tất cả lớp</option>
                {classes.data?.map(item => <option value={item.id} key={item.id}>{item.name} · {item.schoolYear}</option>)}
              </select></label>
              <label className="field"><span>Trạng thái</span><select value={values.state} onChange={event => update('state', event.target.value)}>
                <option value="">Tất cả trạng thái</option>
                {['DRAFT', 'REJECTED', 'APPROVED'].map(state => <option value={state} key={state}>{stateName(state)}</option>)}
              </select></label>
            </div>
            {filterError && <p className="error" role="alert">{filterError}</p>}
            {classes.isError && <div aria-live="polite">Chưa tải được danh sách lớp. <button type="button" className="button secondary" onClick={() => void classes.refetch()}>Tải lại lớp</button></div>}
            <div className="report-actions report-actions-pair">
              <button type="submit" className="button primary">Áp dụng bộ lọc</button>
              <button type="button" className="button secondary" onClick={() => { setValues(emptyFilters); setFilters(emptyFilters); setPage(1); setFilterError('') }}>Xóa bộ lọc</button>
            </div>
          </form>
        </FilterPanel>
        <QueryState loading={result.isPending} error={result.isError} loadingMessage="Đang tải báo cáo…"
          errorMessage={reportError(result.error, 'Máy chủ hiện tại chưa cung cấp danh sách báo cáo tháng.')} onRetry={() => void result.refetch()}>
          {result.data?.items.length ? <div className="table-wrap"><ResponsiveTable aria-label="Danh sách báo cáo tháng">
            <thead><tr><th>Kỳ báo cáo</th><th>Lớp</th><th>Bữa ăn</th><th>Trạng thái</th><th>Phiên bản</th><th>Thao tác</th></tr></thead>
            <tbody>{result.data.items.map(item => <tr key={item.id}>
              <td>{day(item.periodStart)} – {day(item.periodEnd)}</td>
              <td>{item.classIds.map(id => className(names, id)).join(', ')}</td>
              <td>{item.mealTypes.map(mealName).join(', ')}</td><td>{stateName(item.state)}</td><td>{item.version}</td>
              <td><button type="button" className="button secondary" onClick={() => open(item.id)}>Xem báo cáo</button></td>
            </tr>)}</tbody>
          </ResponsiveTable></div> : <p className="empty compact">Không có báo cáo phù hợp.</p>}
          {result.data && (page > 1 || result.data.total > result.data.pageSize) && <Pagination page={page} pageSize={result.data.pageSize} total={result.data.total} busy={result.isFetching} onChange={setPage} />}
        </QueryState>
      </div>}
    {create && <DraftForm classes={classes.data ?? []} classesError={classes.isError} attempts={attempts.current} onClose={() => setCreate(false)}
      onCreated={id => { setCreate(false); setPage(1); void cache.invalidateQueries({ queryKey: ['monthly-reports', 'list'] }); open(id) }} />}
  </section>
}

function thisMonth(): ReportScope {
  const now = schoolToday()
  const year = Number(now.slice(0, 4))
  const month = Number(now.slice(5, 7))
  return { periodStart: `${now.slice(0, 7)}-01`, periodEnd: new Date(Date.UTC(year, month, 0)).toISOString().slice(0, 10), classIds: [], mealTypes: ['Lunch'] }
}

function DraftForm({ classes, classesError, attempts, onClose, onCreated }: Readonly<{
  classes: { id: string; name: string; schoolYear: string }[]; classesError: boolean; attempts: Map<string, string>
  onClose: () => void; onCreated: (id: string) => void
}>) {
  const [scope, setScope] = useState(thisMonth)
  const [classSearch, setClassSearch] = useState('')
  const [extraMealTypes, setExtraMealTypes] = useState('')
  const [error, setError] = useState('')
  const [preview, setPreview] = useState<ReportPreview | null>(null)
  const [pending, setPending] = useState(false)
  const locked = useRef(false)
  function update(next: ReportScope) { setScope(next); setPreview(null); setError('') }
  const toggle = (key: 'classIds' | 'mealTypes', value: string) =>
    update({ ...scope, [key]: scope[key].includes(value) ? scope[key].filter(item => item !== value) : [...scope[key], value] })

  async function submit(mode: 'preview' | 'create') {
    if (locked.current) return
    const types = [...new Set([...scope.mealTypes, ...extraMealTypes.split(',').map(value => value.trim()).filter(Boolean)])].sort(compareText)
    const days = (Date.parse(scope.periodEnd) - Date.parse(scope.periodStart)) / 86400000
    if (!Number.isFinite(days) || days < 0 || days > 30 || !scope.classIds.length || scope.classIds.length > 50 || !types.length || types.length > 10 || types.some(type => type.length > 60)) {
      setError('Chọn kỳ từ 1 đến 31 ngày, 1–50 lớp và 1–10 loại bữa ăn hợp lệ.'); return
    }
    const input = { ...scope, classIds: [...scope.classIds].sort(compareText), mealTypes: types }
    locked.current = true
    setPending(true); setError('')
    try {
      if (mode === 'preview') { setPreview(await reports.preview(input)); return }
      const key = JSON.stringify(input)
      const token = attempts.get(key) ?? crypto.randomUUID()
      attempts.set(key, token)
      const draft = await reports.create(input, token)
      attempts.delete(key)
      toast.success('Đã tạo bản nháp.')
      onCreated(draft.id)
    } catch (error_) { toast.error(reportError(error_), { toasterId: 'edit-modal' }) }
    finally { setPending(false); locked.current = false }
  }

  return <Modal title="Tạo bản nháp báo cáo" onClose={onClose} busy={pending} wide>
    <form className="report-stack" onSubmit={event => { event.preventDefault(); void submit('create') }}>
      <fieldset disabled={pending} className="report-stack report-fieldset">
        <div className="report-fields">
          <label className="field">Từ ngày<DateInput required value={scope.periodStart} onChange={periodStart => update({ ...scope, periodStart })} /></label>
          <label className="field">Đến ngày<DateInput required value={scope.periodEnd} onChange={periodEnd => update({ ...scope, periodEnd })} /></label>
        </div>
        <label className="field">Tìm lớp<input value={classSearch} onChange={event => setClassSearch(event.target.value)} placeholder="Tên lớp hoặc năm học" /></label>
        <fieldset className="report-fieldset"><legend>Lớp · Đã chọn {scope.classIds.length}</legend><div className="report-options">
          {classes.filter(item => `${item.name} ${item.schoolYear}`.toLowerCase().includes(classSearch.trim().toLowerCase())).map(item =>
            <label key={item.id}><input type="checkbox" checked={scope.classIds.includes(item.id)} onChange={() => toggle('classIds', item.id)} /> <span>{item.name} · {item.schoolYear}</span></label>)}
          {!classes.length && <p>{classesError ? 'Không tải được lớp.' : 'Chưa có lớp để chọn.'}</p>}
        </div></fieldset>
        <fieldset className="report-fieldset"><legend>Bữa ăn</legend><div className="report-options">
          {mealTypes.map(([id, label]) => <label key={id}><input type="checkbox" checked={scope.mealTypes.includes(id)} onChange={() => toggle('mealTypes', id)} /> {label}</label>)}
        </div></fieldset>
        <details className="report-line">
          <summary>{extraMealTypes.trim() ? `Bữa khác · ${extraMealTypes}` : 'Thêm loại bữa khác'}</summary>
          <label className="field"><span>Tên loại bữa theo lịch trường</span>
            <input placeholder="Cách nhau bằng dấu phẩy" value={extraMealTypes} onChange={event => { setExtraMealTypes(event.target.value); setPreview(null); setError('') }} />
          </label>
        </details>
      </fieldset>
      {preview && <div className="report-line"><strong>Xem trước · {preview.meals.length} bữa theo lớp</strong>
        <ReportIssues issues={[...preview.issues, ...preview.meals.flatMap(meal => meal.issues)]} />
      </div>}
      {error && <p role="alert" className="error">{error}</p>}
      <div className="report-actions report-actions-pair"><button type="button" disabled={pending} className="button secondary" onClick={() => void submit('preview')}>Xem trước</button>
        <button type="submit" disabled={pending} className="button primary">Tạo bản nháp</button></div>
    </form>
  </Modal>
}

function compareText(left: string, right: string) {
  return left < right ? -1 : left > right ? 1 : 0
}
