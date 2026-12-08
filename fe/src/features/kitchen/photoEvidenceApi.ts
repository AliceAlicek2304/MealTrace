import { api } from '../../lib/api'
import type { DateRange } from './operationsApi'

export type PhotoDetail = {
  id: string
  servingId: string
  capturedAt: string
  receivedAt: string
  reviewState: 'PENDING_REVIEW' | 'APPROVED' | 'REJECTED'
  reviewVersion: number
  reviewReason?: string | null
  contentUrl?: string | null
}

export type ParentPhoto = { id: string; mealDate: string; mealType: string; capturedAt: string }
export type PendingPhoto = { id: string; mealDate: string; mealType: string; className: string; receivedAt: string }

export const photoEvidenceApi = {
  pending: async (page: number, signal?: AbortSignal) =>
    (await api.get<{ items: PendingPhoto[]; total: number; pageSize: number }>('/admin/photos', {
      params: { page, pageSize: 20 }, signal,
    })).data,
  detail: async (id: string, signal?: AbortSignal) =>
    (await api.get<PhotoDetail>(`/kitchen/photos/${encodeURIComponent(id)}`, { signal })).data,
  review: async (id: string, expectedVersion: number, decision: 'approve' | 'reject', reason: string) =>
    (await api.post<Pick<PhotoDetail, 'reviewState' | 'reviewVersion' | 'reviewReason'>>(
      `/admin/photos/${encodeURIComponent(id)}/review`,
      { expectedVersion, decision, reason: reason || null },
    )).data,
  parentPhotos: async (studentId: string, params: DateRange, signal?: AbortSignal) =>
    (await api.get<{ items: ParentPhoto[] }>(`/parent/students/${encodeURIComponent(studentId)}/photos`, { params, signal })).data,
  parentContent: (studentId: string, photoId: string, signal: AbortSignal) =>
    readPhoto(`/parent/students/${encodeURIComponent(studentId)}/photos/${encodeURIComponent(photoId)}/content`, signal),
  adminContent: (photo: PhotoDetail, signal: AbortSignal) => {
    const path = `/admin/photos/${encodeURIComponent(photo.id)}/content`
    if (photo.contentUrl !== `/api${path}`) throw new Error('Photo preview unavailable')
    return readPhoto(path, signal)
  },
  mealContent: (photoId: string, signal: AbortSignal) =>
    readPhoto(`/kitchen/photos/${encodeURIComponent(photoId)}/content`, signal),
}

async function readPhoto(path: string, signal: AbortSignal) {
  const { data } = await api.get<Blob>(path, { responseType: 'blob', signal })
  if (!['image/jpeg', 'image/png'].includes(data.type) || data.size > 10 * 1024 * 1024 || data.size === 0) {
    throw new Error('Invalid photo')
  }
  return data
}
