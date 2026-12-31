import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import { isAxiosError } from 'axios'
import { pendingKey, reviewAgain, reviewKey } from './preparationReview'
import { CookingSources } from './CookingSources'
import { Modal } from '../../components/Modal'
import { Pagination } from '../../components/Pagination'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { QueryState } from '../../components/QueryState'
import { FilterPanel } from '../../components/FilterPanel'
import { DateInput } from '../../components/DateInput'
import { mealTypeLabel } from '../../lib/mealTypes'
import { apiErrorCode, apiErrorMessage } from '../../lib/api'
import { schoolDate, schoolToday, schoolDateTime } from '../../lib/schoolTime'
import { searchKitchenSettlements, kitchenDiff, kitchenHistory, acknowledgeKitchen, lockPreparation, type KitchenSummary, type KitchenDiff } from './kitchenApi'

export function KitchenSettlementsPage({ canAcknowledge }: Readonly<{ canAcknowledge: boolean }>) {
  const [date, setDate] = useState(schoolToday)
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<KitchenSummary | null>(null)
  const query = useQuery({ queryKey: ['kitchen-settlements', date, page], queryFn: () => searchKitchenSettlements(date, page), refetchInterval: 15000 })
  return <section>
    <h1>Tiếp nhận suất ăn</h1><p className="lead">{canAcknowledge ? 'Đối chiếu số suất hiện hành trước khi xác nhận tiếp nhận. Khi có bản điều chỉnh mới, bếp cần xác nhận lại.' : 'Theo dõi số suất hiện hành, thay đổi theo lớp và lịch sử tiếp nhận của bếp.'}</p>
    <div className="panel workflow-lists"><div className="panel-head"><h2>Phiên ăn đã chốt</h2><button type="button" className="button secondary" disabled={query.isFetching} onClick={() => void query.refetch()}>Tải lại</button></div>
      <FilterPanel activeCount={date ? 1 : 0}><div className="list-toolbar"><label className="field">Ngày ăn<DateInput value={date} onChange={value => { setDate(value); setPage(1) }} /></label><button type="button" className="button secondary" onClick={() => { setDate(''); setPage(1) }}>Tất cả ngày</button></div></FilterPanel>
      <QueryState loadingMessage="Đang tải…" loading={query.isPending} error={query.isError} errorMessage={apiErrorMessage(query.error)} onRetry={() => void query.refetch()}>
        <div className="table-wrap"><ResponsiveTable><thead><tr><th>Ngày / bữa</th><th>Suất hiện hành</th><th>Thay đổi</th><th>Tiếp nhận</th><th>Thao tác</th></tr></thead><tbody>
          {query.data?.items.map(item => <tr key={item.mealDayId}><td><strong>{schoolDate(item.date)}</strong><small>{mealTypeLabel(item.sessionType)}</small></td><td><strong>{item.appliedPortions} suất</strong><small>Gốc: {item.originalPortions}</small></td><td>{item.diff > 0 ? '+' : ''}{item.diff}</td><td><span className={`status ${item.isAcknowledged ? 'active' : ''}`}>{item.isAcknowledged ? 'Đã tiếp nhận bản hiện hành' : receptionLabel(item)}</span>{item.isPreparationLocked && <small>Đã khóa chế biến</small>}</td><td><button type="button" className="button secondary" onClick={() => setSelected(item)}>{canAcknowledge && item.date === schoolToday() && !item.isAcknowledged ? 'Đối chiếu / tiếp nhận' : 'Xem đối chiếu'}</button></td></tr>)}
          {!query.data?.items.length && <tr><td colSpan={5} className="empty">Chưa có phiên ăn đã chốt phù hợp.</td></tr>}
        </tbody></ResponsiveTable></div>
      </QueryState>
      {query.data && <Pagination page={page} pageSize={20} total={query.data.total} busy={query.isFetching} onChange={setPage} />}
    </div>
    {selected && <KitchenDetail key={selected.mealDayId} item={selected} canAcknowledge={canAcknowledge} onClose={() => setSelected(null)} />}
  </section>
}

function receptionLabel(item: KitchenSummary) {
  if (item.date !== schoolToday()) return 'Chưa tiếp nhận'
  return item.lastAcknowledgedAt ? 'Cần xác nhận lại' : 'Cần xác nhận'
}

type LockRequest = { classId: string | null; scope: string; snapshotToken: string; key: string; pending?: { count: number; ids: Awaited<ReturnType<typeof pendingKey>> } }

function KitchenDetail({ item, canAcknowledge, onClose }: Readonly<{ item: KitchenSummary; canAcknowledge: boolean; onClose: () => void }>) {
  const cache = useQueryClient()
  // React Query notifies on the next render. Block a second click synchronously.
  const writing = useRef(false)
  const finishWrite = () => { writing.current = false }
  const [reviewed, setReviewed] = useState('')
  const [scope, setScope] = useState('')
  const [request, setRequest] = useState<LockRequest | null>(null)
  const [note, setNote] = useState('')
  const query = useQuery({ queryKey: ['kitchen-diff', item.mealDayId], queryFn: () => kitchenDiff(item.mealDayId), refetchInterval: 15000 })
  const history = useQuery({ queryKey: ['kitchen-history', item.mealDayId], queryFn: () => kitchenHistory(item.mealDayId) })
  async function reload() {
    setReviewed('')
    setRequest(null)
    setScope('')
    await Promise.all([query.refetch(), history.refetch(), ...[
      'kitchen-settlements', 'portion-amendments', 'portion-amendment-detail', 'workflow-days', 'portions',
    ].map(key => cache.invalidateQueries({ queryKey: [key] }))])
  }
  async function handleError(error: unknown) {
    toast.error(isAxiosError(error) && apiErrorCode(error) === 'PENDING_AMENDMENTS_CHANGED' ? reviewAgain : apiErrorMessage(error), { toasterId: 'edit-modal' })
    if (isAxiosError(error) && error.response?.status === 409) await reload()
  }
  const mutation = useMutation({
    mutationFn: () => acknowledgeKitchen(item.mealDayId, reviewed, note),
    onSuccess: async () => {
      toast.success('Đã xác nhận tiếp nhận bản suất hiện hành.')
      setNote('')
      await reload()
    },
    onError: handleError,
    onSettled: finishWrite,
  })
  const validRequest = request && !query.isError && query.data && request.classId === (scope || null) &&
    request.key === reviewKey(query.data, request.classId) ? request : null
  useEffect(() => {
    if (request && !validRequest) {
      setRequest(null)
      toast.error(reviewAgain, { toasterId: 'edit-modal' })
    }
  }, [request, validRequest])

  const preparation = useMutation({
    mutationFn: async (target: LockRequest) => {
      const data = query.data
      if (!data || target !== validRequest || !isToday()) throw new Error(reviewAgain)
      const ids = target.pending && await pendingKey(item.mealDayId, data, target.classId, target.pending.count)
      const fresh = await query.refetch({ throwOnError: true })
      if (!fresh.data || !isToday() || ids?.key !== target.pending?.ids.key || target.key !== reviewKey(fresh.data, target.classId)) {
        throw new Error(reviewAgain)
      }
      try {
        return await lockPreparation(item.mealDayId, target.snapshotToken, target.classId, target.pending?.ids.values)
      } catch (error) {
        if (!isAxiosError(error) || error.response?.status !== 409 || apiErrorCode(error) !== 'PENDING_AMENDMENTS_EXIST' || target.pending) throw error
        const count = error.response.data?.pendingCount
        const ids = await pendingKey(item.mealDayId, data, target.classId, count)
        return { count, ids }
      }
    },
    onSuccess: async (result, target) => {
      if ('ids' in result) {
        setRequest(current => current === target ? { ...target, pending: result } : null)
        return
      }
      toast.success(`Đã khóa chế biến. Số yêu cầu hết hạn: ${result.expiredAmendmentCount}.`)
      await reload()
    },
    onSettled: finishWrite,
    onError: async error => {
      setRequest(null)
      if (isAxiosError(error)) await handleError(error)
      else {
        toast.error(reviewAgain, { toasterId: 'edit-modal' })
        await query.refetch()
      }
    },
  })
  const busy = mutation.isPending || preparation.isPending
  const isToday = () => item.date === schoolToday() && query.data?.date === item.date
  const checked = !!reviewed && reviewed === query.data?.snapshotToken
  const canConfirm = canAcknowledge && isToday() && checked && !query.data?.isAcknowledged && !query.isFetching && !query.isError && !busy
  function submit(event: FormEvent) {
    event.preventDefault()
    if (writing.current || !canConfirm || !isToday()) return
    writing.current = true
    mutation.mutate()
  }
  function receptionControls(data: KitchenDiff) {

    if (data.isAcknowledged) return <>
      <output aria-live="polite">Bếp đã tiếp nhận bản suất hiện hành.</output>
      {data.isPreparationLocked && <p>Đã khóa chế biến tất cả lớp.</p>}
      {canAcknowledge && isToday() && !data.isPreparationLocked && data.snapshotToken &&
        <PreparationControls data={data} scope={scope} setScope={setScope}
          request={validRequest} setRequest={setRequest}
          disabled={busy || query.isFetching} onConfirm={target => {
            if (writing.current || busy || query.isFetching) return
            if (!isToday() || target !== validRequest) {
              void reload()
              return
            }
            writing.current = true
            preparation.mutate(target)
          }} />}
    </>
    if (!isToday()) return <p>Chỉ được tiếp nhận suất trong ngày ăn theo giờ Việt Nam.</p>
    if (!canAcknowledge) return <output aria-live="polite">Bếp chưa tiếp nhận bản suất hiện hành.</output>
    return <form className="workflow-form" onSubmit={submit}><label className="switch-line"><input type="checkbox" checked={checked} disabled={mutation.isPending || query.isFetching} onChange={e => setReviewed(e.target.checked ? data.snapshotToken : '')} />Tôi đã đối chiếu số suất và thay đổi của bản đang hiển thị</label><label className="field">Ghi chú tiếp nhận<textarea maxLength={500} value={note} disabled={mutation.isPending} onChange={e => setNote(e.target.value)} /></label><button type="submit" className="button primary" disabled={!canConfirm}>{mutation.isPending ? 'Đang xác nhận…' : 'Xác nhận tiếp nhận'}</button></form>
  }
  return <Modal wide title={`${mealTypeLabel(item.sessionType)} · ${schoolDate(item.date)}`} busy={busy} onClose={onClose}>
    <div className="workflow-form"><button type="button" className="button secondary" disabled={query.isFetching || busy} onClick={() => void reload()}>Tải lại bản suất</button>
      <QueryState loadingMessage="Đang tải…" loading={query.isPending} error={query.isError} errorMessage={apiErrorMessage(query.error)} onRetry={() => void reload()}>
        {query.data && <><div className="amendment-headline"><span>Số suất cần chuẩn bị</span><strong>{query.data.appliedTotal} suất</strong><small>Gốc {query.data.originalTotal} · Chênh lệch {query.data.totalDiff > 0 ? '+' : ''}{query.data.totalDiff}</small></div>
          <p>{query.data.publishedMenu
            ? `Thực đơn đã công bố · Bản ${query.data.publishedMenu.version} · ${query.data.publishedMenu.dishes.join(' · ')}`
            : 'Chưa có thực đơn công bố.'}</p>
          {query.data.pendingAmendmentCount > 0 && <p>Còn {query.data.pendingAmendmentCount} yêu cầu điều chỉnh chờ duyệt.</p>}
          {!query.data.isAcknowledged && isToday() && !!history.data?.length && <p>Số suất đã thay đổi. Bếp cần đối chiếu và xác nhận lại.</p>}
          <div className="table-wrap"><ResponsiveTable><thead><tr><th>Lớp</th><th>Gốc → hiện hành</th><th>Phiên bản</th><th>Đối chiếu trẻ</th></tr></thead><tbody>{query.data.classDiffs.map(room => <tr key={room.classId}><td><strong>{room.className}</strong>{room.hasServing && <small>Đã ghi nhận phục vụ</small>}{room.isPreparationLocked && <small>Đã khóa chế biến</small>}</td><td>{room.originalCount} → {room.appliedCount}<small>Điều chỉnh tổng suất: {room.kitchenAdjustment}</small></td><td>Bản {room.currentVersion}</td><td>{room.hasCompleteRoster ? <details><summary>+{room.addedStudents.length} / −{room.removedStudents.length} trẻ</summary><p>Thêm: {room.addedStudents.map(x => x.studentName).join(', ') || 'Không có'}</p><p>Bớt: {room.removedStudents.map(x => x.studentName).join(', ') || 'Không có'}</p></details> : <span>Chưa đủ dữ liệu lịch sử để đối chiếu trẻ</span>}</td></tr>)}</tbody></ResponsiveTable></div>
          {receptionControls(query.data)}
          {(query.data.isPreparationLocked || query.data.classDiffs.some(room => room.isPreparationLocked)) &&
            <CookingSources key={item.mealDayId} date={item.date} mealDayId={item.mealDayId} rooms={query.data.classDiffs} />}
        </>}
      </QueryState>
      <details className="entry"><summary>Lịch sử tiếp nhận</summary><QueryState loadingMessage="Đang tải…" loading={history.isPending} error={history.isError} errorMessage={apiErrorMessage(history.error)} onRetry={() => void history.refetch()}>
        {history.data?.map(entry => <article className="entry" key={entry.id}><strong>{entry.portionsCount} suất · {entry.acknowledgedByName}</strong><small>{schoolDateTime(entry.acknowledgedAt)}</small><p>{entry.note || 'Không có ghi chú'}</p><small>{entry.snapshotToken === query.data?.snapshotToken ? 'Bản hiện hành' : 'Bản trước hoặc chưa có thông tin phiên bản'}</small></article>)}
        {!history.data?.length && <p>Chưa có lịch sử tiếp nhận.</p>}
      </QueryState></details>
    </div>
  </Modal>
}

type PreparationProps = {
  data: KitchenDiff
  scope: string
  setScope: (id: string) => void
  request: LockRequest | null
  setRequest: (target: LockRequest | null) => void
  disabled: boolean
  onConfirm: (target: LockRequest) => void
}

function PreparationControls({ data, scope, setScope, request, setRequest, disabled, onConfirm }: Readonly<PreparationProps>) {
  const rooms = data.classDiffs.filter(room => !room.isPreparationLocked && !room.hasServing)
  const room = rooms.find(r => r.classId === scope)
  if (!rooms.length) return null
  if (!request) return <>
    <label className="field">Phạm vi chế biến<select value={scope} disabled={disabled} onChange={e => setScope(e.target.value)}>
      <option value="">Tất cả lớp</option>
      {scope && !room && <option value={scope} disabled>Lớp đã thay đổi, vui lòng chọn lại</option>}
      {rooms.map(r => <option key={r.classId} value={r.classId}>{r.className}</option>)}
    </select></label>
    <button type="button" className="button primary" disabled={disabled || (!!scope && !room)}
      onClick={() => setRequest({ key: reviewKey(data, room?.classId ?? null), classId: room?.classId ?? null, scope: room?.className ?? 'Tất cả lớp', snapshotToken: data.snapshotToken })}>
      Bắt đầu chế biến
    </button>
  </>
  const pending = request.pending !== undefined
  return <div className="entry" role="alert">
    <strong>{request.scope}</strong>
    <p>{pending
      ? `Có ${request.pending?.count} yêu cầu đang chờ. Tiếp tục sẽ đóng tất cả yêu cầu đang chờ trong phạm vi này và giữ nguyên số suất.`
      : 'Sau khi khóa chế biến, giáo viên không thể đề xuất và quản lý không thể duyệt điều chỉnh suất trong phạm vi này.'}</p>
    <div className="list-toolbar">
      <button type="button" className="button secondary" disabled={disabled} onClick={() => setRequest(null)}>{pending ? 'Đợi duyệt' : 'Quay lại'}</button>
      <button type="button" className="button primary" disabled={disabled} onClick={() => onConfirm(request)}>
        {pending ? 'Đóng yêu cầu và khóa chế biến' : 'Khóa chế biến'}
      </button>
    </div>
  </div>
}
