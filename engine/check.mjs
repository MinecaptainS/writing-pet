import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { LocalLinter, createBinaryModuleFromUrl } from './index.js';

// Load the packaged dictionary from disk even when the install path has Chinese characters.
const wasm = await readFile(new URL('./harper_wasm_bg.wasm', import.meta.url));
const binary = createBinaryModuleFromUrl('data:application/wasm;base64,' + wasm.toString('base64'), 'full');
const linter = new LocalLinter({ binary });
await linter.setup();

const phrases = [
  [/\blook(?:s|ed|ing)? forward (to (?:meet|hear|see|discuss|learn|read))(?=\s+(?:you|him|her|them|it|from|about|this|that|the|your|our|more)\b)/i,
    (m) => [m[1], m[1] + 'ing', 'look forward to 里的 to 是介词，后面接动名词。']],
  [/\b(discuss(?:ed|es|ing)?) about\b/i, (m) => [m[0], m[1], 'discuss 可以直接接讨论的内容。']],
  [/\b(an) useful\b/i, (m) => [m[0], m[1].slice(0, 1) + ' useful', 'useful 以辅音音素开头，用 a。']],
  [/\bin order to\b/i, (m) => [m[0], m[0][0] === 'I' ? 'To' : 'to', '想写得更简洁时，可以省去 in order。']],
  [/\bat the present time\b/i, (m) => [m[0], m[0][0] === 'A' ? 'Now' : 'now', '这里用一个词就能表达相同的时间含义。']],
  [/的的(?=[\u3400-\u9fff])/, () => ['的的', '的', '这里可能重复输入了一个“的”。']],
  [/截止目前/, () => ['截止目前', '截至目前', '表示“到目前为止”时，通常写“截至目前”。']],
  [/有待于进一步/, () => ['有待于进一步', '有待进一步', '这里可以省去“于”，读起来更简洁。']],
  [/众所周知的常识/, () => ['众所周知的常识', '常识', '“众所周知”和“常识”含义重复。']],
  [/由于(.{1,16}?)的原因(?=[，,。])/, (m) => [m[0], '由于' + m[1], '“由于”已经说明原因，可以删去重复部分。']]
];

async function suggest(text, spellingOnly, hints) {
  function add(before, after, note, kind) {
    if (!hints.some(h => h.before === before && h.after === after))
      hints.push({before, after, note, kind});
  }
  if (!spellingOnly) for (const [pattern, render] of phrases) {
    const match = pattern.exec(text);
    if (match) add(...render(match), '写作建议');
  }
  // Avoid treating the Chinese part of a mixed-language sentence as misspelled English.
  const fragments = text.split(/[\u3400-\u9fff，。！？；]+/u).filter(s => /[a-z]/i.test(s));
  for (const fragment of fragments) {
    const lints = await linter.lint(fragment, { language: 'plaintext' });
    try {
      for (const lint of lints) {
        const before = lint.get_problem_text();
        const kind = lint.lint_kind();
        const spelling = kind === 'Spelling' || kind === 'Typo';
        if (spellingOnly && !spelling) continue;
        const options = lint.suggestions();
        try {
          if (!options.length || !before.trim()) continue;
          const option = options[0];
          const replacement = option.get_replacement_text();
          const after = option.kind() === 1 ? '（删去）' : option.kind() === 2 ? before + replacement : replacement;
          if (after && after !== before) add(before, after, spelling ? '这个词可能拼错了。' : lint.message(),
            spelling ? '拼写建议' : /Style|WordChoice|Redundancy|Readability/i.test(kind) ? '表达建议' : '语法建议');
        } finally { for (const option of options) option.free(); }
      }
    } finally { for (const lint of lints) lint.free(); }
  }
}

async function check(text, start, idle) {
  const hints = [];
  let sentence = false;
  let finished = '';
  let firstInSample = false;
  if (idle) {
    const word = /[A-Za-z]+(?:['’-][A-Za-z]+)*$/.exec(text);
    if (word) await suggest(word[0], true, hints);
    return { hints, sentence };
  }
  // A polling interval can include a period, a space, and part of the next word.
  let sentenceStart = 0;
  const endings = /[。！？]+|[.!?]+(?=["'”’）)\]\s]|$)|[\r\n]+/gu;
  for (const boundary of text.matchAll(endings)) {
    const end = boundary.index + boundary[0].length;
    if (boundary[0] === '.' && /\b(?:Mr|Mrs|Ms|Dr|Prof|e\.g|i\.e)$/i.test(text.slice(sentenceStart, boundary.index))) continue;
    const completed = text.slice(sentenceStart, end).trim();
    if (end > start && /[\p{L}]/u.test(completed)) {
      sentence = true;
      finished = completed;
      firstInSample = sentenceStart === 0;
      await suggest(completed, false, hints);
    }
    sentenceStart = end;
  }
  const words = /[A-Za-z]+(?:['’-][A-Za-z]+)*(?=[^A-Za-z'’-])/g;
  for (const match of text.slice(sentenceStart).matchAll(words)) {
    if (sentenceStart + match.index + match[0].length >= start) await suggest(match[0], true, hints);
  }
  return { hints, sentence, finished, firstInSample };
}

for await (const line of createInterface({ input: process.stdin, crlfDelay: Infinity })) {
  const { id, text, start = 0, idle = false } = JSON.parse(line);
  try {
    const result = await check(text, start, idle);
    process.stdout.write(JSON.stringify({ id, ...result }) + '\n');
  } catch {
    process.stdout.write(JSON.stringify({ id, error: true }) + '\n');
  }
}
