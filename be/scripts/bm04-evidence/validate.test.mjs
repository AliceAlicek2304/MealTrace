import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { link, mkdir, mkdtemp, readFile, rename, rm, symlink, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'
import { markdown, validate } from './validate.mjs'
import { DEFAULT_REQUIRE_PASSED, evaluateCiTrx } from './ci-trx-gate.mjs'
import { readTrx } from './trx.mjs'

const here = new URL('./', import.meta.url)
const original = JSON.parse(await readFile(new URL('mapping.json', here), 'utf8'))
const cli = fileURLToPath(new URL('validate.mjs', here))
const ciGateCli = fileURLToPath(new URL('ci-trx-gate.mjs', here))
const trx = await readFile(new URL('fixtures/SAMPLE-backend.trx', here), 'utf8')
const releaseSha = '1'.repeat(40)
const otherSha = '2'.repeat(40)
const binding = { version: 1, releaseSha, sample: true }
const digest = text => createHash('sha256').update(text).digest('hex')
const caseStatus = (report, id) => report.cases.find(row => row.id === id).status
const directoryLink = process.platform === 'win32' ? 'junction' : 'dir'

async function workspace(t) {
  const directory = await mkdtemp(join(tmpdir(), 'mealtrace-bm04-'))
  t.after(() => rm(directory, { recursive: true, force: true }))
  const path = name => join(directory, name)
  const write = (name, value) => writeFile(path(name), typeof value === 'string' ? value : JSON.stringify(value))
  return { path, write, run: (options = {}) => validate({ releaseSha, sample: true, ...options }) }
}

async function addRun(ws, text, format, override = {}) {
  const job = override.job ?? 'backend'
  const path = `${job}-ci-results`
  const provenance = `${job}-provenance.json`
  await ws.write(path, text)
  await ws.write(provenance, { ...binding, job, runId: 'SAMPLE-1', runAttempt: 1,
    format, source: 'SAMPLE test run', artifactSha256: digest(text), ...override })
  return { path, provenance }
}

async function completeEvidence(ws) {
  const mapping = structuredClone(original)
  const results = []
  const entries = []
  const log = 'SAMPLE synthetic execution log for validator tests\n'
  const references = [{ path: 'sample.log', sha256: digest(log) }]
  for (const row of mapping.cases) {
    if (row.ci) {
      row.mappingState = 'confirmed'
      row.tests = [{ job: 'backend', identity: `SAMPLE.${row.id}`, ...(row.requiresPostgres ? { backing: 'postgres' } : {}) }]
      results.push({ identity: row.tests[0].identity, status: 'PASSED' })
    } else {
      entries.push({ id: row.id, kind: row.evidenceSource, status: 'PASSED', environment: 'staging',
        device: 'SAMPLE Android handset', observedBy: 'SAMPLE observer', details: 'SAMPLE case', references })
    }
  }
  for (const row of mapping.demos) {
    entries.push({ id: row.id, kind: 'demo', status: 'PASSED', environment: 'staging',
      observedBy: 'SAMPLE observer', details: 'SAMPLE demo', references })
  }
  const defects = { ...binding, complete: true, reviewedBy: 'SAMPLE reviewer', defects: [], references }
  const options = { manifestPath: ws.path('manifest.json'), mappingPath: ws.path('mapping.json') }
  const save = async () => {
    const run = await addRun(ws, JSON.stringify({ version: 1, results }), 'ci-results-v1')
    await ws.write('manifest.json', { ...binding, runs: [run], observations: 'observations.json', runtimeDefects: 'defects.json' })
    await ws.write('mapping.json', mapping)
    await ws.write('observations.json', { ...binding, entries })
    await ws.write('defects.json', defects)
    await ws.write('sample.log', log)
  }
  await save()
  return { options, mapping, results, entries, defects, save }
}

test('official inventory preserves all workflow counts, CI designations and demos', async () => {
  const report = await validate({ releaseSha })
  assert.deepEqual(report.ledger, { unique: 30, ci: 24, ciPassed: 0, passed: 0, failed: 0, skipped: 0, executed: 0 })
  assert.deepEqual(Object.keys(report.openByOwner).sort(), ['Bảo', 'Cường', 'Hùng', 'Nam', 'Đạt'].sort())
  assert.deepEqual(Object.values(Object.groupBy(report.cases, row => row.workflow))
    .map(rows => [rows.length, rows.filter(row => row.ci).length]), [[5, 4], [5, 4], [4, 3], [4, 4], [6, 4], [6, 5]])
  assert.equal(report.demos.length, 12)
  assert.equal(report.cases.filter(row => row.mappingState === 'unresolved').length, 22)
  assert.equal(report.decision, 'NO-GO')
  assert.equal(report.passRatePercent, null)
  assert.equal(caseStatus(report, 'W04-01'), 'MISSING')
  assert.equal(caseStatus(report, 'W01-01'), 'BLOCKED')
  assert.equal(caseStatus(report, 'W05-05'), 'MANUAL_DEVICE_REQUIRED')
})

test('rejects duplicate and missing inventory IDs', async t => {
  const ws = await workspace(t)
  const options = { mappingPath: ws.path('mapping.json') }
  const mapping = structuredClone(original)
  mapping.cases.push(mapping.cases[0])
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run(options), /Duplicate case ID W01-01/)
  mapping.cases = original.cases.slice(1)
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run(options), /Missing: W01-01/)
  mapping.cases = original.cases
  mapping.demos.pop()
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run(options), /Missing: DS-06b/)
})

test('rejects fewer than 24 designated CI cases', async t => {
  const ws = await workspace(t)
  const mapping = structuredClone(original)
  mapping.cases[0].ci = false
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /Fewer than 24/)
})

test('does not allow a mapping to remove a case from the main path', async t => {
  const ws = await workspace(t)
  const mapping = structuredClone(original)
  mapping.cases[0].mandatoryMainPath = false
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /Missing mandatory main path designation for W01-01/)
})

test('rejects a custom mapping that designates either physical device case for CI', async t => {
  const ws = await workspace(t)
  const mappingPath = ws.path('mapping.json')
  for (const id of ['W05-05', 'W05-06']) {
    const mapping = structuredClone(original)
    const row = mapping.cases.find(row => row.id === id)
    Object.assign(row, { ci: true, mappingState: 'confirmed', tests: [{ job: 'mobile', identity: `SAMPLE.${id}` }] })
    await ws.write('mapping.json', mapping)
    const result = spawnSync(process.execPath, [cli, '--sha', releaseSha, '--sample',
      '--mapping', mappingPath, '--out', ws.path('output')], { cwd: ws.path('.'), encoding: 'utf8' })
    assert.equal(result.status, 2, result.stderr)
    assert.match(result.stderr, new RegExp(`Invalid CI designation or evidence source for ${id}`))
  }
})

test('TRX skips never pass even if the runner emits notExecuted=0', async () => {
  const report = await validate({ releaseSha, sample: true,
    manifestPath: fileURLToPath(new URL('fixtures/SAMPLE-manifest.json', here)) })
  assert.deepEqual(report.errors, [])
  assert.equal(caseStatus(report, 'W04-01'), 'SKIPPED')
  assert.equal(caseStatus(report, 'W04-02'), 'VERIFIED')
  assert.equal(report.ledger.passed, 1)
  assert.equal(report.ledger.executed, 1)
  assert.deepEqual(report.ciRuns[0].runnerResults, { PASSED: 2, FAILED: 0, SKIPPED: 1, BLOCKED: 0 })
})

function trxWithAdditionalExecution(outcome, counter) {
  return trx.replace('outcome="NotExecuted"', `outcome="${outcome}"`)
    .replace('executed="2"', `executed="3" ${counter}="1"`)
}

test('TRX rejects a failed run summary when all rows passed', () => {
  const failedRun = trx.replace('outcome="NotExecuted"', 'outcome="Passed"')
    .replace('executed="2" passed="2"', 'executed="3" passed="3"')
    .replace('outcome="Completed"', 'outcome="Failed"')
  assert.throws(() => readTrx(failedRun), /summary outcome contradicts/)
})

test('TRX rejects a passed run summary with a skipped or blocked row', () => {
  for (const text of [trx, trxWithAdditionalExecution('Aborted', 'aborted')]) {
    assert.throws(() => readTrx(text.replace('outcome="Completed"', 'outcome="Passed"')), /summary outcome contradicts/)
  }
})

test('TRX counts error, timeout, aborted and inconclusive rows as executed', () => {
  for (const [outcome, status] of [['Error', 'FAILED'], ['Timeout', 'FAILED'], ['Aborted', 'BLOCKED'], ['Inconclusive', 'BLOCKED']]) {
    const text = trxWithAdditionalExecution(outcome, outcome.toLowerCase())
      .replace('outcome="Completed"', 'outcome="Failed"')
    assert.deepEqual(readTrx(text).map(row => row.status), ['PASSED', status, 'PASSED'])
    assert.throws(() => readTrx(text.replace('executed="3"', 'executed="2"')), /counter executed/)
  }
})

test('TRX accepts a leading UTF-8 BOM in direct text input', () => {
  assert.deepEqual(readTrx('\uFEFF' + trx), readTrx(trx))
})

test('TRX consumes quoted attributes, comments, CDATA and supported XML entities', () => {
  const xml = trx.replace('<?xml version="1.0" encoding="utf-8"?>',
    '<?xml version = \'1.0\' standalone="yes" ?>')
    .replace('className="MealTrace.', 'className="&#77;ealTrac&#x65;.')
    .replace('</TestRun>', `<Output note='> &quot; &apos; &amp; &lt; &gt;'>
      Escaped &amp; text<!-- comment --><![CDATA[<&literal;]]>
    </Output></TestRun>`)
  assert.deepEqual(readTrx(xml), readTrx(trx))
})

test('TRX rejects malformed or unsupported XML and trailing input', () => {
  for (const [xml, error] of [
    [trx.replace('version="1.0"', 'encoding="utf-8"'), /Invalid TRX XML declaration/],
    [trx.replace('?>', ' standalone="yes" encoding="utf-8"?>'), /Invalid TRX XML declaration/],
    ['\n' + trx, /Misplaced TRX XML declaration/],
    [trx.replace('<TestRun ', '<!DOCTYPE TestRun><TestRun '), /Malformed or unsupported TRX XML/],
    [trx.replace('<TestRun ', '<!--invalid -- comment--><TestRun '), /Malformed or unsupported TRX XML/],
    [trx.replace('name="SAMPLE synthetic run"', 'name="a"name="b"'), /Invalid TRX XML attribute/],
    [trx.replace('name="SAMPLE synthetic run"', 'name="a" name="b"'), /Invalid TRX XML attribute/],
    [trx.replace('name="SAMPLE synthetic run"', 'name="&unknown;"'), /Invalid TRX XML entity/],
    [trx.replace('name="SAMPLE synthetic run"', 'name="&#xD800;"'), /Invalid TRX XML entity/],
    [trx.replace('</TestRun>', '<Output>&unknown;</Output></TestRun>'), /Invalid TRX XML entity/],
    [trx.replace('</TestRun>', '<Output>\0</Output></TestRun>'), /Invalid TRX XML character/],
    [trx + '<', /Malformed or unsupported TRX XML/],
    [trx + 'trailing text', /Unexpected content outside TRX TestRun/],
    [trx + '<![CDATA[trailing]]>', /Malformed or unsupported TRX XML/],
  ]) {
    assert.throws(() => readTrx(xml), error)
  }
})

test('TRX parses long attributes and rejects long malformed markup and entities', async t => {
  const attributes = Array.from({ length: 4000 }, (_, index) => `a${index}="a>b"`).join(' ')
  const long = 'a'.repeat(200_000)
  const open = `<Output ${attributes} text="${long}`
  const withOutput = output => trx.replace('</TestRun>', `${output}</TestRun>`)
  assert.deepEqual(readTrx(withOutput(open + '"/>')), readTrx(trx))
  assert.throws(() => readTrx(withOutput(open)), /Invalid TRX XML attribute/)
  assert.throws(() => readTrx(withOutput('<!--' + long)), /Malformed or unsupported TRX XML/)

  const ws = await workspace(t)
  const run = await addRun(ws, withOutput(`<Output text="&${long}"/>`), 'trx')
  await ws.write('manifest.json', { ...binding, runs: [run] })
  const output = ws.path('output')
  const result = spawnSync(process.execPath, [cli, '--sha', releaseSha, '--sample',
    '--manifest', ws.path('manifest.json'), '--out', output], { cwd: ws.path('.'), encoding: 'utf8', timeout: 20_000 })
  assert.ifError(result.error)
  assert.equal(result.status, 2, result.stderr)
  const report = JSON.parse(await readFile(join(output, 'SAMPLE-bm04.json'), 'utf8'))
  assert.deepEqual(report.errors, ['CI run: Invalid TRX XML entity'])
  assert.equal(report.decision, 'NO-GO')
})

test('repeated/parameterized records count only once and a failed row cannot be hidden', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  const result = fixture.results[0]
  fixture.results.push({ ...result })
  await fixture.save()
  let report = await ws.run(fixture.options)
  assert.equal(report.ledger.ciPassed, 24)
  assert.equal(report.ciRuns[0].runnerResults.PASSED, 25)
  fixture.results.at(-1).status = 'FAILED'
  await fixture.save()
  report = await ws.run(fixture.options)
  assert.equal(caseStatus(report, 'W01-01'), 'FAILED')
  assert.equal(report.ledger.failed, 1)
  assert.equal(report.ledger.executed, 30)
})

test('rejects duplicate selected runs for the same CI job', async t => {
  const ws = await workspace(t)
  const run = await addRun(ws, trx, 'trx')
  await ws.write('manifest.json', { ...binding, runs: [run, run] })
  const report = await ws.run({ manifestPath: ws.path('manifest.json') })
  assert.match(report.errors.join(), /Multiple selected artifacts/)
  assert.equal(report.ledger.ciPassed, 0)
})

test('a mapped CI case stays open when one required test is missing or skipped', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  const identity = 'SAMPLE.additional'
  fixture.mapping.cases.find(row => row.id === 'W01-01').tests.push({ job: 'backend', identity })
  await fixture.save()
  let report = await ws.run(fixture.options)
  assert.equal(caseStatus(report, 'W01-01'), 'MISSING')
  assert.equal(report.decision, 'NO-GO')
  fixture.results.push({ identity, status: 'SKIPPED' })
  await fixture.save()
  report = await ws.run(fixture.options)
  assert.equal(caseStatus(report, 'W01-01'), 'SKIPPED')
  assert.equal(report.ledger.skipped, 1)
  assert.equal(report.decision, 'NO-GO')
})

test('accepts distinct backend, frontend and mobile artifacts and rejects shared digests', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  const row = fixture.mapping.cases.find(row => row.id === 'W01-01')
  row.tests.push({ job: 'frontend', identity: 'SAMPLE.web' }, { job: 'mobile', identity: 'SAMPLE.android' })
  await fixture.save()
  const adapter = identity => JSON.stringify({ version: 1, results: [{ identity, status: 'PASSED' }] })
  const manifest = JSON.parse(await readFile(fixture.options.manifestPath, 'utf8'))
  manifest.runs.push(await addRun(ws, adapter('SAMPLE.web'), 'ci-results-v1', { job: 'frontend' }))
  manifest.runs.push(await addRun(ws, adapter('SAMPLE.android'), 'ci-results-v1', { job: 'mobile' }))
  await ws.write('manifest.json', manifest)
  let report = await ws.run(fixture.options)
  assert.deepEqual(report.ciRuns.map(run => run.job), ['backend', 'frontend', 'mobile'])
  assert.equal(caseStatus(report, 'W01-01'), 'VERIFIED')
  assert.equal(report.decision, 'GO')

  await addRun(ws, adapter('SAMPLE.web'), 'ci-results-v1', { job: 'mobile' })
  report = await ws.run(fixture.options)
  assert.deepEqual(report.errors, ['CI run: Repeated CI artifact mobile-ci-results'])
  assert.deepEqual(report.ciRuns.map(run => run.job), ['backend', 'frontend'])
  assert.equal(caseStatus(report, 'W01-01'), 'MISSING')
  assert.equal(report.decision, 'NO-GO')
})

test('a candidate pass or an approximate test identity earns no case credit', async t => {
  const ws = await workspace(t)
  const unresolved = original.cases.find(row => row.id === 'W01-01')
  const confirmed = original.cases.find(row => row.id === 'W04-02')
  const results = [
    { identity: unresolved.tests[0].identity, status: 'PASSED' },
    { identity: confirmed.tests[0].identity + 'Suffix', status: 'PASSED' },
  ]
  const run = await addRun(ws, JSON.stringify({ version: 1, results }), 'ci-results-v1')
  await ws.write('manifest.json', { ...binding, runs: [run] })
  const report = await ws.run({ manifestPath: ws.path('manifest.json') })
  assert.deepEqual(report.errors, [])
  assert.equal(caseStatus(report, 'W01-01'), 'BLOCKED')
  assert.equal(caseStatus(report, 'W04-02'), 'MISSING')
  assert.equal(report.ledger.passed, 0)
})

test('rejects historical run SHA, invalid release SHA, and sample evidence in release mode', async t => {
  const ws = await workspace(t)
  const run = await addRun(ws, trx, 'trx', { releaseSha: otherSha })
  await ws.write('manifest.json', { ...binding, runs: [run] })
  const options = { manifestPath: ws.path('manifest.json') }
  const report = await ws.run(options)
  assert.match(report.errors.join(), /Release SHA mismatch/)
  assert.equal(report.ledger.ciPassed, 0)
  await assert.rejects(ws.run({ releaseSha: 'ce0ced2' }), /40-hex release SHA/)
  const release = await ws.run({ ...options, sample: false })
  assert.match(release.errors.join(), /sample marker/)
})

test('keeps missing manual, device and staging demo evidence open', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  for (const id of ['W05-05', 'W03-04', 'DS-05a']) fixture.entries.splice(fixture.entries.findIndex(row => row.id === id), 1)
  await fixture.save()
  const report = await ws.run(fixture.options)
  assert.equal(caseStatus(report, 'W05-05'), 'MANUAL_DEVICE_REQUIRED')
  assert.equal(caseStatus(report, 'W03-04'), 'MANUAL_DEVICE_REQUIRED')
  assert.equal(report.demo.main, 5)
  assert.equal(report.gates.allCasesExecuted, false)
  assert.equal(report.decision, 'NO-GO')
})

test('rejects success observations without actual references, or with changed bytes', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  fixture.entries.find(row => row.id === 'DS-05a').references = []
  await fixture.save()
  await ws.write('sample.log', 'different content')
  const report = await ws.run(fixture.options)
  assert.match(report.errors.join(), /DS-05a: Missing evidence references/)
  assert.match(report.errors.join(), /Evidence digest mismatch/)
  assert.equal(report.demo.main, 0)
  assert.equal(report.decision, 'NO-GO')
})

test('rejects invalid demo, physical device and CI case observations', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  fixture.entries.find(row => row.id === 'DS-05a').environment = 'local'
  const device = fixture.entries.find(row => row.id === 'W05-05')
  delete device.device
  fixture.entries.push({ ...device, id: 'W01-01', kind: 'ci' })
  await fixture.save()
  const report = await ws.run(fixture.options)
  assert.deepEqual(report.errors, [
    'W05-05: Missing physical Android device details',
    'DS-05a: Demo evidence must come from staging',
    'W01-01: Invalid observation or evidence source',
  ])
  assert.equal(report.decision, 'NO-GO')
})

test('rejects Windows drive-relative paths and path traversal', async t => {
  const ws = await workspace(t)
  for (const observations of [
    'C:outside.json', 'C:\\outside.json', '/outside.json', '\\outside.json', '\\\\server\\share\\outside.json',
    '../outside.json', '..\\outside.json', '.. /outside.json', 'nested/.. ./outside.json',
    'nested/file.json:stream', 'nested/NUL.txt', 'nested/outside\0.json', ws.path('observations.json'),
  ]) {
    await ws.write('manifest.json', { ...binding, runs: [], observations })
    const report = await ws.run({ manifestPath: ws.path('manifest.json') })
    assert.deepEqual(report.errors, ['Observations: Evidence paths must be relative to the manifest directory'])
    assert.equal(report.decision, 'NO-GO')
  }
})

test('confines all manifest paths and digest references when a directory link points outside', async t => {
  const ws = await workspace(t)
  const outside = await workspace(t)
  const fixture = await completeEvidence(ws)
  await completeEvidence(outside)
  await symlink(outside.path('.'), ws.path('redirected'), directoryLink)

  const manifest = JSON.parse(await readFile(fixture.options.manifestPath, 'utf8'))
  const run = manifest.runs[0]
  await ws.write('manifest.json', {
    ...manifest,
    runs: [{ ...run, provenance: 'redirected/' + run.provenance }, { ...run, path: 'redirected/' + run.path }],
    observations: 'redirected/observations.json',
    runtimeDefects: 'redirected/defects.json',
  })
  let report = await ws.run(fixture.options)
  const error = 'Evidence paths must be relative to the manifest directory'
  assert.deepEqual(report.errors, ['CI run', 'CI run', 'Observations', 'Runtime defects'].map(source => `${source}: ${error}`))
  assert.equal(report.ciRuns.length, 0)
  assert.equal(report.decision, 'NO-GO')

  const [entry] = fixture.entries
  const refs = [{ ...entry.references[0], path: 'redirected/sample.log' }]
  entry.references = refs
  fixture.defects.references = refs
  await fixture.save()
  report = await ws.run(fixture.options)
  assert.deepEqual(report.errors, [entry.id + ': ' + error, 'Runtime defects: ' + error])
  assert.equal(caseStatus(report, entry.id), 'MANUAL_DEVICE_REQUIRED')
  assert.equal(report.runtimeDefectStatus, 'BLOCKED')
  assert.equal(report.decision, 'NO-GO')
})

test('rejects a reference to a hard-linked file even when its digest matches', async t => {
  const ws = await workspace(t)
  const outside = await workspace(t)
  const fixture = await completeEvidence(ws)
  await rename(ws.path('sample.log'), outside.path('sample.log'))
  await link(outside.path('sample.log'), ws.path('sample.log'))
  const report = await ws.run(fixture.options)
  assert.ok(report.errors.every(error => error.endsWith('Evidence references must identify regular, unshared files')))
  assert.equal(report.gates.validInputs, false)
  assert.equal(report.decision, 'NO-GO')
})

test('accepts a nested in-root file through an in-root directory link and verifies its digest', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  await mkdir(ws.path('logs'))
  await symlink(ws.path('logs'), ws.path('linked-logs'), directoryLink)
  const filename = 'SAMPLE%2e%2e%2flog..txt'
  for (const row of [...fixture.entries, fixture.defects]) {
    row.references = [{ ...row.references[0], path: '.\\linked-logs/' + filename }]
  }
  await fixture.save()
  await rename(ws.path('sample.log'), ws.path('logs/' + filename))
  const report = await ws.run(fixture.options)
  assert.deepEqual(report.errors, [])
  assert.equal(report.decision, 'GO')
})

test('reports unreadable evidence references without exposing the resolved filesystem path', async t => {
  const ws = await workspace(t)
  await ws.write('manifest.json', { ...binding, runs: [], observations: 'missing/observations.json' })
  const report = await ws.run({ manifestPath: ws.path('manifest.json') })
  assert.deepEqual(report.errors, ['Observations: Unable to read referenced evidence file'])
  assert.equal(report.decision, 'NO-GO')
})

test('a failed mandatory case forces NO-GO even when the overall percentage passes', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  fixture.entries.find(row => row.id === 'W05-05').status = 'FAILED'
  await fixture.save()
  const report = await ws.run(fixture.options)
  assert.equal(report.ledger.passed, 29)
  assert.equal(report.gates.ci, true)
  assert.equal(report.gates.overall, true)
  assert.equal(report.gates.mandatoryMainPaths, false)
  assert.equal(report.decision, 'NO-GO')
})

test('28 of 30 passes produce NO-GO even when every other gate passes', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  for (const id of ['W01-05', 'W06-06']) fixture.entries.find(row => row.id === id).status = 'FAILED'
  await fixture.save()
  const report = await ws.run(fixture.options)
  assert.equal(report.ledger.passed, 28)
  assert.equal(report.ledger.executed, 30)
  assert.deepEqual(Object.keys(report.gates).filter(gate => !report.gates[gate]), ['overall'])
  assert.equal(report.decision, 'NO-GO')
})

test('requires a complete defect disposition and rejects open Critical/High defects', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  let manifest = JSON.parse(await readFile(fixture.options.manifestPath, 'utf8'))
  delete manifest.runtimeDefects
  await ws.write('manifest.json', manifest)
  let report = await ws.run(fixture.options)
  assert.equal(report.runtimeDefectStatus, 'BLOCKED')
  assert.equal(report.decision, 'NO-GO')

  fixture.defects.defects = [{ id: 'SAMPLE-RUNTIME', severity: 'HIGH', disposition: 'OPEN', details: 'SAMPLE only' }]
  await fixture.save()
  report = await ws.run(fixture.options)
  assert.equal(report.runtimeDefects.openHigh, 1)
  assert.equal(report.runtimeDefectStatus, 'FAILED')
  assert.equal(report.decision, 'NO-GO')
})

test('reports a known open Critical defect even when the disposition is incomplete', async t => {
  const ws = await workspace(t)
  const fixture = await completeEvidence(ws)
  fixture.defects.complete = false
  fixture.defects.defects = [{ id: 'SAMPLE-RUNTIME', severity: 'CRITICAL', disposition: 'OPEN', details: 'SAMPLE only' }]
  await fixture.save()
  const report = await ws.run(fixture.options)
  assert.equal(report.runtimeDefects.openCritical, 1)
  assert.equal(report.runtimeDefects.openHigh, 0)
  assert.equal(report.runtimeDefectStatus, 'BLOCKED')
  assert.match(markdown(report), /Runtime defects: BLOCKED \(1 open Critical, 0 open High\) \(complete release-SHA disposition required\)/)
  assert.equal(report.decision, 'NO-GO')
})

test('rejects missing and malformed input files and incorrect summary counts', async t => {
  const ws = await workspace(t)
  const options = { manifestPath: ws.path('manifest.json') }
  let report = await ws.run(options)
  assert.match(report.errors.join(), /ENOENT/)
  await ws.write('manifest.json', '{')
  report = await ws.run(options)
  assert.match(report.errors.join(), /Invalid JSON/)
  const run = await addRun(ws, '<TestRun>', 'trx')
  await ws.write('manifest.json', { ...binding, runs: [run], ledger: { passed: 30 }, demo: { main: 6 }, openCritical: 0 })
  report = await ws.run(options)
  assert.match(report.errors.join(), /Malformed or unsupported TRX XML/)
  assert.match(report.errors.join(), /Claimed ledger counts/)
  assert.match(report.errors.join(), /Claimed demo counts/)
  assert.match(report.errors.join(), /Claimed openCritical counts/)
  assert.equal(report.decision, 'NO-GO')
  assert.throws(() => readTrx(trx.replace('executed="2"', 'executed="3"')), /counter executed/)
  assert.throws(() => readTrx(trx.replace('total="3"', 'total="6"')), /counter total/)
  assert.throws(() => readTrx(trx.replace(' </Results>', ' </Wrong>')), /Unbalanced/)
  const failed = trx.replace('outcome="Passed"', 'outcome="Failed"').replace('passed="2" failed="0"', 'passed="1" failed="1"')
  assert.throws(() => readTrx(failed), /summary outcome contradicts/)
  assert.equal(readTrx(failed.replace('outcome="Completed"', 'outcome="Failed"'))[0].status, 'FAILED')
})

test('writes machine-readable and Markdown GO reports only for a complete synthetic pack', async t => {
  const ws = await workspace(t)
  const { options } = await completeEvidence(ws)
  const operator = ws.path('operator')
  await mkdir(operator)
  const output = join(operator, 'output')
  const mappingPath = join(operator, 'reviewed-mapping.json')
  await rename(options.mappingPath, mappingPath)
  const result = spawnSync(process.execPath, [cli, '--sha', releaseSha, '--sample',
    '--manifest', options.manifestPath, '--mapping', mappingPath, '--out', output], {
    cwd: ws.path('.'), encoding: 'utf8', env: { ...process.env, MEALTRACE_BM04_MAPPING: mappingPath },
  })
  assert.equal(result.status, 0, result.stderr)
  const report = JSON.parse(await readFile(join(output, 'SAMPLE-bm04.json'), 'utf8'))
  assert.equal(report.sample, true)
  assert.equal(report.decision, 'GO')
  assert.deepEqual(report.ledger, { unique: 30, ci: 24, ciPassed: 24, passed: 30, failed: 0, skipped: 0, executed: 30 })
  const text = await readFile(join(output, 'SAMPLE-bm04.md'), 'utf8')
  assert.equal(text, markdown(report))
  assert.match(text, /^# SAMPLE/)
  assert.match(text, /Open evidence by owner and workflow/)
  assert.match(text, /Functional case and demo results/)
  assert.match(text, /Raw CI runner totals/)
})

test('CLI keeps its report destination within the working directory', async t => {
  const ws = await workspace(t)
  const separate = await workspace(t)
  const result = spawnSync(process.execPath, [cli, '--sha', releaseSha,
    '--out', separate.path('result')], { cwd: ws.path('.'), encoding: 'utf8' })
  assert.equal(result.status, 2)
  assert.match(result.stderr, /inside the working directory/)
})

test('the CLI only accepts input files selected by the operator', async t => {
  const ws = await workspace(t)
  const result = spawnSync(process.execPath, [cli, '--sha', releaseSha, '--manifest', 'other.json',
    '--out', 'report'], { cwd: ws.path('.'), encoding: 'utf8', env: { ...process.env, MEALTRACE_BM04_MANIFEST: 'manifest.json' } })
  assert.equal(result.status, 2)
  assert.match(result.stderr, /operator-configured MEALTRACE_BM04_MANIFEST/)
})

test('rejects pull_request merge-commit provenance, missing/unknown eventName and mismatched checkoutSha in release mode', async t => {
  const ws = await workspace(t)
  const payload = JSON.stringify({ version: 1, results: [{ identity: 'SAMPLE.W04-01', status: 'PASSED' }] })
  const run = await addRun(ws, payload, 'ci-results-v1', {
    sample: false,
    releaseSha,
    eventName: 'pull_request',
    source: 'https://github.com/AliceAlicek2304/MealTrace/actions/runs/99/pull/19/merge',
  })
  await ws.write('manifest.json', { version: 1, sample: false, releaseSha, runs: [run] })
  let report = await ws.run({ sample: false, manifestPath: ws.path('manifest.json') })
  assert.match(report.errors.join(' | '), /requires explicit checkoutSha/)

  for (const badEvent of [undefined, 'pull_request_target', 'PULL_REQUEST', 'PUSH', 'schedule', 123]) {
    const prov = {
      version: 1, sample: false, releaseSha, job: 'backend', runId: '100', runAttempt: 1,
      format: 'ci-results-v1', artifactSha256: digest(payload),
      source: 'https://github.com/AliceAlicek2304/MealTrace/actions/runs/100',
      ...(badEvent !== undefined ? { eventName: badEvent } : {}),
    }
    await ws.write(run.provenance, prov)
    report = await ws.run({ sample: false, manifestPath: ws.path('manifest.json') })
    assert.match(report.errors.join(' | '), /Invalid or disallowed CI eventName|Missing or disallowed CI eventName/)
  }

  await ws.write(run.provenance, {
    version: 1, sample: false, releaseSha, job: 'backend', runId: '100', runAttempt: 1,
    format: 'ci-results-v1', artifactSha256: digest(payload),
    source: 'https://github.com/AliceAlicek2304/MealTrace/actions/runs/100',
    eventName: 'push', checkoutSha: otherSha,
  })
  report = await ws.run({ sample: false, manifestPath: ws.path('manifest.json') })
  assert.match(report.errors.join(' | '), /Checkout SHA mismatch/)

  for (const mergeSource of [
    'https://github.com/AliceAlicek2304/MealTrace/actions/runs/99/pull/19/merge',
    'refs/pull/19/merge',
  ]) {
    await ws.write(run.provenance, {
      version: 1, sample: false, releaseSha, job: 'backend', runId: '101', runAttempt: 1,
      format: 'ci-results-v1', artifactSha256: digest(payload),
      source: mergeSource,
      eventName: 'pull_request', checkoutSha: releaseSha,
    })
    report = await ws.run({ sample: false, manifestPath: ws.path('manifest.json') })
    assert.match(report.errors.join(' | '), /Synthetic pull request merge reference/)
  }

  await ws.write(run.provenance, {
    version: 1, sample: false, releaseSha, job: 'backend', runId: '102', runAttempt: 1,
    format: 'ci-results-v1', artifactSha256: digest(payload),
    source: 'https://github.com/AliceAlicek2304/MealTrace/actions/runs/102',
    eventName: 'pull_request', checkoutSha: releaseSha,
  })
  report = await ws.run({ sample: false, manifestPath: ws.path('manifest.json') })
  assert.deepEqual(report.errors, [])
})

test('enforces requiresPostgres cases to map a postgres-backed backend test before confirmation', async t => {
  const ws = await workspace(t)
  for (const [id, backing] of [['W02-01', 'fake'], ['W02-04', 'fake'], ['W04-02', 'sqlite']]) {
    const mapping = structuredClone(original)
    const target = mapping.cases.find(row => row.id === id)
    target.mappingState = 'confirmed'
    target.tests = [{ job: 'backend', identity: `SAMPLE.${id}`, backing }]
    await ws.write('mapping.json', mapping)
    await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /cannot be confirmed without a backend postgres-backed test/)
  }
  const droppedFlag = structuredClone(original)
  delete droppedFlag.cases.find(row => row.id === 'W02-01').requiresPostgres
  await ws.write('mapping.json', droppedFlag)
  await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /Missing requiresPostgres designation for W02-01/)

  const badBackingForJob = structuredClone(original)
  badBackingForJob.cases.find(row => row.id === 'W01-01').tests = [
    { job: 'backend', identity: 'SAMPLE.mismatch', backing: 'frontend' },
  ]
  await ws.write('mapping.json', badBackingForJob)
  await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /Incompatible test backing frontend for job backend in W01-01/)

  const mapping = structuredClone(original)
  const target = mapping.cases.find(row => row.id === 'W04-02')
  target.requiresPostgres = true
  target.tests = [{ job: 'frontend', identity: 'fe/src/App.test.tsx :: renders', backing: 'frontend' }]
  await ws.write('mapping.json', mapping)
  await assert.rejects(ws.run({ mappingPath: ws.path('mapping.json') }), /cannot be confirmed without a backend postgres-backed test|must map at least one backend test/)
})

test('CI TRX gate enforces path confinement, cross-workflow PG tests, minPassed, and rejects skips', async t => {
  const baseline = 'MealTrace.Api.Tests.BackendBaselineTests.CaptureWorkflowPostgresBaseline'
  const allRequired = DEFAULT_REQUIRE_PASSED.map(identity => ({ identity, status: 'PASSED' }))

  const valid = evaluateCiTrx([...allRequired, { identity: baseline, status: 'SKIPPED' }], { minPassed: 10 })
  assert.equal(valid.ok, true)
  assert.equal(valid.allowedSkippedCount, 1)

  const narrowed = evaluateCiTrx(allRequired, { minPassed: 200 })
  assert.equal(narrowed.ok, false)
  assert.match(narrowed.errors.join(' | '), /below required minimum 200/)

  const unexpectedSkip = evaluateCiTrx([
    ...allRequired.slice(0, -1),
    { identity: DEFAULT_REQUIRE_PASSED.at(-1), status: 'SKIPPED' },
  ])
  assert.equal(unexpectedSkip.ok, false)
  assert.match(unexpectedSkip.errors.join(' | '), /Unexpected skipped CI tests/)

  const missingPg = evaluateCiTrx(allRequired.slice(1))
  assert.equal(missingPg.ok, false)
  assert.match(missingPg.errors.join(' | '), /Missing or non-passing required PostgreSQL CI tests/)

  const ws = await workspace(t)
  const outside = await workspace(t)
  await ws.write('backend.trx', trx)
  await ws.write('other.trx', trx)
  await outside.write('escape.trx', trx)

  const cliUnauthorized = spawnSync(process.execPath, [ciGateCli, '--trx', outside.path('escape.trx')], {
    cwd: ws.path('.'), encoding: 'utf8', env: { ...process.env, MEALTRACE_CI_TRX: '', RUNNER_TEMP: '' },
  })
  assert.equal(cliUnauthorized.status, 2)
  assert.match(cliUnauthorized.stderr, /operator-configured MEALTRACE_CI_TRX/)

  const cliOtherFile = spawnSync(process.execPath, [ciGateCli, '--trx', 'other.trx'], {
    cwd: ws.path('.'), encoding: 'utf8', env: { ...process.env, MEALTRACE_CI_TRX: '', RUNNER_TEMP: '' },
  })
  assert.equal(cliOtherFile.status, 2)
  assert.match(cliOtherFile.stderr, /operator-configured MEALTRACE_CI_TRX/)

  const envEscape = spawnSync(process.execPath, [ciGateCli], {
    cwd: ws.path('.'), encoding: 'utf8',
    env: { ...process.env, MEALTRACE_CI_TRX: outside.path('escape.trx'), RUNNER_TEMP: '' },
  })
  assert.equal(envEscape.status, 2)
  assert.match(envEscape.stderr, /escapes trusted roots/)

  const defaultResult = spawnSync(process.execPath, [ciGateCli], {
    cwd: ws.path('.'), encoding: 'utf8', env: { ...process.env, MEALTRACE_CI_TRX: '', RUNNER_TEMP: '' },
  })
  assert.equal(defaultResult.status, 1)
  assert.match(defaultResult.stderr, /Unexpected skipped CI tests/)

  const runnerTempResult = spawnSync(process.execPath, [ciGateCli, '--trx', outside.path('escape.trx')], {
    cwd: ws.path('.'), encoding: 'utf8',
    env: { ...process.env, MEALTRACE_CI_TRX: outside.path('escape.trx'), RUNNER_TEMP: outside.path('.') },
  })
  assert.equal(runnerTempResult.status, 1)
  assert.match(runnerTempResult.stderr, /Unexpected skipped CI tests/)

  const missingRunnerTemp = spawnSync(process.execPath, [ciGateCli], {
    cwd: ws.path('.'), encoding: 'utf8',
    env: { ...process.env, MEALTRACE_CI_TRX: '', RUNNER_TEMP: ws.path('non-existent-runner-temp') },
  })
  assert.equal(missingRunnerTemp.status, 1)
  assert.match(missingRunnerTemp.stderr, /Unexpected skipped CI tests/)

  if (process.platform === 'win32') {
    const differentCaseTrx = spawnSync(process.execPath, [ciGateCli, '--trx', 'BACKEND.TRX'], {
      cwd: ws.path('.'), encoding: 'utf8',
      env: { ...process.env, MEALTRACE_CI_TRX: '', RUNNER_TEMP: '' },
    })
    assert.equal(differentCaseTrx.status, 1)
    assert.match(differentCaseTrx.stderr, /Unexpected skipped CI tests/)
  }
})
