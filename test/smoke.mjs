import assert from 'node:assert/strict'
import { apply } from '../lib/index.js'

let registered
const ctx = {
  tools: {
    register(definition) {
      registered = definition
    },
  },
  workingDirectory: {
    get(session) {
      assert.equal(session.id, 'smoke-session')
      return process.cwd()
    },
  },
}

apply(ctx, {})
assert.equal(registered.name, 'solidworks')
assert.ok(registered.description.includes('make_drawing'))
assert.deepEqual(registered.parameters.required, ['command'])
assert.deepEqual(registered.output.schema.required, ['ok', 'command', 'bridge_version', 'result'])

await assert.rejects(
  () => registered.execute({ command: 'drop_database', args: {} }, { signal: new AbortController().signal }),
  /unknown command "drop_database"/,
)
await assert.rejects(
  () => registered.execute({ command: 'ping', args: [] }, { signal: new AbortController().signal }),
  /must be a JSON object/,
)

if (process.argv.includes('--live')) {
  const exec = {
    signal: new AbortController().signal,
    agent: { session: { id: 'smoke-session' } },
  }
  const value = await registered.execute({ command: 'ping', args: {} }, exec)
  assert.equal(value.ok, true)
  assert.equal(value.command, 'ping')
  assert.equal(typeof value.bridge_version, 'string')
  assert.ok(Array.isArray(value.result.documents))
  console.log(`bridge ${value.bridge_version}, SOLIDWORKS revision ${value.result.revision}, active=${value.result.active_document?.title ?? '(none)'}`)
  console.log(JSON.stringify(registered.output.render({}, value), null, 2))
} else {
  console.log('mock smoke test passed (pass --live to also ping local SOLIDWORKS)')
}
