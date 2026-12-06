import { constants } from 'node:fs'
import { open, readdir, realpath } from 'node:fs/promises'
import { basename, isAbsolute, join, relative, resolve, sep } from 'node:path'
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

function samePath(left, right) {
  return process.platform === 'win32'
    ? left.toLowerCase() === right.toLowerCase()
    : left === right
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

async function walkTrustedPath(canonicalRoot, parts) {
  let current = canonicalRoot
  for (const part of parts) {
    if (part === '.') continue
    const entries = await readdir(current, { withFileTypes: true })
    const match = entries.find(entry =>
      process.platform === 'win32'
        ? entry.name.toLowerCase() === part.toLowerCase()
        : entry.name === part
    )
    if (!match) {
      const error = new Error('TRX file does not exist')
      error.code = 'ENOENT'
      throw error
    }
    current = await realpath(join(current, basename(match.name)))
    if (!isWithin(canonicalRoot, current)) {
      throw new Error('TRX path escapes trusted roots (working directory or RUNNER_TEMP)')
    }
  }
  if (samePath(current, canonicalRoot)) {
    throw new Error('TRX path escapes trusted roots (working directory or RUNNER_TEMP)')
  }
  return current
}

export async function resolveTrustedTrxPath(target, trustedRoots) {
  if (!target || typeof target !== 'string' || target.trim().length === 0) {
    throw new Error('Set MEALTRACE_CI_TRX or place backend.trx in the working directory')
  }
  for (const ch of target) {
    if (ch.codePointAt(0) < 32) throw new Error('Invalid control character in TRX path')
  }
  if (target.split(/[\\/]/).includes('..')) {
    throw new Error('Parent directory traversal is not allowed in TRX path')
  }
  if (!Array.isArray(trustedRoots) || trustedRoots.length === 0) {
    throw new Error('At least one trusted root directory is required')
  }
  const validRawRoots = trustedRoots
    .filter(root => typeof root === 'string' && root.trim().length > 0)
    .map(root => resolve(root))
  const rootPairs = []
  for (const rawRoot of validRawRoots) {
    try {
      rootPairs.push({ rawRoot, canonicalRoot: await realpath(rawRoot) })
    } catch (error) {
      if (error?.code === 'ENOENT' || error?.code === 'ENOTDIR') continue
      throw error
    }
  }
  if (rootPairs.length === 0) throw new Error('No valid trusted root directory available')

  const resolved = resolve(rootPairs[0].canonicalRoot, target)
  const matched = rootPairs.find(({ rawRoot, canonicalRoot }) =>
    (!samePath(resolved, canonicalRoot) && isWithin(canonicalRoot, resolved)) ||
    (!samePath(resolved, rawRoot) && isWithin(rawRoot, resolved))
  )
  if (!matched) {
    throw new Error('TRX path escapes trusted roots (working directory or RUNNER_TEMP)')
  }
  const baseRoot = isWithin(matched.canonicalRoot, resolved) ? matched.canonicalRoot : matched.rawRoot
  const parts = relative(baseRoot, resolved).split(sep).filter(Boolean)
  const canonical = await walkTrustedPath(matched.canonicalRoot, parts)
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

function parseMinPassed(raw) {
  if (raw === undefined) return 0
  if (!/^\d+$/.test(raw)) throw new Error('Invalid --min-passed value')
  return Number(raw)
}

function getTrustedRoots() {
  const roots = [process.cwd()]
  if (process.env.RUNNER_TEMP && process.env.RUNNER_TEMP.trim().length > 0) {
    roots.push(process.env.RUNNER_TEMP)
  }
  return roots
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
  // The operator's environment authorizes custom TRX files. CLI arguments may
  // select the approved file without granting access to a different one.
  const configuredTrx = process.env.MEALTRACE_CI_TRX?.trim() || ''
  const approvedTrx = resolve(process.cwd(), configuredTrx || 'backend.trx')
  if (values.trx && !samePath(resolve(process.cwd(), values.trx), approvedTrx)) {
    throw new Error('--trx must match backend.trx or the operator-configured MEALTRACE_CI_TRX')
  }

  const minPassed = parseMinPassed(values['min-passed'])
  const bytes = await readTrustedTrxBytes(approvedTrx, getTrustedRoots())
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
