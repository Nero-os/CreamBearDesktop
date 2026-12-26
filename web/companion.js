'use strict';
const companion=(()=>{
  const privacy=$('#privacyDialog'),editor=$('#slotDialog');
  const switches={apps:'allowApps',idle:'allowIdle',screen:'allowScreen',mic:'allowMic',
    files:'allowFiles',autoQuiet:'autoQuiet',quietCoding:'quietCoding'};
  const categories={coding:'编程工具',meeting:'会议应用',game:'游戏',other:'正在使用',unknown:'暂时读不到'};
  const format=m=>String(Math.floor(m/60)).padStart(2,'0')+':'+String(m%60).padStart(2,'0');
  const minutes=t=>{const [h,m]=t.split(':').map(Number);return h*60+m};
  let status={},options={},items=[],deferred=0,editing=-1;
  function update(changes){
    options={...options,...changes};
    if(!options.idle)options.breakMinutes=0;
    send('companion',{options});
  }
  function open(){
    if(!privacy.open)privacy.showModal();
    privacy.scrollTop=0;
  }
  function reports(){
    privacy.close();go('settings');$('#reportSettings').scrollIntoView();
  }
  $('#privacy').onclick=$('#privacyLink').onclick=$('#appSense').onclick=$('#idleSense').onclick=open;
  $('#privacyDone').onclick=$('#closePrivacy').onclick=()=>privacy.close();
  $('#monitorLink').onclick=reports;
  $('#taskSense').onclick=()=>{
    if(!cfg.monitor){reports();return}
    go('tasks');$('[data-view=board]').click();
    if(tasks.some(t=>attention(t.state))){$('#taskFilter').value='attention';drawTasks()}
  };
  for(const [key,id] of Object.entries(switches)){
    $('#'+id).onchange=e=>update({[key]:e.target.checked});
  }
  $('#disableSensing').onclick=()=>update({apps:false,idle:false});
  $('#breakMinutes').onchange=e=>update({breakMinutes:Number(e.target.value)});
  $('#focusStart').onclick=()=>send('focus',{minutes:25});
  $('#focusHour').onclick=()=>send('focus',{minutes:60});
  $('#focusEnd').onclick=()=>send('focus',{minutes:0});
  function editSlot(index){
    editing=index;
    const slot=options.slots[index];
    $('#slotTitle').textContent=slot?'编辑免打扰时段':'添加免打扰时段';
    $('#slotName').value=slot?.label??'';
    $('#slotStart').value=format(slot?.start??750);
    $('#slotEnd').value=format(slot?.end??810);
    $('#slotDays').value=slot?.weekdays?'weekdays':'daily';
    $('#slotHint').textContent='结束时间早于开始时间时，延续至次日。';
    editor.showModal();$('#slotName').focus();
  }
  $('#newSlot').onclick=()=>editSlot(-1);
  $('#slotCancel').onclick=()=>editor.close();
  $('#slotEditor').onsubmit=e=>{
    e.preventDefault();
    const slot={label:$('#slotName').value.trim(),weekdays:$('#slotDays').value==='weekdays',
      start:minutes($('#slotStart').value),end:minutes($('#slotEnd').value)};
    if(!slot.label||slot.start===slot.end){
      $('#slotHint').textContent='请填写名称，开始与结束时间不能相同。';return;
    }
    const slots=options.slots.slice();
    slots[editing===-1?slots.length:editing]=slot;
    slots.sort((a,b)=>a.start-b.start);
    editor.close();update({slots});
  };
  function drawSlots(){
    const host=$('#slotList');host.replaceChildren();
    const slots=options.slots||[];
    $('#newSlot').disabled=slots.length>=12;
    if(!slots.length)add(host,'div','slotEmpty','还没有固定时段。可以把午休、会议或专注时间留给自己。');
    slots.forEach((slot,i)=>{
      const row=add(host,'div','row slotRow'),name=add(row,'div','');
      add(name,'b','',slot.label);
      add(name,'small','',(slot.weekdays?'周一至周五':'每天')+' · '+format(slot.start)+' – '+
        (slot.start>slot.end?'次日 ':'')+format(slot.end));
      button(row,'编辑',()=>editSlot(i));
      button(row,'删除',()=>confirmAction('删除「'+slot.label+'」这个时段？',()=>{
        update({slots:slots.filter((_,j)=>i!==j)});
      }));
    });
  }
  function drawInbox(){
    const host=$('#feedList'),enabled=cfg.monitor&&cfg.notify;
    host.replaceChildren();
    $('#feedCount').textContent=items.length?'· '+items.length:'';
    $('#feedAction').textContent=!enabled?'设置提醒':items.length?'清空记录':'查看监工';
    $('#feedAction').onclick=!enabled?reports:items.length?
      ()=>confirmAction('清空本次运行的提醒记录和待汇总提醒？Codex 任务不受影响。',()=>send('clearInbox')):()=>go('tasks');
    $('#feedHint').textContent=!enabled?'开启监工和 Windows 桌面提醒后，静音期间的任务动态会留在这里。':
      deferred?'已暂存 '+deferred+' 条，恢复后合并提醒一次。':items.length?'本次运行仅保留最近 40 条，退出即清空。':'暂时没有新的 Codex 动态。';
    for(const item of items){
      const row=add(host,'div','row feedRow');
      add(row,'small','',item.time);add(row,'span','',item.title);add(row,'b','',item.message);
    }
  }
  function sense(id,label,detail){
    const b=$('#'+id+' b');b.textContent=b.title=label;
    $('#'+id+' small').textContent=detail;
  }
  function draw(){
    const now=new Date(),s=status;
    $('#localClock').textContent=format(now.getHours()*60+now.getMinutes());
    const dial=$('.dial');
    dial.style.setProperty('--hour',(now.getHours()*30+now.getMinutes()/2)+'deg');
    dial.style.setProperty('--minute',now.getMinutes()*6+'deg');
    $('#presenceCard').classList.toggle('calm',!!s.quiet);
    $('#quietDot').hidden=!s.quiet;
    $('#focusBadge').textContent=s.quiet?'免打扰':'正常陪伴';
    $('#presenceTitle').textContent=s.until?'还有 '+s.focusMinutes+' 分钟':s.quiet?s.reason:
      s.category==='coding'?'陪你写代码':s.idleMinutes>=1?'等你回来':'我在这里陪你';
    $('#presenceDetail').textContent=s.quiet?(s.until?'专注至 '+s.until+' · ':'')+
      (deferred?'暂存了 '+deferred+' 条提醒':'桌面提醒已暂缓'):
      !options.apps&&!options.idle?'自动感知已关闭，仍可手动开始专注。':
      s.tuck?'已收起桌宠':options.breakMinutes?'已活跃 '+s.activeMinutes+' 分钟 · 每 '+options.breakMinutes+' 分钟提醒休息':'需要安静一会儿时，随时可以开始专注。';
    $('#focusHour').hidden=$('#focusStart').hidden=!!s.until;
    $('#focusEnd').hidden=!s.until;
    sense('appSense',options.apps?s.app||'未知':'未开启',options.apps?
      (s.fullScreen?'全屏 · ':'')+categories[s.category]:'按需授权');
    sense('idleSense',options.idle?s.idleMinutes==null?'不可用':s.idleMinutes>=5?'已离开':s.idleMinutes?'短暂休息':'活跃中':'未开启',
      options.idle?s.idleMinutes==null?'暂时读不到':s.idleMinutes?'空闲 '+s.idleMinutes+' 分钟':'刚刚有操作':'按需授权');
    const waiting=tasks.filter(t=>t.state==='waiting').length,other=tasks.filter(t=>attention(t.state)).length;
    sense('taskSense',!cfg.monitor?'已暂停':waiting?waiting+' 个待回复':other?other+' 个需留意':tasks.length?'暂无异常':'暂无会话',
      !cfg.monitor?'监工设置':waiting?'可能需要你确认':'查看监工');
  }
  function configure(){
    options=cfg.companion;
    for(const [key,id] of Object.entries(switches))$('#'+id).checked=options[key];
    $('#appRules').hidden=!options.apps;
    $('#quietCoding').disabled=!options.autoQuiet;
    $('#restRule').hidden=!options.idle;
    $('#breakMinutes').value=options.breakMinutes;
    $('#monitorLink span').textContent=(cfg.monitor?'已开启':'已关闭')+' ›';
    $('#disableSensing').disabled=!options.apps&&!options.idle;
    document.body.classList.toggle('micBlocked',!options.mic);
    document.body.classList.toggle('filesBlocked',!options.files);
    document.body.classList.toggle('screenBlocked',!options.screen);
    draw();drawSlots();drawInbox();
  }
  setInterval(()=>{if($('#companion').classList.contains('active'))draw()},10000);
  return {draw,configure,open,
    error(text){configure();if(privacy.open)privacy.close();toast(text)},
    presence(s){
      status=s;window.companionQuiet=s.quiet;
      if(s.quiet)media.hush();
      draw();
    },
    inbox(data){items=data.items;deferred=data.deferred;drawInbox();draw()}
  };
})();
