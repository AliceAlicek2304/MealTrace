import { constants } from 'node:fs'
import { open, realpath } from 'node:fs/promises'
import { isAbsolute, relative, resolve, sep, win32 } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parseArgs } from 'node:util'
import { readTrx } from './trx.mjs'

export const DEFAULT_ALLOW_SKIPPED = [
  'MealTrace.Api.Tests.BackendBaselineTests.CaptureWorkflowPostgresBaseline',
]

export const DEFAULT_REQUIRE_PASSED = [
  'MealTrace.Api.Tests.ParentLinkTests.PostgreSqlApprovalRequiresSchoolReviewBeforeChildAccess',
  'MealTrace.Api.Tests.StudentImportTests.PostgreSqlImportsOnlyChildrenWithEnrollmentAndCannotReplay',
  'MealTrace.Api.Tests.KitchenSourceHttpTests.SimultaneousSourceCorrectionsFromTheSamePriorVersionCommitOnlyOne',
  'MealTrace.Api.Tests.PostgresConcurrencyTests.SimultaneousAbsencesAndSettlementsDoNotDuplicateRows',
  'MealTrace.Api.Tests.PortionAmendmentTests.ConcurrentApprovalsOfDifferentRequestsOnSameSourceHaveOneWinner',
  'MealTrace.Api.Tests.KitchenSettlementRegressionTests.PostgreSqlNewSettlementVersionMustRequireFreshKitchenAcknowledgement',
  'MealTrace.Api.Tests.ServingIntegrationTests.SplitAllocations_600And400_PersistAcrossScopeAndNewClient_Postgres',
  'MealTrace.Api.Tests.PhotoEvidenceTests.Acceptance1_UploadRetryOffsetClockSkewAndConcurrentRace_Postgres',
  'MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections',
  'MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope',
]

function isWithin(root, candidate) {
  const rel = relative(root, candidate)
  return rel !== '..' && !rel.startsWith(`..${sep}`) && !isAbsolute(rel)
}

export function evaluateCiTrx(records, options = {}) {
  const allowSkipped = new Set(options.allowSkipped ?? DEFAULT_ALLOW_SKIPPED)
  const requirePassed = options.requirePassed ?? DEFAULT_REQUIRE_PASSED
  const minPassed = options.minPassed ?? 0
  if (!Array.isArray(records) || records.length === 0) {
    throw new Error('TRX contains zero test results')
  }
  if (!Number.isSafeInteger(minPassed) || minPassed < 0) {
    throw new Error('minPassed must be a non-negative safe integer')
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
  if (passedCount < minPassed) {
    errors.push(`Passed CI test count ${passedCount} is below required minimum ${minPassed} (possible narrowed test filter)`)
  }
  const allowedSkippedCount = records.filter(row => row.status === 'SKIPPED' && allowSkipped.has(row.identity)).length
  return {
    ok: errors.length === 0,
    totalRows: records.length,
    passedCount,
    allowedSkippedCount,
    errors,
  }
}

export async function resolveTrustedTrxPath(target, trustedRoots) {
  if (!target || typeof target !== 'string' || target.trim().length === 0) {
    throw new Error('Set MEALTRACE_CI_TRX or pass --trx pointing to the generated backend.trx file')
  }
  for (const ch of target) {
    if (ch.charCodeAt(0) < 32) throw new Error('Invalid control character in TRX path')
  }
  if (target.split(/[\\/]/).includes('..')) {
    throw new Error('Parent directory traversal is not allowed in TRX path')
  }
  if (!Array.isArray(trustedRoots) || trustedRoots.length === 0) {
    throw new Error('At least one trusted root directory is required')
  }
  const canonicalRoots = []
  for (const root of trustedRoots) {
    if (typeof root === 'string' && root.trim().length > 0) {
      canonicalRoots.push(await realpath(resolve(root)))
    }
  }
  if (canonicalRoots.length === 0) throw new Error('No valid trusted root directory available')

  const resolved = resolve(canonicalRoots[0], target)
  const canonical = await realpath(resolved)
  const confined = canonicalRoots.some(root => canonical !== root && isWithin(root, canonical))
  if (!confined) {
    throw new Error('TRX path escapes trusted roots (working directory or RUNNER_TEMP)')
  }
  if (!canonical.toLowerCase().endsWith('.trx')) {
    throw new Error('TRX path must reference a .trx file')
  }
  return canonical
}

async function readTrustedTrxBytes(target, trustedRoots) {
  const canonical = await resolveTrustedTrxPath(target, trustedRoots)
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
      'min-passed': { type: 'string' },
      'allow-skip': { type: 'string', multiple: true },
      'require-passed': { type: 'string', multiple: true },
    },
  })
  const trustedRoots = [process.cwd()]
  if (process.env.RUNNER_TEMP && process.env.RUNNER_TEMP.trim().length > 0) {
    trustedRoots.push(process.env.RUNNER_TEMP)
  }

  const configuredTrx = process.env.MEALTRACE_CI_TRX
  if (configuredTrx && values.trx && resolve(process.cwd(), values.trx) !== resolve(process.cwd(), configuredTrx)) {
    throw new Error('--trx must match operator-configured MEALTRACE_CI_TRX')
  }
  const target = configuredTrx ?? values.trx
  if (!configuredTrx && values.trx && (isAbsolute(values.trx) || win32.isAbsolute(values.trx))) {
    const canonical = await resolveTrustedTrxPath(values.trx, trustedRoots)
    if (!isWithin(await realpath(process.cwd()), canonical) &&
        !(process.env.RUNNER_TEMP && isWithin(await realpath(process.env.RUNNER_TEMP), canonical))) {
      throw new Error('Absolute --trx path escapes trusted roots')
    }
  }

  let minPassed = 0
  if (values['min-passed'] !== undefined) {
    if (!/^\d+$/.test(values['min-passed'])) throw new Error('Invalid --min-passed value')
    minPassed = Number(values['min-passed'])
  }

  const bytes = await readTrustedTrxBytes(target, trustedRoots)
  const xml = new TextDecoder('utf-8', { fatal: true }).decode(bytes)
  const records = readTrx(xml)
  const summary = evaluateCiTrx(records, {
    allowSkipped: values['allow-skip']?.length ? values['allow-skip'] : DEFAULT_ALLOW_SKIPPED,
    requirePassed: values['require-passed']?.length ? values['require-passed'] : DEFAULT_REQUIRE_PASSED,
    minPassed,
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
