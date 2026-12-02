// The TRX schema identifier is XML text. It does not initiate a network request.
const teamTestNamespace = /^http:\/\/microsoft\.com\/schemas\/VisualStudio\/TeamTest\/2010$/u
const entities = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" }
const invalidXmlCharacter = /[^\t\n\r\u0020-\uD7FF\uE000-\uFFFD\u{10000}-\u{10FFFF}]/u

function decode(value) {
  return value.replace(/&(#(?:[0-9]+|[xX][0-9a-fA-F]+)|[a-z]+);|&/g, (_, entity) => {
    if (Object.hasOwn(entities, entity)) return entities[entity]
    if (entity?.startsWith('#')) {
      const code = entity[1].toLowerCase() === 'x' ? Number.parseInt(entity.slice(2), 16) : Number(entity.slice(1))
      if (code <= 0x10FFFF) {
        const character = String.fromCodePoint(code)
        if (!invalidXmlCharacter.test(character)) return character
      }
    }
    throw new Error('Invalid TRX XML entity')
  })
}

const whitespace = /[ \t\r\n]+/y
const tagName = /[A-Za-z_:][\w:.-]*/y
const attribute = /([A-Za-z_:][\w:.-]*)[ \t\r\n]*=[ \t\r\n]*(?:"([^"<]*)"|'([^'<]*)')/y
const declarationFields = [
  ['version', value => value === '1.0'],
  ['encoding', value => /^[A-Za-z][\w.-]*$/.test(value)],
  ['standalone', value => value === 'yes' || value === 'no'],
]

function skipWhitespace(xml, position) {
  whitespace.lastIndex = position
  return whitespace.test(xml) ? whitespace.lastIndex : position
}

function readDeclaration(xml) {
  let position = '<?xml'.length
  let previous = -1
  while (position < xml.length) {
    const start = skipWhitespace(xml, position)
    if (previous >= 0 && xml.startsWith('?>', start)) return start + 2
    attribute.lastIndex = start
    const attr = start > position && attribute.exec(xml)
    if (!attr) break
    const field = declarationFields.findIndex(([name]) => name === attr[1])
    if (field <= previous || (previous === -1 && field !== 0) ||
        !declarationFields[field][1](attr[2] ?? attr[3])) break
    previous = field
    position = attribute.lastIndex
  }
  throw new Error('Invalid TRX XML declaration')
}

function readTag(xml, position, stack) {
  const closing = xml[position + 1] === '/'
  tagName.lastIndex = position + (closing ? 2 : 1)
  const match = tagName.exec(xml)
  if (!match) throw new Error('Malformed or unsupported TRX XML')
  const name = match[0]
  position = tagName.lastIndex

  if (closing) {
    position = skipWhitespace(xml, position)
    if (xml[position] !== '>' || stack.length === 1 || stack.pop().name !== name) {
      throw new Error('Unbalanced TRX XML')
    }
    return position + 1
  }

  const node = { name, attrs: Object.create(null), children: [] }
  while (position < xml.length) {
    const start = skipWhitespace(xml, position)
    const selfClosing = xml.startsWith('/>', start)
    if (selfClosing || xml[start] === '>') {
      stack.at(-1).children.push(node)
      if (!selfClosing) stack.push(node)
      return start + (selfClosing ? 2 : 1)
    }
    attribute.lastIndex = start
    const attr = start > position && attribute.exec(xml)
    if (!attr || Object.hasOwn(node.attrs, attr[1])) throw new Error('Invalid TRX XML attribute')
    node.attrs[attr[1]] = decode(attr[2] ?? attr[3])
    position = attribute.lastIndex
  }
  throw new Error('Malformed or unsupported TRX XML')
}

function readXml(xml) {
  if (invalidXmlCharacter.test(xml)) throw new Error('Invalid TRX XML character')
  if (xml.startsWith('\uFEFF')) xml = xml.slice(1)
  // Read the unprefixed XML emitted by VSTest. No DTDs, external entities or XML recovery.
  const document = { children: [] }
  const stack = [document]
  let position = 0
  while (position < xml.length) {
    if (xml[position] !== '<') {
      const next = xml.indexOf('<', position)
      const end = next === -1 ? xml.length : next
      const text = xml.slice(position, end)
      if (stack.length === 1 && /[^ \t\r\n]/.test(text)) {
        throw new Error('Unexpected content outside TRX TestRun')
      }
      if (text.includes(']]>')) throw new Error('Malformed or unsupported TRX XML')
      if (text.includes('&')) decode(text)
      position = end
    } else if (xml.startsWith('<?xml', position)) {
      if (position !== 0) throw new Error('Misplaced TRX XML declaration')
      position = readDeclaration(xml)
    } else if (xml.startsWith('<!--', position)) {
      const end = xml.indexOf('--', position + 4)
      if (end === -1 || xml[end + 2] !== '>') throw new Error('Malformed or unsupported TRX XML')
      position = end + 3
    } else if (xml.startsWith('<![CDATA[', position)) {
      const end = xml.indexOf(']]>', position + 9)
      if (end === -1 || stack.length === 1) throw new Error('Malformed or unsupported TRX XML')
      position = end + 3
    } else {
      position = readTag(xml, position, stack)
    }
  }
  if (stack.length !== 1 || document.children.length !== 1) {
    throw new Error('Malformed or unsupported TRX XML')
  }
  return document.children[0]
}

function one(node, name) {
  const matches = node.children.filter(child => child.name === name)
  if (matches.length !== 1) throw new Error(`TRX needs exactly one ${name}`)
  return matches[0]
}

const outcomes = new Map([
  ['Passed', ['passed', 'PASSED']],
  ['Failed', ['failed', 'FAILED']],
  ['NotExecuted', ['notExecuted', 'SKIPPED']],
  ['Error', ['error', 'FAILED']],
  ['Timeout', ['timeout', 'FAILED']],
  ['Aborted', ['aborted', 'BLOCKED']],
  ['Inconclusive', ['inconclusive', 'BLOCKED']],
  ['NotRunnable', ['notRunnable', 'BLOCKED']],
  ['PassedButRunAborted', ['passedButRunAborted', 'BLOCKED']],
  ['Disconnected', ['disconnected', 'BLOCKED']],
  ['Warning', ['warning', 'BLOCKED']],
  ['InProgress', ['inProgress', 'BLOCKED']],
  ['Pending', ['pending', 'BLOCKED']],
])

export function readTrx(xml) {
  const run = readXml(xml)
  if (run.name !== 'TestRun' || !teamTestNamespace.test(run.attrs.xmlns) || !run.attrs.id) {
    throw new Error('Expected a VSTest 2010 TRX TestRun with an ID')
  }
  const methods = new Map()
  for (const definition of one(run, 'TestDefinitions').children) {
    const { id } = definition.attrs
    const { className, name } = one(definition, 'TestMethod').attrs
    if (definition.name !== 'UnitTest' || !id || !className || !name || methods.has(id)) {
      throw new Error('Invalid or duplicate TRX test definition')
    }
    methods.set(id, `${className}.${name}`)
  }
  const summary = one(run, 'ResultSummary')
  const summaryOutcome = summary.attrs.outcome
  const { attrs: counters } = one(summary, 'Counters')
  if (!['Completed', 'Passed', 'Failed'].includes(summaryOutcome)) {
    throw new Error('TRX run did not complete')
  }

  const counts = Object.fromEntries([...outcomes.values()].map(([counter]) => [counter, 0]))
  const results = one(run, 'Results').children.map(node => {
    const identity = methods.get(node.attrs.testId)
    const outcome = outcomes.get(node.attrs.outcome)
    if (node.name !== 'UnitTestResult' || !identity || !outcome ||
        node.children.some(child => child.name === 'InnerResults')) {
      throw new Error('Unsupported TRX result or missing test definition')
    }
    const [counter, status] = outcome
    counts[counter]++
    return { identity, status }
  })
  const executed = counts.passed + counts.failed + counts.error + counts.timeout + counts.aborted + counts.inconclusive
  const expected = { total: results.length, executed, ...counts }
  for (const [key, count] of Object.entries(expected)) {
    const counter = counters[key] ?? (['total', 'executed', 'passed', 'failed'].includes(key) ? '' : '0')
    // VSTest 17.8 leaves notExecuted at zero even when it emits NotExecuted rows.
    if (key === 'notExecuted' && counter === '0') continue
    if (!/^\d+$/.test(counter) || Number(counter) !== count) {
      throw new Error(`TRX counter ${key} does not match result rows`)
    }
  }
  if ((summaryOutcome === 'Failed' && !results.some(({ status }) => status === 'FAILED' || status === 'BLOCKED')) ||
      (summaryOutcome === 'Passed' && results.some(({ status }) => status !== 'PASSED')) ||
      (summaryOutcome === 'Completed' && results.some(({ status }) => status === 'FAILED'))) {
    throw new Error('TRX summary outcome contradicts result rows')
  }
  return results
}
