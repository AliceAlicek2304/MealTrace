import { useCallback, useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { DateInput } from '../../components/DateInput'
import { Modal } from '../../components/Modal'
import { Pagination } from '../../components/Pagination'
import { QueryState } from '../../components/QueryState'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { api, apiErrorMessage } from '../../lib/api'
import { schoolDate, schoolDateTime } from '../../lib/schoolTime'
import { mealTypeLabel } from '../../lib/mealTypes'
import { PrivatePhoto } from './PrivatePhoto'

const path = '/kitchen/food-samples'
type Sample = {
  id: string; code: string; version: number; date: string; mealType: string; dishName: string; className: string
  quantity: number; unit: string; location: string; takenAt: string; takenBy: string; receivedAt: string; note?: string
  disposedAt?: string; disposedBy?: string; disposalReason?: string
}
type Detail = {
  sample: Sample
  photos: { id: string; capturedAt: string }[]
  sources: { ingredient: string; quantity: number; unit: string; supplier?: string; deliveryRef?: string; lotRef?: string; gapReason?: string }[]
}
function session(s: Sample) {
  return [schoolDate(s.date), mealTypeLabel(s.mealType), s.className].join(' · ')
}

export default function FoodSamplesPage() {
  const [params, setParams] = useState<Record<string, string>>({})
  const [date, setDate] = useState('')
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState<string>()
  const query = useQuery({
    queryKey: ['food-samples', params, page],
    queryFn: async ({ signal }) => (await api.get<{ items: Sample[]; total: number }>(path, { params: { ...params, page }, signal })).data,
  })
  function search(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const fields = new FormData(event.currentTarget)
    fields.set('date', date)
    const filters: Record<string, string> = {}
    fields.forEach((value, key) => {
      if (typeof value !== 'string') return
      const trimmed = value.trim()
      if (trimmed) filters[key] = trimmed
    })
    setParams(filters)
    setPage(1)
  }
  return <section>
    <h1>Mẫu thức ăn</h1>
    <p className="lead">Tra mã trên nhãn hộp để đối chiếu ảnh, nơi bảo quản và nguồn nguyên liệu.</p>
    <div className="panel workflow-lists">
      <form className="workflow-form" onSubmit={search} onReset={() => { setDate(''); setParams({}); setPage(1) }}>
        <div className="list-toolbar">
          <label className="field">Mã mẫu<input name="code" placeholder="MT-…" maxLength={18} /></label>
          <label className="field">Ngày ăn<DateInput value={date} onChange={setDate} /></label>
          <label className="field">Bữa ăn<select name="mealType"><option value="">Tất cả</option>
            <option value="Breakfast">Bữa sáng</option><option value="Lunch">Bữa trưa</option><option value="Snack">Bữa phụ</option>
          </select></label>
          <label className="field">Món ăn<input name="dish" /></label>
          <label className="field">Lớp<input name="classroom" /></label>
          <label className="field">Trạng thái<select name="disposed"><option value="">Tất cả</option>
            <option value="false">Đang lưu</option><option value="true">Đã hủy</option></select></label>
        </div>
        <div className="list-toolbar">
          <button className="button primary" type="submit" disabled={query.isFetching}>{query.isFetching ? 'Đang tải…' : 'Tra cứu'}</button>
          <button className="button secondary" type="reset">Xóa bộ lọc</button>
          <button className="button secondary" type="button" disabled={query.isFetching} onClick={() => void query.refetch()}>Tải lại</button>
        </div>
      </form>
      <QueryState loading={query.isPending} loadingMessage="Đang tải mẫu…" error={query.isError} errorMessage={apiErrorMessage(query.error)} onRetry={() => void query.refetch()}>
        <div className="table-wrap"><ResponsiveTable>
          <thead><tr><th>Mã mẫu</th><th>Món và bữa ăn</th><th>Người lấy</th><th>Vị trí lưu</th><th>Trạng thái</th></tr></thead>
          <tbody>{query.data?.items.map(s => <tr key={s.id}>
            <td><button type="button" className="button secondary" onClick={() => setSelected(s.id)}>{s.code}</button></td>
            <td><strong>{s.dishName}</strong><small>{session(s)}</small></td>
            <td>{s.takenBy}<small>{schoolDateTime(s.takenAt)}</small></td>
            <td>{s.location}<small>{s.quantity} {s.unit}</small></td>
            <td><span className={s.disposedAt ? 'status' : 'status active'}>{s.disposedAt ? 'Đã hủy' : 'Đang lưu'}</span></td>
          </tr>)}
          {!query.data?.items.length && <tr><td colSpan={5} className="empty">Không tìm thấy mẫu phù hợp.</td></tr>}</tbody>
        </ResponsiveTable></div>
        {query.data && <Pagination page={page} pageSize={20} total={query.data.total} busy={query.isFetching} onChange={setPage} />}
      </QueryState>
    </div>
    {selected && <SampleDetail id={selected} onClose={() => setSelected(undefined)} />}
  </section>
}

function SampleDetail({id, onClose}: Readonly<{id: string; onClose: () => void}>) {
  const query = useQuery({queryKey: ['food-sample', id], queryFn: async ({ signal }) =>
    (await api.get<Detail>(path + '/' + id, {signal})).data})
  const s = query.data?.sample
  return <Modal wide title={s?.code ?? 'Chi tiết mẫu'} busy={false} onClose={onClose}>
    <QueryState loading={query.isPending} loadingMessage="Đang tải…" error={query.isError} errorMessage={apiErrorMessage(query.error)} onRetry={() => void query.refetch()}>
      {s && <div className="workflow-form">
        <div className="amendment-headline"><strong>{s.dishName} · {s.quantity} {s.unit}</strong>
          <span>{session(s)} · Bản phục vụ {s.version}</span></div>
        <article className="entry">
          <strong>{s.disposedAt ? 'Đã hủy' : 'Đang lưu'} · {s.location}</strong>
          <p>{s.takenBy} lấy lúc {schoolDateTime(s.takenAt)} · Đồng bộ {schoolDateTime(s.receivedAt)}</p>
          {s.note && <p>{s.note}</p>}
          {s.disposedAt && <p>{s.disposedBy} xác nhận hủy lúc {schoolDateTime(s.disposedAt)} · {s.disposalReason}</p>}
        </article>
        {!query.data?.photos.length && <p>Chưa có ảnh hộp mẫu.</p>}
        {query.data?.photos.map(photo => <article key={photo.id} className="entry">
          <strong>Chụp lúc {schoolDateTime(photo.capturedAt)}</strong>
          <SamplePhoto url={path + '/' + id + '/photos/' + photo.id + '/content'} />
        </article>)}
        <h3>Nguồn nguyên liệu thực dùng</h3>
        {query.data?.sources.map(line => <div key={JSON.stringify(line)} className="entry">
          <strong>{line.ingredient} · {line.quantity} {line.unit}</strong>
          {line.supplier ? <p>{line.supplier} · Phiếu {line.deliveryRef || '—'} · Lô {line.lotRef || '—'}</p>
            : <p>Thiếu nguồn · {line.gapReason}</p>}
        </div>)}
        {!query.data?.sources.length && <p>Món chưa ghi nhận nguồn nguyên liệu.</p>}
      </div>}
    </QueryState>
  </Modal>
}

function SamplePhoto({url}: Readonly<{url: string}>) {
  const [zoom, setZoom] = useState(false)
  const load = useCallback(async (signal: AbortSignal) => (await api.get<Blob>(url, {signal, responseType: 'blob'})).data, [url])
  return <>
    <button className="button secondary" type="button" aria-pressed={zoom} onClick={() => setZoom(!zoom)}>
      {zoom ? 'Thu nhỏ' : 'Phóng to ảnh hộp mẫu'}
    </button>
    <div style={{overflow:'auto', maxHeight:'65vh'}}>
      <div style={zoom ? {width:'200%'} : undefined}>
        <PrivatePhoto load={load} alt="Ảnh hộp mẫu" zoom={zoom} />
      </div>
    </div>
  </>
}
