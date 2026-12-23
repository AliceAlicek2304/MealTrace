import './workflow.css'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { schoolDateTime } from '../../lib/schoolTime'
import { SearchFeedback } from '../../components/SearchFeedback'
import { Modal } from '../../components/Modal'
import { Pagination } from '../../components/Pagination'
import { QueryState } from '../../components/QueryState'
import { CircleAlert, Info } from 'lucide-react'
import {
  usePortionAmendments,
  statuses,
  sources,
  type AmendmentKitchenStatus,
  type PortionAmendmentModel,
  type PortionAmendmentProps,
  type Snapshot,
  type Result,
  type Request,
} from './usePortionAmendments'

const time = schoolDateTime
type ContentProps = Readonly<{ model: PortionAmendmentModel; data: Result }>

const requestStatusPillClasses: Record<Request['status'], string> = {
  PENDING: 'wf-pill--amber',
  APPROVED: 'wf-pill--green',
  REJECTED: 'wf-pill--rose',
  EXPIRED: 'wf-pill--slate',
}

function requestStudentNames(item: Request): string {
  if (item.isQuantityOnly) return 'Điều chỉnh tổng số suất'
  if (item.students.length) return item.students.map(child => child.studentName).join(', ')
  return item.studentName
}

function requestStudentCodes(item: Request): string {
  if (item.isQuantityOnly) return 'Không gắn trẻ'
  if (item.students.length) return item.students.map(child => child.studentCode).join(', ')
  return item.studentCode
}

function SnapshotView({ title, snapshot }: Readonly<{ title: string; snapshot: Snapshot }>) {
  return <details className="entry"><summary>{title} · bản {snapshot.version} · {snapshot.count} suất</summary>
    <p>Số trẻ có suất: {snapshot.students.length} · Điều chỉnh tổng số suất không gắn với trẻ: {snapshot.kitchenAdjustment > 0 ? "+" : ""}{snapshot.kitchenAdjustment}</p><p className="workflow-names">{snapshot.students.map(x => x.studentName).join(', ') || 'Không có trẻ ăn'}</p>
    {snapshot.decisions.length > 0 && <div className="table-wrap"><ResponsiveTable><thead><tr><th>Trẻ</th><th>Suất</th><th>Nguồn đã lưu</th></tr></thead>
      <tbody>{snapshot.decisions.map(x => <tr key={x.studentId}><td><strong>{x.studentName}</strong><small className="record-secondary">{x.studentCode}</small></td><td>{x.willEat ? 'Có' : 'Không'}</td><td>{sources[x.source] ?? x.source}</td></tr>)}</tbody></ResponsiveTable></div>}
  </details>
}

function KitchenStatusStrip({ kitchenStatus }: Readonly<{ kitchenStatus: AmendmentKitchenStatus | null }>) {
  if (!kitchenStatus) {
    return (
      <div className="wf-kitchen-bar">
        <div className="wf-kitchen-bar-info">
          <strong>Trạng thái bếp &amp; khóa điều chỉnh</strong>
          <span>Chưa có thông tin tiếp nhận bếp cho bản chốt này.</span>
        </div>
      </div>
    )
  }

  return (
    <div className="wf-kitchen-bar" aria-label="Trạng thái tiếp nhận của bếp">
      <div className="wf-kitchen-grid">
        <div>
          <span>Tiếp nhận của bếp</span>
          <span className={`wf-pill ${kitchenStatus.isCurrentAcknowledged ? 'wf-pill--green' : 'wf-pill--amber'}`}>
            {kitchenStatus.isCurrentAcknowledged ? 'Đã xác nhận' : 'Chưa xác nhận bản hiện hành'}
          </span>
          {kitchenStatus.isCurrentAcknowledged && (
            <small>
              {kitchenStatus.lastAcknowledgedByName ? `${kitchenStatus.lastAcknowledgedByName} · ` : ''}
              {kitchenStatus.lastAcknowledgedAt ? time(kitchenStatus.lastAcknowledgedAt) : '—'}
            </small>
          )}
        </div>
        <div>
          <span>Khóa chế biến</span>
          <span className={`wf-pill ${kitchenStatus.isPreparationLocked ? 'wf-pill--rose' : 'wf-pill--green'}`}>
            {kitchenStatus.isPreparationLocked ? 'Đã khóa chế biến' : 'Chưa khóa'}
          </span>
          {kitchenStatus.isPreparationLocked && kitchenStatus.preparationLockedAt && (
            <small>{time(kitchenStatus.preparationLockedAt)}</small>
          )}
        </div>
        <div>
          <span>Phục vụ (Serving)</span>
          <span className={`wf-pill ${kitchenStatus.hasServing ? 'wf-pill--rose' : 'wf-pill--slate'}`}>
            {kitchenStatus.hasServing ? `Đã ghi nhận phục vụ${kitchenStatus.servingVersion ? ` (lần ${kitchenStatus.servingVersion})` : ''}` : 'Chưa ghi nhận'}
          </span>
        </div>
        <div>
          <span>Báo cáo tháng</span>
          <span className={`wf-pill ${kitchenStatus.isReportApproved ? 'wf-pill--rose' : 'wf-pill--slate'}`}>
            {kitchenStatus.isReportApproved ? 'Báo cáo đã duyệt' : 'Chưa duyệt'}
          </span>
        </div>
      </div>
    </div>
  )
}

export function PortionAmendments(props: PortionAmendmentProps) {
  const model = usePortionAmendments(props)
  const { rooms, classId, view, search, query, data, searchWaiting, snapshotDialog, setPickedClass, setSelected,
    setSelectedBase, setSearch, setCandidatePage, setPage, setSnapshotDialog } = model
  if (!rooms.length) return <section className="panel"><p className="empty">Bản chốt cũ chưa có danh sách theo lớp; cần đối chiếu hồ sơ trước khi điều chỉnh.</p></section>
  return <section className="panel workflow-lists amendment-panel">
    <div className="amendment-intro"><h2>{props.initialView === 'candidates' ? 'Tạo yêu cầu điều chỉnh' : 'Đối chiếu suất ăn'}</h2><p>Đây là đề xuất; số suất hiện hành chỉ thay đổi sau khi Admin duyệt.</p>
      <details><summary>Hướng dẫn điều chỉnh</summary><p>Bản gốc luôn được lưu để đối chiếu. Có thể đề xuất thay đổi theo danh sách trẻ hoặc điều chỉnh tổng số suất cần chuẩn bị. Yêu cầu đang chờ duyệt chưa làm thay đổi số liệu hiện hành.</p></details></div>
    <div className="list-toolbar"><label className="field">Lớp<select value={classId} onChange={event => { setPickedClass(event.target.value); setSelected([]); setSelectedBase(''); setSearch(''); setCandidatePage(1); setPage(1) }}>
      {rooms.map(room => <option key={room.classId} value={room.classId}>{room.className}</option>)}</select></label>
      {view === 'candidates' && <label className="field">Tìm trẻ<input placeholder="Tên hoặc mã trẻ" value={search} onChange={event => { setSearch(event.target.value); setCandidatePage(1) }} /></label>}
    </div>
    <SearchFeedback waiting={searchWaiting} fetching={query.isFetching} />
    <QueryState loading={query.isPending} error={query.isError} loadingMessage="Đang tải bản suất…" errorMessage="Không tải được điều chỉnh." onRetry={() => void query.refetch()}>
      {data && <AmendmentContent model={model} data={data} />}
    </QueryState>
    {snapshotDialog && <Modal wide title={snapshotDialog.title} onClose={() => setSnapshotDialog(null)}><div className="workflow-form"><SnapshotView title={snapshotDialog.title} snapshot={snapshotDialog.snapshot} /></div></Modal>}
    <AmendmentDialog model={model} />
  </section>
}

function AmendmentContent({ model, data }: ContentProps) {
  const { view, setView, setSnapshotDialog, kitchenStatus, lockReason } = model
  const canRequestEffective = data.canRequest && !lockReason
  return <>
      <div className="amendment-headline"><span>Số suất hiện hành</span><strong>{data.current.count} suất</strong><small>Bản {data.current.version}</small></div>
      <KitchenStatusStrip kitchenStatus={kitchenStatus} />
      {lockReason && (
        <div className="wf-banner wf-banner--danger" role="alert">
          <CircleAlert size={18} />
          <div className="wf-banner-body">
            <strong>Không thể tạo mới hoặc duyệt điều chỉnh</strong>
            <p>{lockReason}</p>
          </div>
        </div>
      )}
      <details className="amendment-comparison"><summary>Đối chiếu bản gốc và thay đổi</summary><div className="amendment-comparison-content">
      <div className="amendment-overview" aria-label="So sánh số suất">
        <article><span>Bản chốt gốc</span><strong>{data.original.count}<small>suất</small></strong><span>Bản {data.original.version}</span><button type="button" className="button secondary" onClick={() => setSnapshotDialog({ title: 'Bản gốc', snapshot: data.original })}>Xem bản gốc</button></article>
        <article className="amendment-current" aria-label="Suất hiện hành"><span>Đang áp dụng</span><strong>{data.current.count}<small>suất</small></strong><span>Bản {data.current.version}</span><button type="button" className="button secondary" onClick={() => setSnapshotDialog({ title: 'Đang áp dụng', snapshot: data.current })}>Xem bản hiện hành</button></article>
      </div>
      <dl className="amendment-deltas"><div><dt>Trẻ được thêm suất</dt><dd>+{data.added.length}</dd></div><div><dt>Trẻ không còn suất</dt><dd>−{data.removed.length}</dd></div><div><dt>Điều chỉnh tổng suất</dt><dd>{data.current.kitchenAdjustment > 0 ? '+' : ''}{data.current.kitchenAdjustment}</dd></div></dl>
      </div></details>
      {!data.hasOriginalSources && <p className="muted">Bản chốt cũ chưa lưu đầy đủ nguồn quyết định. Giữ danh sách gốc; không suy diễn lại lịch sử báo vắng.</p>}
      {!data.hasCompleteRoster && <p className="error">Bản cũ thiếu danh sách trẻ khớp tổng suất. Cần đối chiếu hồ sơ trước khi điều chỉnh theo trẻ.</p>}
      {view === 'candidates' && !data.canRequest && !lockReason && <p className="error">Chưa thể gửi yêu cầu cho lớp này. Cần bản chốt có danh sách trẻ đầy đủ và Giáo viên được phân công phụ trách lớp.</p>}
      <div className="list-tabs amendment-view-switch" aria-label="Yêu cầu điều chỉnh"><button type="button" aria-pressed={view === 'requests'} onClick={() => setView('requests')}>Lịch sử</button>{canRequestEffective && <button type="button" aria-pressed={view === 'candidates'} onClick={() => setView('candidates')}>Tạo yêu cầu</button>}</div>

    {view === 'candidates' && canRequestEffective && <CandidateEditor model={model} data={data} />}
    {view === 'requests' && <RequestHistory model={model} data={data} />}
  </>
}

function CandidateEditor({ model, data }: ContentProps) {
  const { willEat, setWillEat, setSelected, setSelectedBase, quantityOnly, setQuantityOnly, quantity, setQuantity,
    searchWaiting, query, selectionInvalid, exceedsCurrentCount, lockReason, createRequest, selectedQuantity, previewCount } = model
  return <>
        <div className="list-toolbar">
          <label className="field">Thao tác<select value={willEat ? 'add' : 'remove'} onChange={event => { setWillEat(event.target.value === 'add'); setSelected([]); setSelectedBase('') }}><option value="remove">Giảm suất</option><option value="add">Tăng suất</option></select></label>
          <label className="field">Cách điều chỉnh<select value={quantityOnly ? 'quantity' : 'children'} onChange={event => { setQuantityOnly(event.target.value === 'quantity'); setSelected([]); setSelectedBase('') }}><option value="children">Theo danh sách trẻ</option><option value="quantity">Chỉ điều chỉnh tổng số suất</option></select></label>
          {quantityOnly && <label className="field">Số suất<input type="number" min={1} max={200} value={quantity} onChange={event => setQuantity(Number(event.target.value))} /></label>}
          <button type="button" className="button primary" disabled={searchWaiting || query.isFetching || exceedsCurrentCount || selectionInvalid || !!lockReason} onClick={createRequest}>Tạo yêu cầu {willEat ? 'tăng' : 'giảm'} {selectedQuantity} suất</button>
        </div>
        {exceedsCurrentCount && <p className="error">Số suất giảm vượt tổng số suất hiện hành.</p>}
        <output className="amendment-preview" aria-label="Số suất sau khi áp dụng"><span>Số suất sau khi áp dụng</span><strong>{data.current.count} → {Number.isInteger(previewCount) ? previewCount : '—'} suất</strong><small>Chỉ cập nhật sau khi Admin duyệt.</small></output>

    {quantityOnly ? <p className="muted">Chỉ thay đổi tổng số suất cần chuẩn bị. Không thay đổi trạng thái ăn hoặc tiền ăn của từng trẻ.</p> : <CandidateSelection model={model} data={data} />}
  </>
}

function CandidateSelection({ model, data }: ContentProps) {
  const { selected, query, searchWaiting, selectionStale, unselectedInPage, setSelectedBase, setSelected, selectedBase, willEat, candidatePage, setCandidatePage } = model
  return <>
          <p>Đã chọn {selected.length} trẻ (giữ lựa chọn khi tìm kiếm/chuyển trang).</p><div className="actions"><button type="button" className="button secondary" data-compact-label="Chọn trang" aria-label="Chọn trẻ phù hợp trong trang" title="Chọn trẻ phù hợp trong trang" disabled={query.isFetching || searchWaiting || selectionStale || !unselectedInPage.length || selected.length + unselectedInPage.length > 200} onClick={() => { setSelectedBase(data.current.id); setSelected(previous => [...previous, ...unselectedInPage]) }}>Chọn trẻ phù hợp trong trang</button><button type="button" className="button secondary" onClick={() => { setSelected([]); setSelectedBase('') }}>Bỏ chọn</button></div>
          {selected.length > 0 && <div className="selected-children" aria-label="Trẻ đã chọn">{selected.map(child => <button type="button" className="button secondary" key={child.studentId} aria-label={`Bỏ chọn ${child.studentName}`} onClick={() => setSelected(previous => previous.filter(x => x.studentId !== child.studentId))}>{child.studentName} ×</button>)}</div>}
          {selected.length > 0 && selectedBase !== data.current.id && <p className="error">Bản suất đã đổi. Bỏ chọn rồi đối chiếu lại danh sách.</p>}
          <div className="table-wrap"><ResponsiveTable><thead><tr><th>Chọn</th><th>Trẻ</th><th>Bản đang áp dụng</th><th>Nguồn</th></tr></thead><tbody>
            {data.candidates.map(child => <tr key={child.studentId}><td><input type="checkbox" aria-label={`Chọn ${child.studentName}`} disabled={child.willEat === willEat || searchWaiting || query.isFetching || (selected.length >= 200 && !selected.some(x => x.studentId === child.studentId)) || (selected.length > 0 && selectedBase !== data.current.id)} checked={selected.some(x => x.studentId === child.studentId)} onChange={event => { setSelectedBase(data.current.id); setSelected(previous => event.target.checked ? [...previous, child] : previous.filter(x => x.studentId !== child.studentId)) }} /></td><td><strong>{child.studentName}</strong><small className="record-secondary">{child.studentCode}</small></td><td>{child.willEat ? 'Có suất' : 'Không có suất'}</td><td>{sources[child.source] ?? child.source}</td></tr>)}
          </tbody></ResponsiveTable></div>
          {!data.candidates.length && <p className="empty">Không có trẻ phù hợp.</p>}
          <Pagination page={candidatePage} total={data.candidateTotal} pageSize={25} busy={searchWaiting || query.isFetching} onChange={setCandidatePage} />

  </>
}

function RequestHistory({ model, data }: ContentProps) {
  const { isAdmin, setReason, setTarget, page, searchWaiting, query, setPage } = model
  return <>
<div className="table-wrap"><ResponsiveTable className="wf-amendments-table"><thead><tr><th scope="col">Trẻ / mã trẻ</th><th scope="col">Thay đổi</th><th scope="col">Trạng thái</th><th scope="col">Lý do</th><th scope="col">Người đề xuất / bản căn cứ</th><th scope="col">Thao tác</th></tr></thead><tbody>
      {data.items.map(item => <tr key={item.id}><td><strong>{requestStudentNames(item)}</strong><small className="record-secondary">{requestStudentCodes(item)}</small></td><td>{item.willEat ? '+' : '−'}{item.quantity} suất</td>
        <td><div className="wf-status-group"><span className={`wf-pill ${requestStatusPillClasses[item.status]}`}>{statuses[item.status]}</span>{item.status === 'EXPIRED' && <small>Tự đóng do bếp khóa chế biến / ghi nhận phục vụ</small>}</div></td>
        <td>{item.reason}{item.reviewedAt && <small>{item.reviewedByName} · {time(item.reviewedAt)}: {item.reviewReason}</small>}</td><td>{item.requestedByName}<small>{time(item.requestedAt)} · bản {item.baseVersion}</small></td>
        <td><button type="button" className="button secondary" onClick={() => { setReason(''); setTarget({ kind: 'review', request: item }) }}>{isAdmin && item.status === 'PENDING' ? 'Xem và xử lý' : 'Xem bản nguồn'}</button></td></tr>)}
      </tbody></ResponsiveTable></div>
      {!data.items.length && <p className="empty">Chưa có yêu cầu điều chỉnh.</p>}
      <Pagination page={page} total={data.total} pageSize={25} busy={searchWaiting || query.isFetching} onChange={setPage} />
  </>
}

function AmendmentDialog({ model }: Readonly<{ model: PortionAmendmentModel }>) {
  const { target, busy, setTarget } = model
  if (!target) return null
  return <Modal wide title={target.kind === 'request' ? 'Đề xuất điều chỉnh suất ăn' : 'Chi tiết yêu cầu điều chỉnh'} busy={busy} onClose={() => setTarget(null)}>
    {target.kind === 'request' ? <RequestForm model={model} target={target} /> : <ReviewForm model={model} />}
  </Modal>
}

function RequestForm({ model, target }: Readonly<{ model: PortionAmendmentModel; target: Extract<NonNullable<PortionAmendmentModel['target']>, { kind: 'request' }> }>) {
  const { busy, stale, lockReason, reason, query, request, setReason, setTarget } = model
  return <form className="workflow-form" onSubmit={event => { event.preventDefault(); if (!busy && !stale && !lockReason && reason.trim() && !query.isError) request.mutate() }}>
        <p><strong>Tổng số suất: {target.beforeCount} → {target.beforeCount + (target.willEat ? target.quantity : -target.quantity)}</strong> · Chờ quản lý duyệt</p><p>{target.willEat ? 'Tăng' : 'Giảm'} {target.quantity} suất · căn cứ bản {target.baseVersion}</p><p>{target.children.length ? target.children.map(x => `${x.studentCode} · ${x.studentName}`).join(', ') : 'Điều chỉnh tổng số suất; không thay đổi trạng thái ăn hoặc tiền ăn của từng trẻ.'}</p>
        {lockReason && (
          <div className="wf-banner wf-banner--danger" role="alert">
            <CircleAlert size={18} />
            <div className="wf-banner-body"><p>{lockReason}</p></div>
          </div>
        )}
        {stale && <p className="error">Bản suất đã thay đổi. Đóng cửa sổ và đối chiếu lại trước khi tạo yêu cầu.</p>}
        <label className="field">Lý do<textarea required maxLength={500} value={reason} disabled={busy || !!lockReason} onChange={event => setReason(event.target.value)} /></label>
        <div className="form-actions"><button type="button" className="button secondary" disabled={busy} onClick={() => setTarget(null)}>Hủy</button>
          <button type="submit" className="button primary" disabled={busy || stale || !!lockReason || !reason.trim() || query.isError}>Gửi yêu cầu</button></div>
      </form>
}

function ReviewForm({ model }: Readonly<{ model: PortionAmendmentModel }>) {
  const { shownRequest, detail, data, kitchenStatus, lockReason, isAdmin, stale, busy, reason, setReason, review, query } = model
  const beforeCount = detail.data?.before.count ?? data?.current.count
  const delta = shownRequest ? (shownRequest.willEat ? shownRequest.quantity : -shownRequest.quantity) : 0
  const afterCount = detail.data?.after?.count ?? (beforeCount !== undefined ? beforeCount + delta : undefined)

  return <div className="workflow-form">
        <p>
          {shownRequest && requestStudentNames(shownRequest)} · {shownRequest?.willEat ? 'Tăng' : 'Giảm'} {shownRequest?.quantity} suất ·{' '}
          {shownRequest && <span className={`wf-pill ${requestStatusPillClasses[shownRequest.status]}`}>{statuses[shownRequest.status]}</span>}
        </p>
        <p>Lý do đề nghị: {shownRequest?.reason}</p>
        {shownRequest?.status === 'EXPIRED' && (
          <div className="wf-banner wf-banner--info" role="note">
            <Info size={18} />
            <div className="wf-banner-body">
              <p>Yêu cầu đã hết hiệu lực: tự đóng do bếp khóa chế biến hoặc đã ghi nhận phục vụ.</p>
            </div>
          </div>
        )}
        {shownRequest && (
          <div className="wf-review-diff" aria-label="Tóm tắt số suất trước và sau duyệt">
            <article>
              <span>Số suất trước duyệt</span>
              <strong>{beforeCount ?? '—'} suất</strong>
              <small>Căn cứ bản {detail.data?.before.version ?? shownRequest.baseVersion}</small>
            </article>
            <article className="wf-review-diff-after">
              <span>{detail.data?.after ? 'Số suất sau duyệt' : 'Số suất dự kiến sau duyệt'}</span>
              <strong>{afterCount ?? '—'} suất</strong>
              <small>{detail.data?.after ? `Bản ${detail.data.after.version}` : 'Áp dụng khi Admin duyệt'}</small>
            </article>
            <div className="wf-review-diff-delta">
              <span>Thay đổi đề xuất</span>
              <span>{shownRequest.willEat ? '+' : '−'}{shownRequest.quantity} suất</span>
            </div>
          </div>
        )}
        <QueryState loading={detail.isPending} error={detail.isError} loadingMessage="Đang tải bản nguồn…" errorMessage="Không tải được bản nguồn." onRetry={() => void detail.refetch()}>{detail.data && <>
          <SnapshotView title="Nguồn yêu cầu" snapshot={detail.data.before} />
          {detail.data.after && <SnapshotView title="Bản sau duyệt" snapshot={detail.data.after} />}</>}</QueryState>
        {isAdmin && shownRequest?.status === 'PENDING' && <>
          {lockReason ? (
            <div className="wf-banner wf-banner--danger" role="alert">
              <CircleAlert size={18} />
              <div className="wf-banner-body">
                <strong>Không thể xử lý yêu cầu</strong>
                <p>{lockReason}</p>
              </div>
            </div>
          ) : kitchenStatus && (
            kitchenStatus.isCurrentAcknowledged ? (
              <div className="wf-banner wf-banner--warn" role="note">
                <CircleAlert size={18} />
                <div className="wf-banner-body">
                  <p>
                    Bếp đã xác nhận bản chốt hiện hành ({kitchenStatus.lastAcknowledgedByName ?? 'Bếp'} · {kitchenStatus.lastAcknowledgedAt ? time(kitchenStatus.lastAcknowledgedAt) : '—'}). Khi bạn duyệt điều chỉnh, số suất sẽ tăng lên phiên bản mới và bếp cần xác nhận lại.
                  </p>
                </div>
              </div>
            ) : (
              <div className="wf-banner wf-banner--info" role="note">
                <Info size={18} />
                <div className="wf-banner-body">
                  <p>
                    Bếp chưa xác nhận bản chốt hiện hành và chưa khóa chế biến. Bạn vẫn có thể duyệt để cập nhật bản suất trước khi bếp tiếp nhận.
                  </p>
                </div>
              </div>
            )
          )}
          {stale && <p className="error">Bản căn cứ đã thay đổi. Từ chối yêu cầu và đề nghị tạo yêu cầu mới sau khi đối chiếu bản hiện hành.</p>}
          <label className="field">Lý do duyệt hoặc từ chối<textarea required maxLength={500} disabled={busy || !!lockReason} value={reason} onChange={event => setReason(event.target.value)} /></label>
          <div className="form-actions"><button type="button" className="button secondary" disabled={busy || !!lockReason || !reason.trim()} onClick={() => review.mutate(false)}>Từ chối</button>
            <button type="button" className="button primary" disabled={busy || stale || !!lockReason || !reason.trim() || !detail.data || query.isError} onClick={() => review.mutate(true)} data-compact-label="Duyệt" aria-label="Duyệt và áp dụng">Duyệt và áp dụng</button></div></>}
      </div>
}
