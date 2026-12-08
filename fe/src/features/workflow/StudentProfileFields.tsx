import { DateInput } from '../../components/DateInput'
import { schoolDate, schoolToday } from '../../lib/schoolTime'

export function displayBirth(value?: string | null) { return value ? schoolDate(value) : 'Chưa có' }
export function displayGender(value?: string | null) { return ({ MALE: 'Nam', FEMALE: 'Nữ', OTHER: 'Khác' } as Record<string, string>)[value ?? ''] ?? 'Chưa có' }
export function StudentProfileFields({ birth, gender, onBirth, onGender }: Readonly<{
  birth: string; gender: string; onBirth: (value: string) => void; onGender: (value: string) => void
}>) {
  const today = schoolToday()
  return <div className="workflow-fields">
    <label className="field">Ngày sinh<DateInput max={today} value={birth} onChange={onBirth} /></label>
    <label className="field">Giới tính<select value={gender} onChange={event => onGender(event.target.value)}><option value="">Chưa có</option><option value="MALE">Nam</option><option value="FEMALE">Nữ</option><option value="OTHER">Khác</option></select></label>
  </div>
}
