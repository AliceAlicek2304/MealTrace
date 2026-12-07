import { ClipboardCheck, FileText, History } from 'lucide-react'
import { DetailValues } from '../../components/DetailValues'
import { schoolDateTime } from '../../lib/schoolTime'

type AuditRecord = Record<string, unknown>

const actionLabels: Record<string, string> = {
  'portion.settle': 'Chốt số suất ăn',
  'kitchen.settlement.acknowledge': 'Xác nhận đã nhận bản chốt',
}

const entityLabels: Record<string, string> = {
  PortionSettlement: 'Bản chốt số suất',
  SettlementAcknowledgement: 'Xác nhận của bếp',
  Student: 'Hồ sơ trẻ',
  ParentLink: 'Liên kết phụ huynh',
  MealDay: 'Phiên ăn',
  Serving: 'Hồ sơ phục vụ',
  MonthlyReport: 'Báo cáo tháng',
}

const auditFields = new Set([
  'id',
  'source',
  'occurredAt',
  'actor',
  'action',
  'entityType',
  'entityId',
  'reason',
  'before',
  'after',
  'correlationId',
])

function asRecord(value: unknown): AuditRecord {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? (value as AuditRecord)
    : {}
}

function text(value: unknown): string {
  return typeof value === 'string' || typeof value === 'number'
    ? String(value)
    : ''
}

function entityLabel(value: unknown): string {
  const raw = text(value)
  return entityLabels[raw] ?? (raw.replace(/([a-z])([A-Z])/g, '$1 $2') || 'Hồ sơ')
}

function Fact({ label, value }: Readonly<{ label: string; value: string }>) {
  return (
    <div className="audit-detail-fact">
      <span>{label}</span>
      <strong>{value || 'Chưa có thông tin'}</strong>
    </div>
  )
}

export function AuditDetail({ value }: Readonly<{ value: unknown }>) {
  const record = asRecord(value)
  const actor = asRecord(record.actor)
  const action = text(record.action)
  const entityType = text(record.entityType)
  const entityId = text(record.entityId)
  const occurredAt = text(record.occurredAt)
  const reason = text(record.reason)
  const before = record.before
  const after = record.after
  const additional = Object.fromEntries(
    Object.entries(record).filter(([key]) => !auditFields.has(key)),
  )

  return (
    <div className="audit-detail">
      <section className="audit-detail-summary">
        <span className="audit-detail-icon" aria-hidden="true">
          <History size={22} />
        </span>
        <div>
          <span className="audit-detail-eyebrow">LỊCH SỬ XỬ LÝ</span>
          <h3>{actionLabels[action] ?? 'Cập nhật hồ sơ'}</h3>
          <p>{entityLabel(entityType)}</p>
        </div>
      </section>

      <section className="audit-detail-facts" aria-label="Thông tin xử lý">
        <Fact
          label="Thao tác"
          value={actionLabels[action] ?? 'Cập nhật hồ sơ'}
        />
        <Fact label="Loại hồ sơ" value={entityLabel(entityType)} />
        <Fact
          label="Người thực hiện"
          value={text(actor.name) || 'Chưa ghi nhận'}
        />
        <Fact
          label="Thời điểm"
          value={occurredAt ? schoolDateTime(occurredAt) : ''}
        />
      </section>

      <section className="audit-detail-record">
        <span className="audit-detail-record-icon" aria-hidden="true">
          <FileText size={18} />
        </span>
        <div>
          <span>Mã hồ sơ</span>
          <code>{entityId || 'Chưa có mã hồ sơ'}</code>
        </div>
      </section>

      {reason && (
        <section className="audit-detail-reason">
          <strong>Lý do xử lý</strong>
          <p>{reason}</p>
        </section>
      )}

      {(before !== null && before !== undefined ||
        after !== null && after !== undefined) && (
        <section className="audit-detail-changes">
          <div className="audit-detail-section-heading">
            <ClipboardCheck size={18} aria-hidden="true" />
            <h3>Nội dung thay đổi</h3>
          </div>
          <div className="audit-detail-change-grid">
            <article>
              <h4>Trước xử lý</h4>
              {before === null || before === undefined ? (
                <p className="audit-detail-empty">Không có dữ liệu trước đó.</p>
              ) : (
                <DetailValues value={before} />
              )}
            </article>
            <article>
              <h4>Sau xử lý</h4>
              {after === null || after === undefined ? (
                <p className="audit-detail-empty">Không có dữ liệu sau xử lý.</p>
              ) : (
                <DetailValues value={after} />
              )}
            </article>
          </div>
        </section>
      )}

      {Object.keys(additional).length > 0 && (
        <section className="audit-detail-additional">
          <h3>Thông tin bổ sung</h3>
          <DetailValues value={additional} />
        </section>
      )}

      <details className="audit-detail-technical">
        <summary>Thông tin kỹ thuật</summary>
        <dl>
          <div>
            <dt>Mã sự kiện</dt>
            <dd>{text(record.id) || 'Chưa có'}</dd>
          </div>
          <div>
            <dt>Nguồn ghi nhận</dt>
            <dd>{text(record.source) || 'Chưa có'}</dd>
          </div>
          <div>
            <dt>Mã thao tác</dt>
            <dd>{action || 'Chưa có'}</dd>
          </div>
          {text(record.correlationId) && (
            <div>
              <dt>Mã đối chiếu</dt>
              <dd>{text(record.correlationId)}</dd>
            </div>
          )}
        </dl>
      </details>
    </div>
  )
}
