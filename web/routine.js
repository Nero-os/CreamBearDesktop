'use strict';
const routine=(()=>{
  const body=$('#routineBody'),status=$('#routineStatus'),refresh=$('#syncRoutine');
  let data=null,tab='today',busy=false,draft=null;
  const clock=h=>String(h).padStart(2,'0')+':00';
  const tabs=document.querySelectorAll('[data-routine]');
  function waiting(flag){
    busy=flag;refresh.disabled=flag;
    tabs.forEach(b=>b.disabled=flag);
    body.querySelectorAll('button,input').forEach(b=>b.disabled=flag);
  }
  function error(text){
    if(cfg.provider!=='paired'){data=null;$('#cloudDays').hidden=true}
    waiting(false);
    status.textContent=text+'  刷新可核对服务器状态。';
    $('#routineHelp').hidden=!!data;
    if(data)draw();
  }
  function load(){
    if(busy)return;
    if(cfg.provider!=='paired'){
      data=null;$('#cloudDays').hidden=true;$('#routineHelp').hidden=false;
      status.textContent='请先连接已配对的腾讯云 Hermes。';return;
    }
    waiting(true);status.textContent='正在读取云端生活记录…';
    send('routine',{action:'list'});
  }
  function receive(state){
    const saved=!!draft && busy;
    data=state;draft=null;
    waiting(false);
    $('#cloudDays').hidden=false;$('#routineHelp').hidden=true;
    status.textContent=state.healthy?'':'定时器最近 15 分钟没有报到，日程可能已停。';
    if(saved)toast('云端生活设置已保存');
    draw();
  }
  function summary(){
    const {day,now,plan,options,events,cards}=data;
    const done=events.filter(e=>e.day===day).length,next=plan.find(p=>p.due);
    $('#cloudTime').textContent=day+'　'+now+' 北京时间 · '+(!options.enabled?'已暂停':data.healthy?'定时器在线':'等待定时器');
    $('#nextPlan').textContent=!options.enabled?'小熊在休息':next?'下一项　'+clock(next.hour)+' '+next.name:
      done>=options.limit?'今天已达到活动上限':'今天没有待办了';
    $('#cloudCount').textContent='今日已记录 '+done+' 次　·　收藏了 '+cards.length+' 张卡片';
  }
  function today(){
    const box=add(body,'div','card routineList');
    for(const p of data.plan){
      const e=data.events.find(e=>e.day===data.day && e.hour===p.hour);
      const row=add(box,'div','planRow '+(e?'done':p.due?'due':'off'));
      add(row,'time','',clock(p.hour));
      const cell=add(row,'div','');
      const line=add(cell,'div','row');
      add(line,'b','',p.name);
      add(line,'small','',e?'✓ '+e.stamp+'  '+e.delivery:!data.options.enabled?'已暂停':
        !p.scheduled?'未安排':p.due?'待执行':p.hour<Number(data.now.slice(0,2))?'已过时段':'次数受限');
      if(e)add(cell,'p','',e.body);
    }
    add(body,'p','','电脑关机后仍按北京时间执行。页面显示刷新时的快照，修改安排请到「生活设置」。');
  }
  function archive(){
    const list=[...new Set(data.events.map(e=>e.day))];
    if(!list.length)add(body,'p','','还没有活动。每天的第一条云端记录会开启新的一页。');
    for(const day of list){
      const box=add(body,'details','card cloudEntry');
      const entries=data.events.filter(e=>e.day===day);
      add(box,'summary','',day+'　·　'+entries.length+' 条经历');
      box.open=day===list[0];
      for(const e of entries){
        add(box,'b','',e.stamp+'　'+data.plan.find(p=>p.hour===e.hour).name);
        add(box,'p','',e.body);
      }
    }
    add(body,'p','','云端保留最近 30 天的活动。夜记只总结实际执行的项目，与本机日记分开。');
  }
  function cards(){
    add(body,'p','','来自内置知识卡库。按兴趣轮换，先选最久没看的方向，再选未读或最久没复习的卡片。');
    if(!data.cards.length)add(body,'b','','完成第一次兴趣学习后，第一张卡片就会出现在这里。');
    for(const c of data.cards){
      const box=add(body,'div','card cloudLesson');
      add(box,'small','',c.topic+'　·　'+c.stamp+'　·　读过 '+c.count+' 次');
      add(box,'h3','',c.title);add(box,'div','',c.body);
      const more=button(box,'带到好奇心小站追问 ›',()=>{go('explore');explore.ask(c.title)});
      more.className='expLink';
    }
  }
  function prefs(){
    if(!draft)draft=structuredClone(data.options);
    const f=add(body,'form','card cloudPrefs');
    function toggle(key,text){
      const el=add(add(f,'label','row',text),'input','');
      el.type='checkbox';el.checked=draft[key];el.name=key;
      el.onchange=()=>draft[key]=el.checked;
    }
    toggle('enabled','开启云端自主生活');
    add(f,'p','','关闭后停止后续活动，保留已有记录。退出桌面或断开配对不会暂停日程。');
    const line=add(f,'label','row','每日活动上限（1～7 次）');
    const limit=add(line,'input','');limit.type='number';limit.min=1;limit.max=7;limit.required=true;limit.value=draft.limit;
    limit.oninput=()=>draft.limit=Number(limit.value);
    add(f,'b','','兴趣方向');
    const row=add(f,'div','topicChoices');
    for(const name of data.topics){
      const b=button(row,name,()=>{
        draft.topics=draft.topics.includes(name)?draft.topics.filter(t=>t!==name):[...draft.topics,name];
        b.setAttribute('aria-pressed',String(draft.topics.includes(name)));
      });
      b.setAttribute('aria-pressed',String(draft.topics.includes(name)));
    }
    toggle('memory','晨间统计已确认的共享记忆条数');
    toggle('tasks','查看已同步的 Codex 状态');
    if(!cfg.shareProgress)add(f,'p','','本机监工同步未开启，云端无法获取新的任务状态。');
    toggle('weixin','20 点向默认微信会话发送一张知识卡');
    add(f,'p','','不调用付费模型，不执行桌面命令。次数有限时优先安排已授权的微信分享、夜记和学习。微信独立于桌面免打扰，错过 20:15 不补发。');
    const save=add(add(f,'div','end'),'button','primary','保存到云端');save.type='submit';
    f.onsubmit=e=>{
      e.preventDefault();
      if(!draft.topics.length){toast('请至少选择一个兴趣方向');return}
      const submit=()=>{
        waiting(true);status.textContent='正在保存…';
        send('routine',{action:'save',rev:data.rev,options:draft});
      };
      if(draft.weixin&&draft.enabled&&!(data.options.weixin&&data.options.enabled))
        confirmAction('允许小熊每天北京时间 20 点向 Hermes 默认微信会话发送一张内置知识卡？电脑关机后仍会发送，可在这里关闭。',submit);
      else submit();
    };
  }
  function draw(){
    summary();body.replaceChildren();
    tabs.forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.routine===tab)));
    ({today,cards,archive,prefs})[tab]();
  }
  tabs.forEach(b=>b.onclick=()=>{tab=b.dataset.routine;draw();$('#routine').scrollTop=0});
  $('#showRoutine').onclick=()=>go('routine');
  $('#backHome').onclick=()=>go('companion');
  $('#routineLink').onclick=()=>go('settings');
  refresh.onclick=()=>{draft=null;load()};
  return {receive,error,open(){
    if(busy)return;
    tab='today';data=null;draft=null;$('#cloudDays').hidden=true;$('#routineHelp').hidden=true;
    $('#routine').scrollTop=0;load();
  }};
})();
