import { useCallback, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Modal } from '../../components/Modal'
import { DataState, dateLabel, mealLabel } from './OperationsControls'
import type { DateRange } from './operationsApi'
import { photoEvidenceApi, type ParentPhoto } from './photoEvidenceApi'
import { PrivatePhoto } from './PrivatePhoto'

type Props = Readonly<{ studentId: string; range: DateRange }>

export function ParentMealPhotos({ studentId, range }: Props) {
  const [open, setOpen] = useState(false)
  return <div className="operations-filter">
    <button type="button" className="button secondary" aria-expanded={open} onClick={() => setOpen(value => !value)}>
      {open ? 'Ẩn ảnh bữa ăn' : 'Xem ảnh bữa ăn'}
    </button>
    {open && <ApprovedPhotoList key={`${range.from}-${range.to}`} studentId={studentId} range={range} />}
  </div>
}

function ApprovedPhotoList({ studentId, range }: Props) {
  const [selected, setSelected] = useState<ParentPhoto | null>(null)
  const photos = useQuery({
    queryKey: ['parent-meal-photos', studentId, range],
    queryFn: ({ signal }) => photoEvidenceApi.parentPhotos(studentId, range, signal),
    gcTime: 0,
  })
  return <DataState query={photos}>
    {!photos.data?.items.length && <p className="empty compact">Chưa có ảnh bữa ăn đã duyệt trong khoảng ngày này.</p>}
    {!!photos.data?.items.length && <ul className="operations-items">
      {photos.data.items.map(photo => <li key={photo.id}>
        <button type="button" className="button secondary" onClick={() => setSelected(photo)}>
          {mealLabel(photo.mealType)} · {dateLabel(photo.mealDate)}
        </button>
      </li>)}
    </ul>}
    {selected && <Modal title={`${mealLabel(selected.mealType)} · ${dateLabel(selected.mealDate)}`} onClose={() => setSelected(null)}>
      <ParentPhotoContent studentId={studentId} photoId={selected.id} />
    </Modal>}
  </DataState>
}

function ParentPhotoContent({ studentId, photoId }: Readonly<{ studentId: string; photoId: string }>) {
  const load = useCallback((signal: AbortSignal) => photoEvidenceApi.parentContent(studentId, photoId, signal), [studentId, photoId])
  return <PrivatePhoto load={load} />
}
