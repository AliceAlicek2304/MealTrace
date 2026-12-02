import { useCallback, useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { toast } from 'sonner'
import { Pagination } from '../../components/Pagination'
import { apiErrorMessage } from '../../lib/api'
import { DataState, dateLabel, mealLabel } from './OperationsControls'
import { photoEvidenceApi, type PhotoDetail } from './photoEvidenceApi'
import { PrivatePhoto } from './PrivatePhoto'

const recordId = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i
const reviewLabels = {
  PENDING_REVIEW: 'Chờ duyệt',
  APPROVED: 'Đã duyệt',
  REJECTED: 'Đã từ chối',
} as const
const timeFormat = new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh',
})

function timeLabel(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.valueOf()) ? 'Chưa có' : timeFormat.format(date)
}

export function PhotoReviewPage() {
  const [input, setInput] = useState('')
  const [id, setId] = useState('')
  const [page, setPage] = useState(1)
  const pending = useQuery({
    queryKey: ['pending-serving-photos', page],
    queryFn: ({ signal }) => photoEvidenceApi.pending(page, signal),
    gcTime: 0,
  })
  const detail = useQuery({
    queryKey: ['photo-review', id],
    enabled: !!id,
    queryFn: ({ signal }) => photoEvidenceApi.detail(id, signal),
    gcTime: 0,
  })
  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const value = input.trim()
    if (!recordId.test(value)) { toast.error('Nhập mã ảnh hợp lệ.'); return }
    if (id === value) void detail.refetch()
    else setId(value)
  }
  async function refreshAfterReview() {
    await Promise.all([detail.refetch(), pending.refetch()])
  }

  return <section>
    <h1>Ảnh minh chứng</h1>
    <div className="panel workflow-lists">
      <div className="panel-head"><h2>Tra cứu ảnh</h2></div>
      <form className="operations-filter workflow-form" onSubmit={search}>
        <label className="field"><span>Mã ảnh</span>
          <input required maxLength={36} value={input} onChange={event => setInput(event.target.value)} />
        </label>
        <button type="submit" className="button secondary operations-inline">Tra cứu</button>
      </form>
      {id && <DataState query={detail}>
        {detail.data && <ReviewDetails key={`${id}-${detail.data.reviewVersion}`} photo={detail.data} reload={refreshAfterReview} />}
      </DataState>}
    </div>
    <div className="panel workflow-lists">
      <div className="panel-head"><h2>Ảnh chờ duyệt</h2></div>
      <div className="operations-filter">
        <DataState query={pending}>
          {!pending.data?.items.length && <p className="empty compact">Trang này chưa có ảnh chờ duyệt.</p>}
          <ul className="operations-items">
            {pending.data?.items.map(photo => <li key={photo.id}>
              <button type="button" className="button secondary"
                onClick={() => { setInput(photo.id); setId(photo.id) }}>
                {photo.className} · {mealLabel(photo.mealType)} · {dateLabel(photo.mealDate)}
              </button>
            </li>)}
          </ul>
          {pending.data && (page > 1 || pending.data.total > pending.data.pageSize) &&
            <Pagination page={page} total={pending.data.total} pageSize={pending.data.pageSize} onChange={setPage} />}
        </DataState>
      </div>
    </div>
  </section>
}

function ReviewDetails({ photo, reload }: Readonly<{ photo: PhotoDetail; reload: () => Promise<unknown> }>) {
  const [viewed, setViewed] = useState(false)
  const [reason, setReason] = useState('')
  const [busy, setBusy] = useState(false)
  const loadContent = useCallback((signal: AbortSignal) => photoEvidenceApi.adminContent(photo, signal), [photo])
  const canPreview = photo.contentUrl === `/api/admin/photos/${photo.id}/content`
  const canReview = canPreview && viewed && photo.reviewState === 'PENDING_REVIEW'

  async function decide(decision: 'approve' | 'reject') {
    if (busy || !canReview) return
    if (decision === 'reject' && !reason.trim()) { toast.error('Nhập lý do từ chối ảnh.'); return }
    setBusy(true)
    try {
      await photoEvidenceApi.review(photo.id, photo.reviewVersion, decision, reason.trim())
      toast.success(decision === 'approve' ? 'Đã duyệt ảnh.' : 'Đã từ chối ảnh.')
      await reload()
    } catch (error) {
      toast.error(apiErrorMessage(error))
      await reload()
    } finally {
      setBusy(false)
    }
  }

  return <div className="workflow-form operations-filter">
    <dl>
      <dt>Trạng thái</dt><dd>{reviewLabels[photo.reviewState]}</dd>
      <dt>Chụp lúc</dt><dd>{timeLabel(photo.capturedAt)}</dd>
      <dt>Máy chủ nhận lúc</dt><dd>{timeLabel(photo.receivedAt)}</dd>
      {photo.reviewReason && <><dt>Ghi chú duyệt</dt><dd>{photo.reviewReason}</dd></>}
    </dl>
    {canPreview
      ? <PrivatePhoto load={loadContent} onLoaded={() => setViewed(true)} onInvalid={() => setViewed(false)} />
      : <p role="status">Chưa thể xem ảnh này.</p>}
    {canReview && <>
      <label className="field"><span>Ghi chú duyệt</span><textarea maxLength={500} value={reason} onChange={event => setReason(event.target.value)} /></label>
      <div className="operations-row-actions">
        <button type="button" className="button secondary" disabled={busy} onClick={() => void decide('reject')}>Từ chối</button>
        <button type="button" className="button" disabled={busy} onClick={() => void decide('approve')}>Duyệt ảnh</button>
      </div>
    </>}
  </div>
}
