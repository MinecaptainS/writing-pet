import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { LocalLinter, createBinaryModuleFromUrl } from './index.js';

// Load the packaged dictionary from disk even when the install path has Chinese characters.
const wasm = await readFile(new URL('./harper_wasm_bg.wasm', import.meta.url));
const binary = createBinaryModuleFromUrl('data:application/wasm;base64,' + wasm.toString('base64'), 'full');
const linter = new LocalLinter({ binary });
await linter.setup();

// Blank literals before linting, and hide their punctuation from the sentence scanner.
// Keep UTF-16 offsets: the Windows caret sampler uses those same offsets.
const literals = /```[\s\S]*?(?:```|$)|`[^`\r\n]*(?:`|$)|(?:[Hh][Tt][Tt][Pp][Ss]?:\/\/|[Ww][Ww][Ww]\.)[^\s\u3000-\u303f！？，；）”]+|\b[\w.+%-]+@[\w.-]+\.[A-Za-z]{2,}\b|\b(?:[A-Za-z]:[\\/]|\.\.?[\\/])[^\s，。！？；]+|\b[\w-]+(?:\.[\w-]+)*\.(?:pdf|docx?|xlsx?|csv|tsv|json|txt|md|js|ts|py|exe|zip|png|jpe?g|wasm)\b|\bv?\d+(?:\.\d+){2,}\b|\b[\p{L}\d]+(?:_[\p{L}\d]+)+\b|\b[a-z]+[A-Z][a-zA-Z\d]*\b|\b[A-Za-z]+\d+[A-Za-z\d]*\b|\b(?:Spearman|Pearson|Shapiro|Wilk|Kruskal|Wallis|Wilcoxon|Bonferroni|Codex|ANOVA)\b|\b\d+(?:\.\d+)?\s*(?:ms|µs|Hz|kHz|MHz|GB|MB|KB|km|cm|mm|kg)\b/gu;

function mask(text, fill) {
  return text.replace(literals, (literal) => {
    // A full stop after a link is prose on space-separated lines.
    const suffix = /^(?:https?:|www\.|[a-z]:[\\/]|\.\.?[\\/])/i.test(literal) ? /[.,!?;:]+$/.exec(literal)?.[0] ?? '' : '';
    return fill.repeat(literal.length - suffix.length) + suffix;
  });
}

const phrases = [
  [/\blook(?:s|ed|ing)? forward (to (?:meet|hear|see|discuss|learn|read))(?=\s+(?:you|him|her|them|it|from|about|this|that|the|your|our|more)\b)/i,
    (m) => [m[1], m[1] + 'ing', 'look forward to 里的 to 是介词，后面接动名词。']],
  [/\b(discuss(?:ed|es|ing)?) about\b/i, (m) => [m[0], m[1], 'discuss 可以直接接讨论的内容。']],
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
  const original = text;
  text = mask(text, ' ');
  if (!spellingOnly) for (const [pattern, render] of phrases) {
    const match = pattern.exec(text);
    if (match) add(...render(match), '写作建议');
  }
  // Avoid treating the Chinese part of a mixed-language sentence as misspelled English.
  const fragments = text.matchAll(/[^\u3400-\u9fff，。！？；]+/gu);
  for (const {0: fragment, index} of fragments) {
    if (!/[a-z]/i.test(fragment)) continue;
    const lints = await linter.lint(fragment, { language: 'plaintext' });
    try {
      for (const lint of lints) {
        const before = lint.get_problem_text();
        const kind = lint.lint_kind();
        const spelling = kind === 'Spelling' || kind === 'Typo';
        if (spellingOnly && !spelling) continue;
        if ((index > 0 || original.search(/\S/) < fragment.search(/\S/)) && lint.message() === 'This sentence does not start with a capital letter') continue;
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

function boundaryList(text) {
  const scanned = mask(text, 'x');
  const boundaries = [];
  const endings = /[。！？]+|[.!?]+(?=["'”’）)\]\s\u3400-\u9fff]|$)|[\r\n]+/gu;
  for (const m of scanned.matchAll(endings)) {
    let end = m.index + m[0].length;
    if (m[0] === '.') {
      const before = scanned.slice(Math.max(0, m.index - 24), m.index);
      const rest = scanned.slice(end).trimStart();
      if (/\b(?:Mr|Mrs|Ms|Dr|Prof|Sr|Jr|St|vs|e\.g|i\.e)$/i.test(before) ||
          (/\b(?:[a-z]\.)+[a-z]$/i.test(before) && (!rest || /^[\p{Ll}\d\p{Script=Han}]/u.test(rest))) ||
          (/\b[A-Z]$/.test(before) && /^[A-Z][a-z]/.test(rest))) continue;
    }
    if (!/^[\r\n]/.test(m[0])) {
      while (/^["'”’）)\]】」』]$/.test(text[end] ?? '')) end++;
    }
    boundaries.push({index:m.index, end});
  }
  return boundaries;
}

async function check(text, start, idle, polishFrom) {
  const hints = [];
  let sentence = false;
  let finished = '';
  let firstInSample = false;
  if (idle) {
    const word = /[A-Za-z]+(?:['’-][A-Za-z]+)*$/.exec(mask(text, ' '));
    if (word) await suggest(word[0], true, hints);
    return { hints, sentence };
  }
  // A polling interval can include a period, a space, and part of the next word.
  let sentenceStart = 0;
  const candidates = [];
  for (const { index, end } of boundaryList(text)) {
    if (index < sentenceStart) continue;
    const completed = text.slice(sentenceStart, end).trim();
    const prose = mask(completed, ' ');
    if (end > start && /\p{L}/u.test(prose)) {
      sentence = true;
      finished = completed;
      firstInSample = sentenceStart === 0;
      await suggest(completed, false, hints);
    }
    if (polishFrom >= 0 && index >= polishFrom && /\p{L}/u.test(prose)) {
      candidates.push({completed, first:sentenceStart === 0, prose});
    }
    // Enter immediately after a just-checked full stop must not check it again.
    sentenceStart = end;
  }
  const words = /[A-Za-z]+(?:['’-][A-Za-z]+)*(?=[^A-Za-z'’-])/g;
  const tail = mask(text.slice(sentenceStart), ' ');
  for (const match of tail.matchAll(words)) {
    if (sentenceStart + match.index + match[0].length >= start) await suggest(match[0], true, hints);
  }
  let polish = '', polishFirst = false;
  if (candidates.length === 1) {
    const { completed, first, prose } = candidates[0];
    // Don't send links, addresses, file paths, or raw pasted code to the model.
    const eligible = completed.length <= 1200 && !/https?:\/\/|\bwww\.|\b\S+@\S+|```|(?:[A-Za-z]:[\\/]|\.{1,2}[\\/])/iu.test(completed) &&
      !/^(?:\s*(?:const|let|var|import|SELECT|def|git|npm)\s|\s*\/\/)/.test(completed) &&
      ((prose.match(/\p{Script=Han}/gu)?.length ?? 0) >= 2 || (prose.match(/\b[a-z]{2,}\b/gi)?.length ?? 0) >= 2);
    if (eligible) { polish = completed; polishFirst = first; }
  }
  return { hints, sentence, finished, firstInSample, polish, polishFirst };
}

for await (const line of createInterface({ input: process.stdin, crlfDelay: Infinity })) {
  let id = null;
  try {
    const { id: request, text, start = 0, idle = false, polishFrom = -1 } = JSON.parse(line);
    id = request;
    const result = await check(text, start, idle, polishFrom);
    process.stdout.write(JSON.stringify({ id, ...result }) + '\n');
  } catch {
    process.stdout.write(JSON.stringify({ id, error: true }) + '\n');
  }
}
