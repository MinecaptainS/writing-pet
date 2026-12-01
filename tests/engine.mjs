import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {performance} from 'node:perf_hooks';

const cases=[];
function add(text,want,options={}) {
  cases.push({input:{text,start:text.length-1,polishFrom:text.length-1,...options},want});
}
add('recieve ',{hint:['recieve','receive']},{polishFrom:-1});
add('I typed recieve',{hint:['recieve','receive'],polish:''},{idle:true});
add('I am still writing',{quiet:true,polish:''},{idle:true});
for(const text of ['This is an useful example.','这里有 an useful template.'])
  add(text,{hint:['an','a'],count:1,polish:text});
for(const [text,before,after] of [
  ['我写完了的的报告。','的的','的'],
  ['截止目前，已完成三份。','截止目前','截至目前'],
  ['I look forward to hear from you.','to hear','to hearing'],
  ['We will discuss about this tomorrow.','discuss about','discuss']
]) add(text,{hint:[before,after]});
for(const text of [
  '今天我用 Python 跑了这个模型。','今天的 API latency 大概是 120 ms。',
  '请把 useEffect 改成 useLayoutEffect。','文件是 report_v2.pdf，请别改名。',
  '跑了 `npm run build`，没有错误。','The model did not improve accuracy.',
  'We averaged 3.14 across ten trials.','I saw Dr. Chen yesterday.',
  'I spoke to Prof. Li at 3 p.m. yesterday.','Please send it to the U.S. office.',
  'Use e.g. small files.','We analyze the data。','本文使用 Spearman correlation。',
  '这里是 p-value，显著性是 0.05。','版本 v1.0.2 已经发布。','请在下午 3 p.m.之后发给我。',
  'We need a clearer title.','这个结果没有达到显著水平。','午睡频率和下午清醒度相关。',
  'We do not have enough data yet.','这个 API 返回 204，属于正常情况。'
]) add(text,{polish:text,quiet:true});
for(const text of [
  '链接 https://example.com/docs.','邮箱是 admin@example.com。','请打开 C:\\work\\report.pdf。',
  '请检查 ./dist/engine.json。','https://example.com/docs.','admin@example.com。',
  'const value = 1.','npm run build.','OK.','API?','```js\nconst value = 1.\n```'
]) add(text,{polish:''});
for(const [prefix,appended,polish] of [
  ['This is fine','?','This is fine?'],
  ['This is fine?','!',''],
  ['This is a draft','\n','This is a draft'],
  ['This is a draft.','\n',''],
  ['','One full sentence. Another full sentence.',''],
  ['One full sentence. ','Another full sentence.','Another full sentence.'],
  ['First sentence. This is finished','. Wor','This is finished.'],
  ['We have finished','.下一步继续','We have finished.'],
  ['She said, “We should keep going','.”','She said, “We should keep going.”'],
  ['We spoke at 3 p.m','.',''],
  ['这'.repeat(1201),'。','']
]) add(prefix+appended,{polish},{polishFrom:prefix.length,start:prefix.length});
add('First line is old.',{polish:''},{polishFrom:-1,start:0});

const entry=process.argv[2];
function invoke(input, engine=entry) {
  const p=spawnSync(process.execPath,[engine],{input:input.join('\n')+'\n',encoding:'utf8',timeout:45000,maxBuffer:8*1024*1024});
  assert.equal(p.status,0,p.error?.message||p.stderr);
  return p.stdout.trim().split('\n').map(JSON.parse);
}
const payloads=cases.map(({input},id)=>JSON.stringify({id,...input}));
const begin=performance.now();
const replies=invoke(payloads);
const elapsed=performance.now()-begin;
assert.equal(replies.length,cases.length);
for(let id=0;id<cases.length;id++) {
  const {input,want}=cases[id], x=replies[id], label=input.text.slice(0,110);
  assert.equal(x.id,id,label);
  assert.ok(!x.error,label);
  if('polish' in want) assert.equal(x.polish??'',want.polish,label);
  if(want.quiet) assert.equal(x.hints.length,0,label+': '+JSON.stringify(x.hints));
  if(want.hint) assert.ok(x.hints.some(h=>h.before===want.hint[0]&&h.after===want.hint[1]),label);
  if(want.count) assert.equal(x.hints.length,want.count,label);
}
const burst=Array.from({length:600},(_,id)=>JSON.stringify({id,...cases[id%cases.length].input}));
const burstStart=performance.now();
const burstReplies=invoke(['{broken json',...burst]);
const burstMs=performance.now()-burstStart;
assert.deepEqual(burstReplies.shift(),{id:null,error:true});
assert.equal(burstReplies.length,burst.length);
for(const [id,reply] of burstReplies.entries())
  assert.deepEqual(reply,{...replies[id%cases.length],id},'result changed under load: '+id);
console.log(cases.length+' proofreading and GPT eligibility cases passed in '+Math.round(elapsed)+' ms; '+burst.length+' repeat requests (plus malformed input) passed in '+Math.round(burstMs)+' ms, including Node and Harper startup.');
if(process.argv[3]) {
  const baseline=invoke(payloads,process.argv[3]);
  const cleanFailures=items=>items.filter((x,i)=>cases[i].want.quiet && x.hints.length>0).length;
  const skipFailures=(items,draft)=>items.filter((x,i)=>cases[i].want.polish==='' && !cases[i].input.idle && draft(x,cases[i].input)).length;
  const wrongDrafts=(items,draft)=>items.filter((x,i)=>cases[i].want.polish && cases[i].want.polish!==draft(x,cases[i].input)).length;
  const previousDraft=(x,input)=>x.sentence && !input.idle && input.start<input.text.length ? x.finished : '';
  const currentDraft=x=>x.polish;
  console.log(JSON.stringify({cleanFalsePositiveCases:[cleanFailures(baseline),cleanFailures(replies)],
    unwantedDrafts:[skipFailures(baseline,previousDraft),skipFailures(replies,currentDraft)],
    missingOrMisSplitDrafts:[wrongDrafts(baseline,previousDraft),wrongDrafts(replies,currentDraft)]}));
}
