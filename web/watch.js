'use strict';
const names={started:'进行中',complete:'本轮结束',stopped:'已中断',error:'本轮报错',quiet:'暂无新记录',waiting:'可能待回复',unknown:'状态未知'};
const attention=s=>['stopped','error','waiting','quiet'].includes(s);
const closedRound=r=>['stopped','complete','error'].includes(r.state);
const dateKey=(value=new Date())=>{
  const t=new Date(value);
  return [t.getFullYear(),String(t.getMonth()+1).padStart(2,'0'),String(t.getDate()).padStart(2,'0')].join('-');
};
const hints={
  waiting:'有提问超过 30 秒未检测到回复，请查看 Codex。其他工作可能仍在进行。',
  quiet:'已经 10 分钟没有新记录。长时间运行的命令也可能出现这种情况。',
  error:'检测到本轮错误。请打开 Codex 检查原因和重试情况。',
  stopped:'本轮中断。请检查已完成的部分，再决定是否继续。',
  unknown:'未读取到完整的轮次状态。'
};
let boardView='board',testing=false,dayIsToday=true,visible=20;
const selectedTask=()=>cfg.watch?tasks.find(t=>t.id===cfg.watch):tasks[0];
const metrics=r=>(r.start?'':'日志不全 · ')+'命令 '+r.commands+' 次'+(r.failures?'（失败 '+r.failures+' 次）':'')+' · 文件改动 '+r.changes+' 次';
function elapsed(r){
  if(!r?.start)return '';
  const sec=Math.max(0,Math.round(((closedRound(r)?Date.parse(r.at):Date.now())-Date.parse(r.start))/1000));
  return sec<60?sec+' 秒':sec<3600?Math.floor(sec/60)+' 分钟':Math.floor(sec/3600)+' 小时 '+Math.floor(sec%3600/60)+' 分钟';
}
function taskText(t,r,state){
  const lines=[t.title+' · '+names[state]+' · '+stamp(closedRound(r)?r.at:t.updated)];
  if(r.start||closedRound(r))lines.push(metrics(r));
  if(hints[state])lines.push(hints[state]);
  if(r.summary)lines.push('Codex 摘录：'+r.summary);
  return lines.join('\n');
}
function report(){
  if(!cfg.monitor)return '本机监工已暂停。';
  const t=selectedTask();
  if(!t)return cfg.watch?'关注的会话暂不可见。':'当前项目还没有可读的 Codex 会话。';
  return taskText(t,t.rounds.at(-1)||{},t.state);
}
function archive(){
  return tasks.flatMap(t=>t.rounds.filter(closedRound).map(r=>({t,r,state:r.state})))
    .sort((a,b)=>Date.parse(b.r.at)-Date.parse(a.r.at));
}
function totals(rows){
  const n=s=>rows.filter(x=>x.state===s).length;
  const sum=k=>rows.reduce((a,x)=>a+x.r[k],0);
  return '结束 '+n('complete')+' 轮 · 中断 '+n('stopped')+' 轮 · 报错 '+n('error')+' 轮\n'+
    '命令 '+sum('commands')+' 次，失败 '+sum('failures')+' 次 · 文件改动 '+sum('changes')+' 次';
}
function dailyText(day,rows=archive().filter(x=>dateKey(x.r.at)===day)){
  if(!cfg.monitor)return '本机监工已暂停。';
  const title=day+' · 开发日报\n';
  if(!rows.length)return title+'没有读取到当天结束、中断或报错的轮次。';
  const result=[title+totals(rows)];
  if(rows.some(x=>!x.r.start))result.push('部分轮次缺少开始记录，操作次数可能偏低。');
  for(const t of new Set(rows.map(x=>x.t))){
    const group=rows.filter(x=>x.t===t);
    const summary=group.find(x=>x.r.summary)?.r.summary;
    result.push(t.title+'\n'+totals(group)+(summary?'\n最近成果摘录 · '+summary:''));
  }
  result.push('按本地日志统计，结束不代表测试通过。');
  return result.join('\n\n');
}
function drawCard(host,{t,r,state}){
  const focused=t.id===cfg.watch;
  const row=add(host,'div','task'+(focused?' focus':''));
  const top=add(row,'div','row');
  const title=add(top,'b','',t.title);title.title=t.title;
  if(boardView==='board')button(top,focused?'取消关注':'关注',()=>send('watch',{id:focused?'':t.id}));
  const info=add(row,'div','stamp');
  add(info,'span','state '+state,names[state]);
  add(info,'span','',stamp(boardView==='board'?t.updated:r.at));
  if(r.start&&state!=='unknown')add(info,'span','',elapsed(r));
  add(info,'span','','#'+t.id.slice(-6));
  if(hints[state])add(row,'div','hint',hints[state]);
  if(r.start||closedRound(r))add(row,'div','measure',metrics(r));
  if(r.summary){
    const excerpt=add(row,'div','excerpt',r.summary);
    excerpt.title='Codex 最终回复摘录，仅本机显示';
  }
  if(cfg.url){
    const draft=button(row,'放入聊天草稿',()=>{
      const input=$('#text');
      const text='Codex 会话「'+t.title+'」 · '+names[state]+' · '+stamp(closedRound(r)?r.at:t.updated)+'\n';
      if(input.value.length+text.length+1>input.maxLength){toast('草稿太长，请先整理');return}
      input.value+=(input.value?'\n':'')+text;
      go('chat');input.focus();toast('只填入标题、状态和时间，请核对后发送');
    });
    draft.className='draft';
  }
}
function drawTasks(){
  const newest=selectedTask();
  $('#summary').innerHTML='<i>'+icon('terminal')+'</i><div><b>Codex 监工</b><small></small></div><i>'+icon('arrow')+'</i>';
  $('#summary small').textContent=!cfg.monitor?'已暂停 · 查看设置':newest?
    (cfg.watch?'关注的会话':'最近会话')+' · '+names[newest.state]+' · '+stamp(newest.updated):cfg.watch?'关注的会话暂不可见':'查看本机任务与最近进度';
  $('#project').textContent=cfg.project;$('#project').title=cfg.project;
  $('#alerts').textContent=cfg.notify?'关闭桌面提醒':'开启桌面提醒';$('#alerts').disabled=!cfg.monitor;
  const host=$('#rows'),stats=$('#stats');
  host.replaceChildren();stats.replaceChildren();
  const daily=boardView==='daily',board=boardView==='board';
  document.querySelectorAll('[data-view]').forEach(b=>b.classList.toggle('chosen',b.dataset.view===boardView));
  stats.hidden=!board||!cfg.monitor;
  $('#taskFilters').hidden=daily;$('#dayPicker').hidden=!daily;
  $('#scanInfo').textContent=cfg.monitor?'每 12 秒检查 · '+(cfg.watch?'仅提醒关注的会话':'提醒全部可见会话')+' · '+(daily?'按结束日期统计已记录的轮次':'仅本机显示成果摘录'):'已暂停读取，请在设置里开启。';
  if(board){
    const groups=[['all','全部会话',tasks.length],['started','进行中',tasks.filter(t=>t.state==='started').length],
      ['attention','需要留意',tasks.filter(t=>attention(t.state)).length],['complete','已结束',tasks.filter(t=>t.state==='complete').length]];
    for(const [key,label,count] of groups){
      const b=button(stats,'',()=>{$('#taskFilter').value=key;visible=20;drawTasks()});
      b.className=key=== $('#taskFilter').value?'chosen':'';
      add(b,'strong','',count);add(b,'small','',label);
    }
  }
  if(cfg.watch&&!newest&&cfg.monitor)button(host,'关注的会话暂不可见，取消关注',()=>send('watch',{id:''})).className='small';
  if(!tasks.length){
    const empty=add(host,'div','empty');add(empty,'i').innerHTML=icon('terminal');
    add(empty,'span','',cfg.monitor?'这个目录下还没有可读的 Codex 会话':'监工已暂停');
    button(empty,cfg.monitor?'选择其他目录':'打开设置',()=>cfg.monitor?send('choose'):go('settings'));return;
  }
  if(daily){
    if(dayIsToday)$('#reportDate').value=dateKey();
    const day=$('#reportDate').value;
    if(!day)return;
    const rows=archive().filter(x=>dateKey(x.r.at)===day);
    const text=dailyText(day,rows);
    const card=add(host,'div','card dailyText');
    if(rows.length){
      button(card,'放入日记草稿',()=>{
        if($('#note').value.trim() || edit!==null){toast('请先保存或取消现有的日记草稿');return}
        if(text.length>8000){toast('日报超过日记长度限制，请选择需要的内容复制');return}
        $('#note').value=text;go('diary');growth.open('manual');$('#note').focus();
      }).className='small';
    }
    const [heading,...groups]=text.split('\n\n');
    add(card,'b','',heading.split('\n')[0]);
    add(card,'div','dailyTotal',heading.split('\n').slice(1).join('\n'));
    for(const group of groups){
      const [label,...details]=group.split('\n');
      if(!details.length){add(card,'p','',label);continue}
      const block=add(card,'div','dailyGroup');
      add(block,'b','',label);
      add(block,'div','measure',details.slice(0,2).join('\n'));
      if(details[2])add(block,'div','excerpt',details[2]);
    }
    return;
  }
  const filter=$('#taskFilter').value,query=$('#taskSearch').value.trim().toLowerCase();
  const all=board?tasks.map(t=>({t,r:t.rounds.at(-1)||{},state:t.state})).sort((a,b)=>
    Number(b.t.id===cfg.watch)-Number(a.t.id===cfg.watch)||Number(attention(b.state))-Number(attention(a.state))):archive();
  const list=all.filter(({t,state})=>t.title.toLowerCase().includes(query)&&
    (filter==='all'||filter===state||(filter==='attention'&&attention(state))));
  for(const item of list.slice(0,visible))drawCard(host,item);
  if(list.length>visible)button(host,'查看更多 · 剩余 '+(list.length-visible),()=>{visible+=20;drawTasks()}).className='small';
  if(!list.length)add(host,'div','empty','没有匹配的记录');
  add(host,'p','','根据近期本机日志估算，历史可能不完整。命令失败可能已修复，本轮结束不代表测试通过。');
}
document.querySelectorAll('[data-view]').forEach(b=>b.onclick=()=>{
  boardView=b.dataset.view;visible=20;$('#taskFilter').value='all';
  $('#taskSearch').value='';drawTasks();
});
$('#taskSearch').oninput=$('#taskFilter').onchange=()=>{visible=20;drawTasks()};
$('#reportDate').onchange=()=>{dayIsToday=false;drawTasks()};
$('#today').onclick=()=>{dayIsToday=true;drawTasks()};
$('#reportSetup').onclick=()=>{go('settings');$('#reportSettings').scrollIntoView({block:'start'})};
$('#backBoard').onclick=()=>{go('tasks');$('[data-view=board]').click()};
function configureReports(){
  const paired=cfg.provider==='paired';
  $('#wxAlert').checked=!!cfg.weixinAlerts;$('#wxDaily').checked=!!cfg.dailyBrief;
  $('#wxAlert').disabled=$('#wxDaily').disabled=!paired||!cfg.monitor;
  $('#testWeixin').disabled=!paired||testing;
  if(!paired)$('#deliveryStatus').textContent='需要配对版 Hermes';
  else if($('#deliveryStatus').textContent==='需要配对版 Hermes')$('#deliveryStatus').textContent='';
}
$('#wxAlert').onchange=$('#wxDaily').onchange=()=>send('reports',{alerts:$('#wxAlert').checked,daily:$('#wxDaily').checked});
$('#testWeixin').onclick=()=>confirmAction('向 Hermes 的微信默认会话发送一条测试提醒？不含任务内容。',()=>{
  testing=true;configureReports();$('#deliveryStatus').textContent='正在发送…';send('testWeixin');
});
