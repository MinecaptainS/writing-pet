import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
const input = [
  { id: 1, text: 'recieve ', start: 7 },
  { id: 2, text: 'First sentence. I am writing to asking for feedback.', start: 48 },
  { id: 3, text: 'I am still writing', idle: true }
];
const result = spawnSync(process.execPath, [process.argv[2]], {
  input: input.map(record => JSON.stringify(record)).join('\n') + '\n', encoding: 'utf8'
});
assert.equal(result.status, 0, result.stderr);
const replies = result.stdout.trim().split('\n').map(line => JSON.parse(line));
assert.equal(replies[0].hints[0].after, 'receive');
assert.equal(replies[1].finished, 'I am writing to asking for feedback.');
assert.equal(replies[2].sentence, false);
console.log('Offline spelling and sentence boundaries passed.');
