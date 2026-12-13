'use strict';
const $=s=>document.querySelector(s);
const send=(type, data={})=>window.chrome.webview.postMessage({type,...data});
const glyphs={
  chat:'M21 11a9 8 0 0 1-9 8 11 11 0 0 1-4-.8L3 20l1.3-4.9A8 8 0 0 1 3 11a9 8 0 0 1 18 0ZM8 11h.01M12 11h.01M16 11h.01',
  terminal:'M5 4h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V6q0-2 2-2ZM7 9l3 3-3 3m6 0h4',
  book:'M12 6q-4-3-10-1v14q6-2 10 1 4-3 10-1V5q-6-2-10 1v14',
  gear:'M10 2l-.7 2.3-2.1 1.2-2.3-.6-2 3.5 1.8 1.7v3.8l-1.8 1.7 2 3.5 2.3-.6 2.1 1.2L10 22h4l.7-2.3 2.1-1.2 2.3.6 2-3.5-1.8-1.7v-3.8l1.8-1.7-2-3.5-2.3.6-2.1-1.2L14 2ZM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0',
  x:'M5 5l14 14M5 19 19 5',min:'M5 12h14',plus:'M5 12h14M12 5v14',
  moon:'M20 15A9 9 0 0 1 9 3a9.3 9.3 0 1 0 11 12ZM17 3v6m-3-3h6',
  pet:'M5 4h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V6q0-2 2-2ZM11 11h7v6h-7z',
  heart:'M12 21C9 18 2 14 2 8a5.4 5.4 0 0 1 10-2 5.4 5.4 0 0 1 10 2c0 6-7 10-10 13Z',
  send:'M21 3 3 10l8 3 3 8zM11 13 21 3',smile:'M21.5 12a9.5 9.5 0 1 1-19 0 9.5 9.5 0 1 1 19 0ZM8 14q4 5 8 0M9 9h.01M15 9h.01',
  pen:'M4 16 17 3l4 4L8 20l-5 1zM14 6l4 4M13 21h8',
  audio:'M3 9h4l5-5v16l-5-5H3zM16 8q4 4 0 8m3-11q6 7 0 14',
  arrow:'m9 6 6 6-6 6',cloud:'M6 19h12a4.5 4.5 0 1 0 .6-9A7 7 0 0 0 5 9a5.2 5.2 0 0 0 1 10Z',
  folder:'M2 6q0-2 2-2h6l3 3h7q2 0 2 2v9q0 2-2 2H4q-2 0-2-2z',
  refresh:'M20 10A8 8 0 1 0 19 16M20 4v6h-6',
  expand:'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6'
};
function icon(name){
  const fill=name==='paw';
  const shape=fill?'<ellipse cx="4" cy="10" rx="2.4" ry="3.2"/><ellipse cx="9" cy="5.5" rx="2.5" ry="3.4"/><ellipse cx="15.5" cy="5.5" rx="2.5" ry="3.4"/><ellipse cx="20.5" cy="10" rx="2.4" ry="3.2"/><path d="M4.5 18q0-2 4-6 3.5-4 7 0 4 4 4 6 0 4-4 3-3.5-1-7 0-4 1-4-3"/>':'<path d="'+glyphs[name]+'"/>';
  return '<svg viewBox="0 0 24 24" aria-hidden="true" '+(fill?'fill="currentColor"':'fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"')+'>'+shape+'</svg>';
}
document.querySelectorAll('[data-icon]').forEach(el=>el.innerHTML=icon(el.dataset.icon));
function add(parent,tag,cls,text){
  const el=document.createElement(tag); el.className=cls;
  if(text!=null) el.textContent=text;
  parent.append(el);return el;
}
function button(parent,text,fn){
  const el=add(parent,'button','',text);el.type='button';el.onclick=fn;return el;
}
for(let i=0;i<76;i++){
  const el=add($('#stars'),'span','');
  const size=(i%3)+1;
  el.style.cssText='top:'+((i*337)%66)+'%;left:'+((i*173)%100)+'%;width:'+size+'px;height:'+size+'px;animation-delay:-'+(i%8)+'s';
}

let cfg={},tasks=[],journal=[],history=[],mood=0,edit=null,reading=false,pet=false,sleeping=false,pending=false;
let timeout, petTimeout,modalAction;
const now=()=>new Date().toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit',hour12:false});
const stamp=ts=>new Date(ts).toLocaleString('zh-CN',{month:'long',day:'numeric',hour:'2-digit',minute:'2-digit',hour12:false});
const day=()=>new Date().toLocaleDateString('zh-CN',{month:'long',day:'numeric',weekday:'long'});
const greeting=()=>{const h=new Date().getHours();return h<6?'夜深啦':h<11?'早上好':h<14?'中午好':h<18?'下午好':'晚上好'};
function toast(text){
  $('#toast').textContent=text;$('#toast').classList.add('show');clearTimeout(timeout);
  timeout=setTimeout(()=>$('#toast').classList.remove('show'),3200);
}
function confirmAction(text,fn){
  $('#question').textContent=text;modalAction=fn;$('dialog').showModal();
}
$('#no').onclick=()=>$('dialog').close();
$('#yes').onclick=()=>{$('dialog').close();modalAction()};
function go(id){
  document.querySelectorAll('section').forEach(s=>s.classList.toggle('active',s.id===id));
  document.querySelectorAll('[data-tab]').forEach(s=>s.classList.toggle('active',s.dataset.tab===id));
  if(id==='tasks') send('refresh');
  if(id==='chat') bottom();
  if(id==='diary') drawDiary();
  if(id==='memory') memories.open();
}
document.querySelectorAll('[data-tab]').forEach(el=>el.onclick=()=>go(el.dataset.tab));
document.querySelectorAll('.drag').forEach(el=>el.onmousedown=e=>{
  if(!e.target.closest('button') && e.button===0) send('drag');
});
for(const key of ['min','quit','choose','refresh']) $('#'+key).onclick=()=>send(key);
$('#float').onclick=$('#return').onclick=()=>send('pet');
function motion(name){
  sleeping=name==='sleep';window.bear(name);$('#sleep span').textContent=sleeping?'叫醒我':'打个盹';
}
function pat(){
  motion('nod');
  const heart=add($('#scene'),'span','heart','♥');
  heart.style.cssText='top:32%;left:64%';setTimeout(()=>heart.remove(),1400);
}
$('#pat').onclick=pat;
$('#sleep').onclick=()=>motion(sleeping?'wake':'sleep');
$('#model').onmousedown=e=>{if(pet && e.button===0)send('drag')};
$('#model').ondblclick=()=>{if(pet)send('pet')};
$('#model').onclick=()=>{if(!pet)pat()};
$('#summary').onclick=()=>go('tasks');
$('#link').onclick=()=>go('settings');
$('#jot').onclick=()=>{go('diary');$('#note').focus()};
$('#clear').onclick=()=>confirmAction('清空本机聊天记录并开始新对话？云端历史会保留。',()=>send('clear'));
$('#day').textContent='今天  ·  '+day();
function save(){send('save',{journal:JSON.stringify(journal),history:JSON.stringify(history)})}
function bottom(){const el=$('#conversation');el.scrollTop=el.scrollHeight}
function drawChat(){
  const parent=$('#messages');parent.replaceChildren();
  for(const item of history){
    const row=add(parent,'div','message'+(item.me?' me':''));
    let inner=row;
    if(!item.me){
      const avatar=add(row,'img','avatar');avatar.src='avatar.png';avatar.alt='';
      inner=add(row,'div','inner');const sender=add(inner,'div','sender',item.source);
      add(sender,'span','',item.time);
    }
    add(inner,'div','bubble',item.text);
    if(item.me || item.source==='奶油小熊'){
      const mark=button(row,'',()=>memories.capture(item.text,'chat','story'));
      mark.innerHTML=icon('heart');mark.className='tool bookmark';mark.title='存入记忆';
      if(item.me)row.prepend(mark);
    }
  }
  if(pending) add(parent,'p','','奶油小熊正在回复…');
  bottom();
}
function line(text,me=false,source='本机助手'){
  history.push({text,me,source,time:now()});history=history.slice(-160);drawChat();save();
  if(!me){
    motion('talk');
    if(reading){
      speechSynthesis.cancel();
      const speech=new SpeechSynthesisUtterance(text);speech.lang='zh-CN';
      const voice=speechSynthesis.getVoices().find(v=>v.localService && v.lang.startsWith('zh'));
      if(voice){speech.voice=voice;speechSynthesis.speak(speech)}
      else toast('未找到本机中文语音，请检查 Windows 语音包。');
    }
  }
}
function busy(value){
  pending=value;$('#send').innerHTML=icon(value?'x':'send');$('#send').title=value?'停止等待':'发送';
  for(const id of ['clear','connect','disconnect','probe','pairNow']) $('#'+id).disabled=value;
  drawChat();
}
$('#speak').onclick=()=>{
  reading=!reading;$('#speak').classList.toggle('active',reading);
  if(!reading)speechSynthesis.cancel();toast(reading?'将用本机中文语音朗读新回复':'已关闭朗读');
};
for(const char of ['🧸','🍰','✨','🌙','☕','🌻','🥹','🤩','😴','💜','🐾','🎉']){
  button($('#faces'),char,()=>{
    const input=$('#text');input.setRangeText(char,input.selectionStart,input.selectionEnd,'end');input.focus();$('#faces').hidden=true;
  });
}
$('#emoji').onclick=()=>$('#faces').hidden=!$('#faces').hidden;
document.addEventListener('mousedown',e=>{if(!e.target.closest('#emoji,#faces')) $('#faces').hidden=true});
$('#text').onkeydown=e=>{
  if(e.key==='Enter' && !e.shiftKey && !e.isComposing && e.keyCode!==229){
    e.preventDefault();if(!pending)$('#composer').requestSubmit();
  }
};
$('#composer').onsubmit=e=>{
  e.preventDefault();
  if(checking){toast('请等服务检查结束后再发送。');return}
  if(pending){send('cancel');return}
  const text=$('#text').value.trim();if(!text)return;
  if(!cfg.url || /^(codex\s*进度|监工报告)[？?]?$/i.test(text)){
    if(/codex|进度|监工|任务/i.test(text) && !text.startsWith('Codex 会话「')){
      line(text,true);line(report());$('#text').value='';return;
    }
    if(/^(摸摸头|晚安|你好|早安|你好呀)[！!。~～]*$/.test(text)){
      line(text,true);line(text.startsWith('晚安')?'晚安，做个甜甜的梦吧。':'抱抱！我在呢。');$('#text').value='';
      if(text.startsWith('晚安'))motion('sleep');else pat();return;
    }
    toast('草稿已保留，连接成功后请回到聊天发送。');go('settings');return;
  }
  $('#text').value='';line(text,true);busy(true);send('chat',{text});
};

function state(r){
  if(r.state==='started' && Date.now()-Date.parse(r.updated)>600000) return 'quiet';
  return r.state;
}
const names={started:'近期有活动',complete:'本轮结束',stopped:'本轮中断',quiet:'暂无新记录',unknown:'状态未知'};
function report(){
  if(!cfg.monitor)return '本机监工已暂停。';
  const r=tasks.find(t=>t.id===cfg.watch)||tasks[0];
  return r ? r.title+' · '+names[state(r)]+'，最近记录于 '+stamp(r.updated)+'。' : '当前项目还没有可读的 Codex 会话。';
}
function drawTasks(){
  const focus=tasks.find(t=>t.id===cfg.watch);
  const newest=focus||tasks[0];
  $('#summary').innerHTML='<i>'+icon('terminal')+'</i><div><b>Codex 监工</b><small></small></div><i>'+icon('arrow')+'</i>';
  $('#summary small').textContent=!cfg.monitor?'已暂停 · 查看设置':newest?
    (focus?'关注的会话':'最近会话')+' · '+names[state(newest)]+' · '+stamp(newest.updated):'查看本机任务与最近进度';
  $('#project').textContent=cfg.project;$('#project').title=cfg.project;
  $('#alerts').textContent=cfg.notify?'关闭通知':'开启通知';$('#alerts').disabled=!cfg.monitor;
  $('#scanInfo').textContent=cfg.monitor?('最近检查 '+now()+' · 每 12 秒刷新 · 仅显示所选目录。'+
        (cfg.watch?'只提醒关注的会话。':'关注后只提醒该会话。')):'已暂停读取，请在设置里开启。';
  const host=$('#rows');host.replaceChildren();
  if(!tasks.length){
    const empty=add(host,'div','empty');add(empty,'i').innerHTML=icon('terminal');
    add(empty,'span','',cfg.monitor?'这个目录下还没有可读的 Codex 会话':'监工已暂停');
    button(empty,cfg.monitor?'选择其他目录':'打开设置',()=>cfg.monitor?send('choose'):go('settings'));
  }
  if(cfg.watch && !focus) button(host,'关注的会话暂不可见，取消关注',()=>send('watch',{id:''}));
  for(const item of [...tasks].sort((a,b)=>Number(b===focus)-Number(a===focus))){
    const row=add(host,'div','task'+(item===focus?' focus':''));const top=add(row,'div','row');
    const title=add(top,'b','',item.title);title.title=item.title;
    button(top,item===focus?'取消关注':'关注',()=>send('watch',{id:item===focus?'':item.id}));
    const info=add(row,'div','stamp');add(info,'span','state '+state(item),names[state(item)]);
    add(info,'span','',stamp(item.updated));add(info,'span','','#'+item.id.slice(-6));
    if(cfg.url)button(info,'放入草稿',()=>{
      const input=$('#text');
      input.value+=(input.value?'\n':'')+'Codex 会话「'+item.title+'」 · '+names[state(item)]+' · '+stamp(item.updated)+'\n';
      go('chat');input.focus();toast('已填入草稿，请核对后再发送');
    }).style.marginLeft='auto';
  }
  if(tasks.length)add(host,'p','','根据本机日志估计活动状态。「本轮结束」只说明 Codex 结束了这轮回复，测试结果需在 Codex 中确认。');
}
$('#refresh').onclick=()=>{send('refresh');toast('正在检查本机记录')};
const moods=['😊','🥰','😐','😔','😴'];
moods.forEach((m,i)=>button($('#moods'),m,()=>{mood=i;drawDiary()}));
function resetDraft(){edit=null;mood=0;$('#note').value='';drawDiary()}
$('#abandon').onclick=resetDraft;
function drawDiary(){
  $('#abandon').hidden=edit===null;
  $('#date').textContent=edit!==null?'编辑日记':day();
  [...$('#moods').children].forEach((b,i)=>b.classList.toggle('chosen',i===mood));
  const host=$('#entries');host.replaceChildren();
  if(!journal.length)add(host,'div','empty','写下第一篇日记，留给以后的自己。');
  journal.forEach((entry,i)=>{
    const row=add(host,'div','entry'),top=add(row,'div','row');
    add(top,'b','',moods[entry.mood]+'  '+new Date(entry.at).toLocaleString('zh-CN'));
    button(top,'记住',()=>memories.capture(entry.text,'journal','story'));
    button(top,'编辑',()=>{edit=i;mood=entry.mood;$('#note').value=entry.text;drawDiary();$('#diary').scrollTop=0;$('#note').focus()}).className='editEntry';
    button(top,'删除',()=>confirmAction('删除这篇日记？此操作无法撤销。',()=>{
      journal.splice(i,1);if(edit===i)resetDraft();else if(edit!==null && i<edit)edit--;
      save();drawDiary();
    }));
    add(row,'div','',entry.text);
  });
}
$('#journal').onsubmit=e=>{
  e.preventDefault();const text=$('#note').value.trim();if(!text)return;
  if(edit===null)journal.unshift({mood,text,at:Date.now()});else Object.assign(journal[edit],{text,mood});
  save();resetDraft();motion('nod');toast('已记下这一天');
};

function prefs(){send('preferences',{monitor:$('#monitor').checked,notify:$('#notify').checked})}
$('#alerts').onclick=()=>{$('#notify').checked=!cfg.notify;prefs()};
$('#monitor').onchange=$('#notify').onchange=prefs;
$('#disconnect').onclick=()=>confirmAction('断开本机连接并停止同步？服务器上的配对授权会保留。',()=>send('disconnect'));
$('#pairNow').onclick=()=>{
  if(pending||checking)return;
  checkingCloud(true);$('#pairResult').hidden=false;$('#pairResult').textContent='正在核验服务器身份及 Hermes 接口…';
  send('pair',{share:$('#share').checked});
};
$('#share').onchange=()=>{if(cfg.provider==='paired')send('share',{enabled:$('#share').checked})};
let identity='',checking=false;
function showKey(path){
  identity=path;
  $('#keyName').textContent=path?path.split(/[\\/]/).pop():'使用 Windows 默认密钥或 ssh-agent';
  $('#resetKey').hidden=!path;
}
$('#pickKey').onclick=()=>send('identity');
$('#resetKey').onclick=()=>showKey('');
function formMode(){
  const ssh=$('#transport').value==='ssh',hermes=$('#provider').value==='hermes';
  $('#sshFields').disabled=$('#sshFields').hidden=!ssh;
  $('#directFields').hidden=$('#url').disabled=ssh;
  $('#agentField').hidden=$('#agent').disabled=hermes;
  $('#secretLabel').textContent=hermes?'Hermes API_SERVER_KEY':'OpenClaw 网关令牌';
  $('#hint').textContent=hermes?'先开启 Hermes API 服务。「检查服务」不发送密钥。桌面端使用独立会话，不同步微信记录。':'请在私有网关开启 chatCompletions，令牌具有网关操作权限。';
  $('#token').value='';$('#result').textContent='';
}
$('#provider').onchange=()=>{
  $('#apiPort').value=$('#provider').value==='hermes'?'8642':'18789';
  $('#url').value='';formMode();
};
$('#transport').onchange=formMode;
function checkingCloud(active){
  checking=active;$('#gateway').inert=active;$('#paired').inert=active;$('#send').disabled=active;
}
$('#gateway').onsubmit=e=>{
  e.preventDefault();if(checking || pending)return;
  const probe=e.submitter?.id==='probe';
  if(!probe && !$('#token').value.trim()){$('#result').textContent='请先填写密钥。';$('#token').focus();return}
  checkingCloud(true);$('#result').textContent=probe?'正在检查服务…':'正在验证密钥…';
  send(probe?'probe':'connect',{url:$('#url').value,agent:$('#agent').value.trim(),token:probe?'':$('#token').value,
    provider:$('#provider').value,tunnel:$('#transport').value==='ssh',host:$('#host').value.trim(),
    user:$('#user').value.trim(),port:$('#port').value,apiPort:$('#apiPort').value,identity});
};
function config(data){
  const paired=data.provider==='paired';
  $('#paired').hidden=!data.canPair;
  $('#pairNow').textContent=paired?'重新验证':'连接并验证';
  $('#pairedState').textContent=paired?'已配对':'等待连接';
  if(paired)$('#share').checked=data.shareProgress;
  if(!data.shareProgress)$('#syncState').textContent=paired?'未同步':'';
  if(data.shareProgress && !cfg.shareProgress)$('#syncState').textContent='等待首次同步';
  if(data.url!==cfg.url || data.agent!==cfg.agent || data.provider!==cfg.provider || JSON.stringify(data.ssh)!==JSON.stringify(cfg.ssh)){
    $('#other').open=!data.canPair||(!paired&&!!data.url);
    $('#pairResult').hidden=true;
    $('#provider').value=data.url&&!paired?data.provider:'hermes';
    $('#transport').value=data.url&&!data.ssh&&!paired?'url':'ssh';
    $('#url').value=(paired||data.ssh)?'':data.url;$('#agent').value=data.provider==='openclaw'?data.agent:'default';
    $('#host').value=data.ssh?.host||'';$('#user').value=data.ssh?.user||'ubuntu';
    $('#port').value=data.ssh?.port||22;$('#apiPort').value=data.ssh?.apiPort||8642;
    showKey(data.ssh?.identity||'');formMode();
  }
  cfg=data;
  memories.configure();
  $('#mode').textContent=cfg.url?(cfg.provider==='openclaw'?'OpenClaw':'Hermes'):'本地模式';$('#mode').classList.toggle('online',!!cfg.url);
  $('#greeting').textContent=greeting()+'，我在这儿陪你。 ✨\n'+
    (cfg.url?'今天想从哪里开始？':'可以问我「Codex 进度」，也可以连上云端聊聊天。');
  $('#link span').textContent=cfg.url?'云端设置':'连接云端';
  $('#cloudState').textContent=cfg.url?'已配置':'未连接';$('#disconnect').hidden=!cfg.url;
  $('#monitor').checked=cfg.monitor;$('#notify').checked=cfg.notify;$('#notify').disabled=!cfg.monitor;
  drawTasks();
}
window.chrome.webview.addEventListener('message',({data:d})=>{
  switch(d.type){
    case 'init':journal=JSON.parse(d.journal);history=JSON.parse(d.history);memories.init(d.memories);drawDiary();drawChat();break;
    case 'memory':memories.receive(d);break;
    case 'config':config(d);break;
    case 'tasks':tasks=d.rows;drawTasks();break;
    case 'pet':pet=d.pet;document.body.classList.toggle('pet',pet);if(!pet)bottom();break;
    case 'navigate':go(d.tab);break;
    case 'clear':history=[];drawChat();break;
    case 'alert':
      $('#petLabel').textContent=d.text;$('#petLabel').classList.add('show');clearTimeout(petTimeout);
      petTimeout=setTimeout(()=>{$('#petLabel').classList.remove('show');$('#petLabel').textContent='双击我回到小屋'},4500);
      toast(d.text);motion('nod');break;
    case 'identity':showKey(d.path);break;
    case 'probed':checkingCloud(false);$('#result').textContent=d.text;break;
    case 'shared':if(cfg.shareProgress)$('#syncState').textContent=d.text;break;
    case 'connected':checkingCloud(false);$('#token').value='';
      if(cfg.provider==='paired'){$('#pairResult').hidden=false;$('#pairResult').textContent=d.text}
      else $('#result').textContent=d.text;
      motion('nod');break;
    case 'reply':busy(false);line(d.text,false,'奶油小熊');break;
    case 'error':
      if(d.action==='memory')memories.error(d.text);
      else if(d.action==='pair'){checkingCloud(false);$('#pairResult').hidden=false;$('#pairResult').textContent=d.text}
      else if(d.action==='connect'||d.action==='probe'){checkingCloud(false);$('#result').textContent=d.text}
      else if(d.action==='chat'){busy(false);line(d.text,false,'连接提示')}
      else toast(d.text);
      break;
    case 'notice':toast(d.text);break;
  }
});
