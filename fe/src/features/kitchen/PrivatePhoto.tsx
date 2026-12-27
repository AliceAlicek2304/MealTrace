import { useEffect, useState } from 'react'
import { apiErrorMessage } from '../../lib/api'

type Props = Readonly<{
  load: (signal: AbortSignal) => Promise<Blob>
  onLoaded?: () => void
  onInvalid?: () => void
  alt?: string
  zoom?: boolean
}>

export function PrivatePhoto({ load, onLoaded, onInvalid, alt = 'Ảnh minh chứng bữa ăn', zoom }: Props) {
  const [src, setSrc] = useState('')
  const [error, setError] = useState('')
  useEffect(() => {
    const controller = new AbortController()
    let objectUrl = ''
    load(controller.signal).then(blob => {
      if (controller.signal.aborted) return
      objectUrl = URL.createObjectURL(blob)
      setSrc(objectUrl)
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setError(apiErrorMessage(failure))
    })
    return () => {
      controller.abort()
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [load])

  if (error) return <p role="status">{error}</p>
  if (!src) return <p role="status">Đang tải ảnh…</p>
  return <img
    className="private-meal-photo" src={src} alt={alt}
    style={zoom ? {width:'100%', maxBlockSize:'none'} : undefined}
    onLoad={onLoaded} onError={() => { onInvalid?.(); setError('Không đọc được ảnh.'); }}
  />
}
