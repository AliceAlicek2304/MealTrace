import { constants } from 'node:fs'
import { open, realpath } from 'node:fs/promises'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseArgs } from 'node:util'
import { readTrx } from './trx.mjs'

export const DEFAULT_ALLOW_SKIPPED = [
  'MealTrace.Api.Tests.BackendBaselineTests.CaptureWorkflowPostgresBaseline',
]

export const DEFAULT_REQUIRE_PASSED = [
  'MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections',
  'MealTrace.Api.Tests.PortionAmendmentTests.ConcurrentApprovalsOfDifferentRequestsOnSameSourceHaveOneWinner',
]

export function evaluateCiTrx(records, options = {}) {
  const allowSkipped = new Set(options.allowSkipped ?? DEFAULT_ALLOW_SKIPPED)
  const requirePassed = options.requirePassed ?? DEFAULT_REQUIRE_PASSED
  if (!Array.isArray(records) || records.length === 0) {
    throw new Error('TRX contains zero test results')
  }

  const byIdentity = new Map()
  const failed = []
  const blocked = []
  const unexpectedSkips = []

  for (const row of records) {
    if (!byIdentity.has(row.identity)) byIdentity.set(row.identity, [])
    byIdentity.get(row.identity).push(row.status)
    if (row.status === 'FAILED') failed.push(row.identity)
    else if (row.status === 'BLOCKED') blocked.push(row.identity)
    else if (row.status === 'SKIPPED' && !allowSkipped.has(row.identity)) {
      unexpectedSkips.push(row.identity)
    }
  }

  const errors = []
  if (failed.length > 0) errors.push(`Failed CI tests: ${[...new Set(failed)].join(', ')}`)
  if (blocked.length > 0) errors.push(`Blocked/inconclusive CI tests: ${[...new Set(blocked)].join(', ')}`)
  if (unexpectedSkips.length > 0) {
    errors.push(`Unexpected skipped CI tests (possible PostgresFact skip): ${[...new Set(unexpectedSkips)].join(', ')}`)
  }
  const missingRequired = requirePassed.filter(id => {
    const outcomes = byIdentity.get(id) ?? []
    return outcomes.length === 0 || !outcomes.every(status => status === 'PASSED')
  })
  if (missingRequired.length > 0) {
    errors.push(`Missing or non-passing required PostgreSQL CI tests: ${missingRequired.join(', ')}`)
  }

  const passedCount = records.filter(row => row.status === 'PASSED').length
  const allowedSkippedCount = records.filter(row => row.status === 'SKIPPED' && allowSkipped.has(row.identity)).length
  return {
    ok: errors.length === 0,
    totalRows: records.length,
    passedCount,
    allowedSkippedCount,
    errors,
  }
}

async function readTrxBytes(trxPath) {
  const resolved = resolve(trxPath)
  const canonical = await realpath(resolved)
  const flags = constants.O_RDONLY | (constants.O_NOFOLLOW ?? 0) | (constants.O_NONBLOCK ?? 0)
  const file = await open(canonical, flags)
  try {
    const info = await file.stat()
    if (!info.isFile() || info.nlink !== 1) {
      throw new Error('TRX path must resolve to a regular, unshared file')
    }
    return await file.readFile()
  } finally {
    await file.close()
  }
}

async function main() {
  const { values } = parseArgs({
    options: {
      trx: { type: 'string' },
      'allow-skip': { type: 'string', multiple: true },
      'require-passed': { type: 'string', multiple: true },
    },
  })
  const configuredTrx = process.env.MEALTRACE_CI_TRX
  const target = configuredTrx ?? values.trx
  if (!target || target.trim().length === 0) {
    throw new Error('Set MEALTRACE_CI_TRX or pass --trx pointing to the generated backend.trx file')
  }
  if (!configuredTrx && target.split(/[\\/]/).includes('..')) {
    throw new Error('Relative parent traversal is not allowed in --trx')
  }
  const bytes = await readTrxBytes(target)
  const xml = new TextDecoder('utf-8', { fatal: true }).decode(bytes)
  const records = readTrx(xml)
  const summary = evaluateCiTrx(records, {
    allowSkipped: values['allow-skip']?.length ? values['allow-skip'] : DEFAULT_ALLOW_SKIPPED,
    requirePassed: values['require-passed']?.length ? values['require-passed'] : DEFAULT_REQUIRE_PASSED,
  })
  if (!summary.ok) {
    for (const error of summary.errors) console.error(`CI TRX gate failed: ${error}`)
    return 1
  }
  console.log(`CI TRX gate PASSED: ${summary.passedCount}/${summary.totalRows} passed, ${summary.allowedSkippedCount} allowlisted opt-in skip(s).`)
  return 0
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    process.exitCode = await main()
  } catch (error) {
    console.error(`CI TRX gate error: ${error.message}`)
    process.exitCode = 2
  }
}
