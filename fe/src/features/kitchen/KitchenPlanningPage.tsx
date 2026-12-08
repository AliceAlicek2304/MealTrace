import { useState, type FormEvent } from 'react'
import { Check, CircleAlert, ClipboardCheck, Pencil, Plus, Search } from 'lucide-react'
import { Modal } from '../../components/Modal'
import { DateInput } from '../../components/DateInput'
import { ResponsiveTable } from '../../components/ResponsiveTable'
import { SectionSwitcher } from '../../components/SectionSwitcher'
import { schoolDate } from '../../lib/schoolTime'

type KitchenSection = 'suppliers' | 'receiving' | 'nutrition'
type SupplierStatus = 'ACTIVE' | 'PAUSED'
type Supplier = {
  id: string
  name: string
  category: string
  items: string
  source: string
  contact: string
  phone: string
  area: string
  status: SupplierStatus
}
type ReceiptStatus = 'PENDING' | 'WAITING_SIGNATURE' | 'REVIEW' | 'REJECTED'
type Receipt = {
  id: string
  ticket: string
  date: string
  item: string
  category: string
  supplier: string
  plannedQuantity: number
  receivedQuantity: number | null
  unit: string
  lot: string
  status: ReceiptStatus
  note: string
  checks?: { appearance: boolean; label: boolean; temperature: boolean }
}
type NutritionStandard = {
  group: string
  ages: string
  kcal: number
  protein: number
  p: number
  l: number
  g: number
}

const sections = [
  { value: 'suppliers', label: 'Nhà cung cấp' },
  { value: 'receiving', label: 'Tiếp nhận thực phẩm' },
  { value: 'nutrition', label: 'Chuẩn dinh dưỡng' },
] as const

const supplierSeed: Supplier[] = [
  { id: 's1', name: 'Thực phẩm An Phú', category: 'Rau củ', items: 'Cải ngọt, rau muống', source: 'Nông trại An Phú', contact: 'Nguyễn Văn An', phone: '090 123 4567', area: 'Củ Chi, TP. Hồ Chí Minh', status: 'ACTIVE' },
  { id: 's2', name: 'Thực phẩm Minh Tâm', category: 'Thịt, cá', items: 'Thịt gà, cá basa', source: 'Cơ sở sơ chế Minh Tâm', contact: 'Trần Thu Hà', phone: '090 234 5678', area: 'Bình Chánh, TP. Hồ Chí Minh', status: 'ACTIVE' },
  { id: 's3', name: 'Gạo Hương Lúa', category: 'Gạo, ngũ cốc', items: 'Gạo tẻ', source: 'Hợp tác xã lúa gạo Hương Lúa', contact: 'Lê Minh Phúc', phone: '090 345 6789', area: 'Long An', status: 'ACTIVE' },
  { id: 's4', name: 'Sữa học đường Việt', category: 'Sữa', items: 'Sữa tươi 180 ml', source: 'Nhà máy sữa Việt', contact: 'Phạm Ngọc Lan', phone: '090 456 7890', area: 'TP. Hồ Chí Minh', status: 'PAUSED' },
]

const receiptSeed: Receipt[] = [
  { id: 'r1', ticket: 'PN-20261119-01', date: '2026-11-19', item: 'Cải ngọt', category: 'Rau củ', supplier: 'Thực phẩm An Phú', plannedQuantity: 18, receivedQuantity: null, unit: 'kg', lot: '', status: 'PENDING', note: '' },
  { id: 'r2', ticket: 'PN-20261119-02', date: '2026-11-19', item: 'Thịt gà', category: 'Thịt, cá', supplier: 'Thực phẩm Minh Tâm', plannedQuantity: 12, receivedQuantity: 11.8, unit: 'kg', lot: 'MT-1911-02', status: 'WAITING_SIGNATURE', note: 'Bao gói nguyên vẹn' },
  { id: 'r3', ticket: 'PN-20261119-03', date: '2026-11-19', item: 'Sữa tươi', category: 'Sữa', supplier: 'Sữa học đường Việt', plannedQuantity: 120, receivedQuantity: 120, unit: 'hộp', lot: 'SH-1911-A', status: 'REVIEW', note: 'Cần kiểm tra hạn sử dụng' },
  { id: 'r4', ticket: 'PN-20261119-04', date: '2026-11-19', item: 'Gạo tẻ', category: 'Gạo, ngũ cốc', supplier: 'Gạo Hương Lúa', plannedQuantity: 25, receivedQuantity: 25, unit: 'kg', lot: 'HL-1811-06', status: 'WAITING_SIGNATURE', note: '' },
]

const nutritionSeed: NutritionStandard[] = [
  { group: 'Nhà trẻ', ages: '24–36 tháng', kcal: 650, protein: 20, p: 15, l: 30, g: 55 },
  { group: 'Mẫu giáo', ages: '3–5 tuổi', kcal: 700, protein: 23, p: 15, l: 30, g: 55 },
  { group: 'Tiểu học', ages: '6–10 tuổi', kcal: 800, protein: 28, p: 15, l: 30, g: 55 },
]

const receiptStatus: Record<ReceiptStatus, string> = {
  PENDING: 'Chờ kiểm phẩm', WAITING_SIGNATURE: 'Đạt · chờ ký phiếu', REVIEW: 'Cần xử lý', REJECTED: 'Không đạt',
}

function statusClass(status: ReceiptStatus) {
  const name = status === 'WAITING_SIGNATURE' ? 'waiting' : status.toLowerCase()
  return `kitchen-status kitchen-status-${name}`
}

export function KitchenPlanningPage() {
  const [section, setSection] = useState<KitchenSection>('suppliers')

  return <section className="kitchen-page">
    <div className="eyebrow">QUẢN LÝ NHÀ BẾP</div>
    <h1>Thực phẩm & dinh dưỡng</h1>
    <p className="lead">Theo dõi nhà cung cấp, tình trạng tiếp nhận thực phẩm và chuẩn dinh dưỡng theo nhóm tuổi.</p>
    <p className="kitchen-demo-note"><CircleAlert size={17} /> Bản xem trước giao diện · dữ liệu minh họa, thay đổi chỉ nằm trong phiên này.</p>
    <SectionSwitcher label="Nội dung quản lý" value={section} onChange={setSection} options={[...sections]} />
    {section === 'suppliers' && <SuppliersSection />}
    {section === 'receiving' && <ReceivingSection />}
    {section === 'nutrition' && <NutritionSection />}
  </section>
}

function SuppliersSection() {
  const [suppliers, setSuppliers] = useState(supplierSeed)
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState<'ALL' | SupplierStatus>('ALL')
  const [modalOpen, setModalOpen] = useState(false)
  const [editing, setEditing] = useState<Supplier | null>(null)
  const activeCount = suppliers.filter(item => item.status === 'ACTIVE').length
  const filtered = suppliers.filter(item => {
    const matchesSearch = `${item.name} ${item.category} ${item.items} ${item.source} ${item.contact}`.toLocaleLowerCase('vi').includes(search.trim().toLocaleLowerCase('vi'))
    return matchesSearch && (status === 'ALL' || item.status === status)
  })

  function openCreate() { setEditing(null); setModalOpen(true) }
  function openEdit(item: Supplier) { setEditing(item); setModalOpen(true) }
  function saveSupplier(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    const value: Supplier = {
      id: editing?.id ?? `s-${Date.now()}`,
      name: String(data.get('name') ?? '').trim(),
      category: String(data.get('category') ?? ''),
      items: String(data.get('items') ?? '').trim(),
      source: String(data.get('source') ?? '').trim(),
      contact: String(data.get('contact') ?? '').trim(),
      phone: String(data.get('phone') ?? '').trim(),
      area: String(data.get('area') ?? '').trim(),
      status: String(data.get('status') ?? 'ACTIVE') as SupplierStatus,
    }
    setSuppliers(previous => editing ? previous.map(item => item.id === editing.id ? value : item) : [value, ...previous])
    setModalOpen(false)
    setEditing(null)
  }

  return <>
    <section className="stats kitchen-stats" aria-label="Tổng quan nhà cung cấp">
      <div><span>Nhà cung cấp</span><strong>{suppliers.length}</strong><small>Trong danh mục minh họa</small></div>
      <div><span>Đang hợp tác</span><strong>{activeCount}</strong><small>Có thể chọn khi tiếp nhận</small></div>
      <div><span>Nhóm thực phẩm</span><strong>{new Set(suppliers.map(item => item.category)).size}</strong><small>Rau củ, thịt cá, ngũ cốc…</small></div>
    </section>
    <section className="panel kitchen-panel">
      <div className="panel-head kitchen-panel-head">
        <div><h2>Danh mục nhà cung cấp</h2><p>Ghi nhận đơn vị cung cấp trực tiếp và nguồn thực phẩm để truy xuất.</p></div>
        <button type="button" className="button primary" onClick={openCreate}><Plus size={17} /> Thêm nhà cung cấp</button>
      </div>
      <div className="list-toolbar kitchen-toolbar">
        <label className="field kitchen-search"><span>Tìm nhà cung cấp</span><span className="kitchen-input-icon"><Search size={16} /><input value={search} onChange={event => setSearch(event.target.value)} placeholder="Đơn vị, mặt hàng, nguồn hoặc liên hệ" /></span></label>
        <label className="field"><span>Tình trạng hợp tác</span><select value={status} onChange={event => setStatus(event.target.value as 'ALL' | SupplierStatus)}><option value="ALL">Tất cả</option><option value="ACTIVE">Đang hợp tác</option><option value="PAUSED">Tạm ngưng</option></select></label>
      </div>
      <div className="table-wrap"><ResponsiveTable aria-label="Danh mục nhà cung cấp">
        <thead><tr><th>Đơn vị cung cấp trực tiếp</th><th>Nhóm / mặt hàng</th><th>Nguồn thực phẩm</th><th>Khu vực nguồn</th><th>Người liên hệ</th><th>Tình trạng</th><th>Thao tác</th></tr></thead>
        <tbody>{filtered.map(item => <tr key={item.id}>
          <td><strong>{item.name}</strong><small>{item.phone}</small></td><td><strong>{item.category}</strong><small>{item.items}</small></td><td>{item.source}</td><td>{item.area}</td><td>{item.contact}</td>
          <td><span className={`kitchen-status ${item.status === 'ACTIVE' ? 'kitchen-status-passed' : 'kitchen-status-paused'}`}>{item.status === 'ACTIVE' ? 'Đang hợp tác' : 'Tạm ngưng'}</span></td>
          <td><button type="button" className="button secondary kitchen-action" onClick={() => openEdit(item)}><Pencil size={15} /> Cập nhật</button></td>
        </tr>)}{!filtered.length && <tr><td colSpan={7} className="empty compact">Không có nhà cung cấp phù hợp.</td></tr>}</tbody>
      </ResponsiveTable></div>
    </section>
    {modalOpen && <Modal title={editing ? 'Cập nhật nguồn cung' : 'Thêm nguồn cung'} description="Chỉ ghi nhận đơn vị cung cấp trực tiếp và thông tin truy xuất nguồn thực phẩm." onClose={() => setModalOpen(false)}>
      <form className="workflow-form" onSubmit={saveSupplier} key={editing?.id ?? 'new-supplier'}>
        <div className="form-grid">
          <label className="field">Đơn vị cung cấp trực tiếp<input name="name" required maxLength={120} defaultValue={editing?.name ?? ''} /></label>
          <label className="field">Nhóm thực phẩm<select name="category" defaultValue={editing?.category ?? 'Rau củ'}><option>Rau củ</option><option>Thịt, cá</option><option>Gạo, ngũ cốc</option><option>Sữa</option><option>Gia vị</option><option>Khác</option></select></label>
          <label className="field">Mặt hàng cung ứng<input name="items" required maxLength={240} placeholder="Ví dụ: cải ngọt, rau muống" defaultValue={editing?.items ?? ''} /></label>
          <label className="field">Nguồn thực phẩm ngay trước trường<input name="source" required maxLength={160} placeholder="Nông trại, nhà sản xuất hoặc cơ sở sơ chế" defaultValue={editing?.source ?? ''} /></label>
          <label className="field">Người liên hệ<input name="contact" maxLength={100} defaultValue={editing?.contact ?? ''} /></label>
          <label className="field">Số điện thoại<input name="phone" type="tel" maxLength={30} defaultValue={editing?.phone ?? ''} /></label>
          <label className="field">Khu vực nguồn<input name="area" maxLength={120} defaultValue={editing?.area ?? ''} /></label>
          <label className="field">Tình trạng<select name="status" defaultValue={editing?.status ?? 'ACTIVE'}><option value="ACTIVE">Đang hợp tác</option><option value="PAUSED">Tạm ngưng</option></select></label>
        </div>
        <div className="form-actions"><button type="button" className="button secondary" onClick={() => setModalOpen(false)}>Đóng</button><button type="submit" className="button primary">{editing ? 'Lưu thông tin' : 'Thêm nguồn cung'}</button></div>
      </form>
    </Modal>}
  </>
}

function ReceivingSection() {
  const [rows, setRows] = useState(receiptSeed)
  const [date, setDate] = useState('2026-11-19')
  const [selected, setSelected] = useState<Receipt | null>(null)
  const dayRows = rows.filter(item => item.date === date)
  const pendingCount = dayRows.filter(item => item.status === 'PENDING').length
  const reviewCount = dayRows.filter(item => item.status === 'REVIEW').length
  const waitingSignatureCount = dayRows.filter(item => item.status === 'WAITING_SIGNATURE').length

  function saveInspection(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selected) return
    const data = new FormData(event.currentTarget)
    const received = Number(data.get('receivedQuantity'))
    setRows(previous => previous.map(item => item.id === selected.id ? {
      ...item,
      receivedQuantity: Number.isFinite(received) ? received : null,
      lot: String(data.get('lot') ?? '').trim(),
      status: String(data.get('status') ?? 'REVIEW') as ReceiptStatus,
      note: String(data.get('note') ?? '').trim(),
      checks: {
        appearance: data.has('visual'),
        label: data.has('expiry'),
        temperature: data.has('temperature'),
      },
    } : item))
    setSelected(null)
  }

  return <>
    <section className="stats kitchen-stats" aria-label="Tình hình kiểm phẩm">
      <div><span>Phiếu trong ngày</span><strong>{dayRows.length}</strong><small>Ngày {schoolDate(date)}</small></div>
      <div><span>Đạt, chờ ký phiếu</span><strong>{waitingSignatureCount}</strong><small>Chưa ghi nhận hoàn tất</small></div>
      <div><span>Cần kiểm phẩm / xử lý</span><strong>{pendingCount + reviewCount}</strong><small>{pendingCount} chờ kiểm phẩm · {reviewCount} cần xử lý</small></div>
    </section>
    <section className="panel kitchen-panel">
      <div className="panel-head kitchen-panel-head">
        <div><h2>Phiếu tiếp nhận thực phẩm</h2><p>Ghi nhận thực nhận và kiểm phẩm trên từng phiếu; kết quả đạt chuyển sang chờ ký.</p></div>
        <span className="kitchen-demo-chip"><ClipboardCheck size={16} /> Bản xem trước phiếu</span>
      </div>
      <div className="list-toolbar kitchen-toolbar">
        <label className="field"><span>Ngày tiếp nhận</span><DateInput value={date} onChange={setDate} /></label>
      </div>
      <div className="table-wrap"><ResponsiveTable aria-label="Danh sách tiếp nhận thực phẩm">
        <thead><tr><th>Mã phiếu</th><th>Thực phẩm</th><th>Đơn vị cung cấp</th><th>Dự kiến</th><th>Thực nhận</th><th>Lô / hạn dùng</th><th>Trạng thái phiếu</th><th>Thao tác</th></tr></thead>
        <tbody>{dayRows.map(item => <tr key={item.id}>
          <td>{item.ticket}</td><td><strong>{item.item}</strong><small>{item.category}</small></td><td>{item.supplier}</td><td>{item.plannedQuantity} {item.unit}</td>
          <td>{item.receivedQuantity === null ? 'Chưa ghi nhận' : `${item.receivedQuantity} ${item.unit}`}</td><td>{item.lot || 'Chưa ghi nhận'}</td>
          <td><span className={statusClass(item.status)}>{receiptStatus[item.status]}</span>{item.note && <small>{item.note}</small>}</td>
          <td><button type="button" className="button secondary kitchen-action" onClick={() => setSelected(item)}>{item.status === 'PENDING' ? 'Ghi nhận' : 'Cập nhật'}</button></td>
        </tr>)}{!dayRows.length && <tr><td colSpan={8} className="empty compact">Không có phiếu tiếp nhận trong ngày này.</td></tr>}</tbody>
      </ResponsiveTable></div>
    </section>
    {selected && <Modal wide title={`Ghi nhận kiểm phẩm · ${selected.item}`} description={`Phiếu ${selected.ticket} · ${selected.supplier} · dự kiến ${selected.plannedQuantity} ${selected.unit}`} onClose={() => setSelected(null)}>
      <form className="workflow-form" onSubmit={saveInspection} key={selected.id}>
        <div className="form-grid">
          <label className="field">Số lượng thực nhận<input name="receivedQuantity" type="number" min="0" step="0.1" required defaultValue={selected.receivedQuantity ?? selected.plannedQuantity} /></label>
          <label className="field">Mã lô / ngày dùng tốt nhất<input name="lot" maxLength={80} placeholder="Nhập mã lô hoặc hạn dùng" defaultValue={selected.lot} /></label>
          <label className="field">Kết quả kiểm phẩm<select name="status" required defaultValue={selected.status === 'PENDING' ? '' : selected.status}><option value="" disabled>Chọn kết quả kiểm phẩm</option><option value="WAITING_SIGNATURE">Đạt · chờ ký phiếu</option><option value="REVIEW">Cần xử lý thêm</option><option value="REJECTED">Không đạt</option></select></label>
        <label className="field kitchen-file-field">Ảnh minh chứng<input type="file" accept="image/*" /><small>Chọn tệp để minh họa thao tác; tệp chưa được tải lên hệ thống.</small></label>
        </div>
        <fieldset className="kitchen-checklist"><legend>Danh sách kiểm tra</legend><label><input type="checkbox" name="visual" defaultChecked={selected.checks?.appearance ?? selected.status === 'WAITING_SIGNATURE'} /> Bao gói và cảm quan đạt yêu cầu</label><label><input type="checkbox" name="expiry" defaultChecked={selected.checks?.label ?? selected.status === 'WAITING_SIGNATURE'} /> Nhãn và hạn dùng rõ ràng</label><label><input type="checkbox" name="temperature" defaultChecked={selected.checks?.temperature ?? selected.status === 'WAITING_SIGNATURE'} /> Nhiệt độ bảo quản phù hợp</label></fieldset>
        <p className="kitchen-form-hint">Phiếu đạt kiểm phẩm sẽ ở trạng thái chờ ký. Màn hình mẫu chưa ghi nhận chữ ký.</p>
        <label className="field">Ghi chú<textarea name="note" maxLength={500} defaultValue={selected.note} placeholder="Ghi nhận tình trạng hoặc nội dung cần xử lý" /></label>
        <div className="form-actions"><button type="button" className="button secondary" onClick={() => setSelected(null)}>Đóng</button><button type="submit" className="button primary"><Check size={16} /> Lưu kết quả kiểm phẩm</button></div>
      </form>
    </Modal>}
  </>
}

function NutritionSection() {
  const [standards, setStandards] = useState(nutritionSeed)
  const [group, setGroup] = useState(nutritionSeed[0].group)
  const [editing, setEditing] = useState<NutritionStandard | null>(null)
  const [ratioError, setRatioError] = useState('')
  const selected = standards.find(item => item.group === group) ?? standards[0]

  function saveStandard(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!editing) return
    const data = new FormData(event.currentTarget)
    const p = Number(data.get('p'))
    const l = Number(data.get('l'))
    const g = Number(data.get('g'))
    if (Math.abs(p + l + g - 100) > 0.001) {
      setRatioError('Tổng tỷ lệ P‑L‑G cần bằng 100%.')
      return
    }
    const updated: NutritionStandard = {
      ...editing,
      kcal: Number(data.get('kcal')),
      protein: Number(data.get('protein')),
      p,
      l,
      g,
    }
    setRatioError('')
    setStandards(previous => previous.map(item => item.group === updated.group ? updated : item))
    setEditing(null)
  }

  return <>
    <section className="stats kitchen-stats" aria-label="Chuẩn dinh dưỡng">
      <div><span>Nhóm tuổi</span><strong>{standards.length}</strong><small>Giá trị mẫu để thiết kế màn hình</small></div>
      <div><span>Thông số theo dõi</span><strong>5</strong><small>Năng lượng, đạm và tỷ lệ P‑L‑G</small></div>
      <div><span>Chu kỳ áp dụng</span><strong>Ngày</strong><small>Định mức tính trên một trẻ</small></div>
    </section>
    <section className="panel kitchen-panel">
      <div className="panel-head kitchen-panel-head">
        <div><h2>Chuẩn dinh dưỡng theo nhóm tuổi</h2><p>Bộ chuẩn và nguồn chính thức cần được xác nhận trước khi áp dụng.</p></div>
        <label className="field kitchen-group-select"><span>Nhóm tuổi</span><select value={group} onChange={event => setGroup(event.target.value)}>{standards.map(item => <option key={item.group}>{item.group}</option>)}</select></label>
      </div>
      <div className="kitchen-standard-summary">
        <div><span>Nhóm đang xem</span><strong>{selected.group}</strong><small>{selected.ages}</small></div>
        <div><span>Năng lượng</span><strong>{selected.kcal} <small>kcal/ngày</small></strong></div>
        <div><span>Protein</span><strong>{selected.protein} <small>g/ngày</small></strong></div>
        <div><span>Tỷ lệ P‑L‑G</span><strong>{selected.p} · {selected.l} · {selected.g}<small>%</small></strong></div>
      </div>
      <div className="kitchen-standard-table">
        <h3>Các nhóm tuổi</h3>
        <div className="table-wrap"><ResponsiveTable aria-label="Chuẩn dinh dưỡng theo nhóm tuổi">
          <thead><tr><th>Nhóm tuổi</th><th>Độ tuổi</th><th>Năng lượng</th><th>Protein</th><th>Tỷ lệ P‑L‑G</th><th>Trạng thái</th><th>Thao tác</th></tr></thead>
          <tbody>{standards.map(item => <tr key={item.group}>
            <td><strong>{item.group}</strong></td><td>{item.ages}</td><td>{item.kcal} kcal/ngày</td><td>{item.protein} g/ngày</td>
            <td>{item.p} : {item.l} : {item.g}</td><td><span className="kitchen-status kitchen-status-review">Số liệu minh họa</span></td>
            <td><button type="button" className="button secondary kitchen-action" onClick={() => setEditing(item)}><Pencil size={15} /> Điều chỉnh</button></td>
          </tr>)}</tbody>
        </ResponsiveTable></div>
      </div>
    </section>
    {editing && <Modal title={`Điều chỉnh chuẩn · ${editing.group}`} description="Các giá trị đang là dữ liệu minh họa, chưa phải khuyến nghị dinh dưỡng chính thức." onClose={() => { setEditing(null); setRatioError('') }}>
      <form className="workflow-form" onSubmit={saveStandard} key={editing.group}>
        <div className="form-grid">
          <label className="field">Năng lượng (kcal/trẻ/ngày)<input name="kcal" type="number" min="0" required defaultValue={editing.kcal} /></label>
          <label className="field">Protein (g/trẻ/ngày)<input name="protein" type="number" min="0" step="0.1" required defaultValue={editing.protein} /></label>
        </div>
        <fieldset className="kitchen-checklist kitchen-macro-fields"><legend>Tỷ lệ năng lượng P‑L‑G (%)</legend>
          <label className="field">P · Protein<input name="p" type="number" min="0" max="100" required defaultValue={editing.p} /></label>
          <label className="field">L · Lipid<input name="l" type="number" min="0" max="100" required defaultValue={editing.l} /></label>
          <label className="field">G · Glucid<input name="g" type="number" min="0" max="100" required defaultValue={editing.g} /></label>
        </fieldset>
        <p className={`kitchen-form-hint${ratioError ? ' kitchen-form-error' : ''}`} role={ratioError ? 'alert' : undefined}>{ratioError || 'Tổng tỷ lệ P‑L‑G cần bằng 100%. Đây là bản xem trước giao diện; chuẩn chính thức sẽ được nối sau.'}</p>
        <div className="form-actions"><button type="button" className="button secondary" onClick={() => { setEditing(null); setRatioError('') }}>Đóng</button><button type="submit" className="button primary">Lưu thay đổi mẫu</button></div>
      </form>
    </Modal>}
  </>
}
