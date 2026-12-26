'use strict';
// Exercise the WebView protocol without reading the desktop or opening any devices.
const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm');
const elements=new Map(),sent=[],lines=[],timers=new Map();
let serial=0,receive,submits=0;
function $(selector){
  if(!elements.has(selector))elements.set(selector,{
    value:'',checked:false,maxLength:12000,classList:{toggle(){},contains(){return true}},
    showModal(){this.open=true},close(){this.open=false},focus(){},addEventListener(){},removeAttribute(){}
  });
  return elements.get(selector);
}
const scope={
  $,cfg:{url:'mock'},sleeping:false,reading:false,pending:false,checking:false,pet:false,
  window:{chrome:{webview:{addEventListener(_,fn){receive=data=>fn({data})}}},endSpeech(){}},
  document:{addEventListener(){}},localStorage:{getItem(){return null}},
  AudioContext:class {state='running'},send:(type,data={})=>sent.push({type,...data}),
  confirmAction:(_,fn)=>fn(),toast(){},motion(){},line:text=>lines.push(text),busy(){},
  setTimeout(fn){timers.set(++serial,fn);return serial},clearTimeout(id){timers.delete(id)}
};
const media=vm.runInNewContext(fs.readFileSync(__dirname+'/../web/media.js','utf8')+'\nmedia;',scope);
$('#composer').requestSubmit=()=>{if(!media.submit())submits++};
const last=()=>sent.at(-1);
const heard=(text,confidence=.96)=>{
  const {ticket,wake}=last();
  assert.equal(last().type,'listen');
  receive({type:'listening',ticket,wake});
  receive({type:'heard',ticket,ok:true,text,confidence});
};
$('#mic').onclick();heard('你好');
assert.equal($('#text').value,'你好');assert.equal(submits,0);
$('#text').value='';$('#wakeWord').checked=true;
$('#call').onclick();heard('小熊小熊');
assert.equal(last().wake,false);
heard('帮我想想',.3);
assert.equal($('#endVoice').textContent,'改为草稿');
receive({type:'micOff'});
assert.equal(timers.size,0);assert.equal(submits,0);
assert.equal($('#text').value,'帮我想想');
$('#text').value='';$('#wakeWord').checked=false;
$('#call').onclick();heard('不太清楚',.1);
assert.equal($('#text').value,'不太清楚');assert.equal(timers.size,0);
$('#text').value='';$('#call').onclick();heard('你好');
timers.get(serial)();assert.equal(submits,1);
$('#text').value='';$('#call').onclick();const stale=last().ticket;
media.stop();receive({type:'heard',ticket:stale,ok:true,text:'不要发送',confidence:1});
assert.equal($('#text').value,'');assert.equal(submits,1);
console.log('PASS dictation, wake, confidence, auto-send, interruption and stale results');

const image={type:'attachment',id:'ref',name:'secret-name.jpg',image:'private-pixels',text:''};
receive({...image});$('#textOnly').checked=true;$('#textOnly').onchange();
assert.equal(last().type,'extract');
receive({type:'extracted',id:'ref',text:'secret-ocr'});
$('#fileBody').value='edited';$('#keepFile').onclick();
$('#text').value='总结';media.submit();
assert.equal(last().type,'chat');assert.equal(last().imageId,'');
assert.match(last().text,/edited/);
assert.doesNotMatch(JSON.stringify(last()),/secret|private/);
assert.doesNotMatch(lines.join(''),/edited|secret|private/);
media.error({action:'chat'});assert.equal($('#text').value,'总结');
media.release();receive({...image});$('#keepFile').onclick();media.submit();
assert.equal(last().imageId,'ref');assert.equal(last().text,'总结');
console.log('PASS explicit image selection, editable OCR, attachment privacy and draft recovery');

media.release();
let opened=0;
scope.companion={open(){opened++}};
scope.cfg.companion={mic:false,files:false,screen:false};
const before=sent.length;
for(const id of ['#mic','#call','#attach','#screen'])$(id).onclick();
assert.equal(opened,4);
assert.equal(sent.length,before);
scope.window.companionQuiet=true;
scope.reading=true;
media.answer('这条消息应该静音');
assert.equal(sent.length,before);
scope.window.companionQuiet=false;
media.answer('这条消息可以朗读');
assert.equal(last().type,'say');
media.hush();
assert.equal(scope.window.voiceActive,false);
console.log('PASS permission denials, automatic speech suppression and cancellation');
