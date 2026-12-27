'use strict';
const innerMind=(()=>{
  const panel=$('#mind'),body=$('#mindBody');
  const signal=action=>send('mind',{action});
  const gestures={
    '好奇满满':['look','think','puzzled'],'有点困':['yawn','dream','stretch'],
    '心花怒放':['smile','proud','shy'],'暖洋洋':['smile','dream','shy'],
    '元气满满':['stretch','look','proud'],'悠闲自在':['dream','look','stretch','smile']
  };
  const wishes={
    pat:['摸摸头',()=>pat()],sleep:['打个盹',()=>motion('sleep')],
    read:['一起读笔记',()=>{go('explore');send('explore',{change:{action:'read'}})}],
    jot:['写日记',()=>$('#jot').click()],chat:['去聊天',()=>{go('chat');$('#text').focus()}],
    step:['去成长页',()=>{go('diary');growth.open('grow')}]
  };
  let data,tab='now',onlyDone=false;
  const btn=(el,text,fn,cls='small')=>{const b=button(el,text,fn);b.className=cls;return b};
  const latest=()=>data.mind.thoughts[0];
  function choose(next){tab=next;panel.scrollTop=0;draw()}
  $('#showMind').onclick=()=>go('mind');
  $('#mindBack').onclick=()=>go('companion');
  $('#mindSettings').onclick=()=>choose(tab==='options'?'now':'options');
  document.querySelectorAll('[data-mind]').forEach(b=>b.onclick=()=>choose(b.dataset.mind));

  function now(m){
    const entry=latest(),sky=add(body,'div','mindSky');
    sky.dataset.tone=m.paused?'still':m.energy<40?'dusk':m.joy>=82?'warm':'day';
    const skyArt=add(sky,'div','mindOrbit');
    skyArt.setAttribute('aria-hidden','true');
    skyArt.innerHTML='<div><i></i><i></i><b>ᴗ</b></div><span>✦</span><span>✧</span><span>✦</span>';
    add(sky,'small','',m.paused?'暂停中':entry?stamp(entry.at)+' · '+entry.reason:'奶油小熊');
    add(sky,'h2','',m.paused?'暂停记录':data.mood);
    add(sky,'p','',m.paused?'暂停期间不会记录互动，也不会产生新心声。':entry?.text||'下一次互动时，我会写下新的心声。');
    if(m.paused){btn(sky,'继续记录',()=>signal('resume'));return}
    if(data.canReflect)btn(sky,'想一想',()=>signal('reflect'),'small reflectNow');
    const levels=add(body,'div','mindLevels');
    for(const [label,value] of [['心情',m.joy],['精力',m.energy],['好奇心',m.wonder]]){
      const scale=add(levels,'div',''),row=add(scale,'div','row');
      add(row,'span','',label);add(row,'b','',Math.round(value));
      const meter=add(scale,'progress','');
      meter.max=100;meter.value=value;meter.setAttribute('aria-label',label);
    }
    const card=add(body,'div','card mindWish'),top=add(card,'div','row');
    add(top,'b','','✦  小小心愿');
    if(m.wish)btn(top,'换一个',()=>signal('swap'),'mindLink');
    if(entry?.fulfilled)add(card,'small','mindDone','✓ 已实现 · '+entry.fulfilled);
    const row=add(card,'div','row');
    add(row,'strong','',data.wishText||'让我想一想…');
    if(m.wish==='chat'&&!data.chats){
      btn(row,'换个心愿',()=>signal('swap'));
    }else if(wishes[m.wish]){
      const [label,fn]=wishes[m.wish];
      btn(row,label,fn,'primary').disabled=m.wish==='sleep'&&sleeping;
    }else btn(row,'许个愿',()=>signal('swap'));
    const traits=add(body,'div','mindTrait');
    add(traits,'b','','性格倾向 · '+data.trait);
    btn(traits,'已实现 '+m.completed+' 个心愿  ›',()=>{onlyDone=true;choose('past')},'mindLink');
    add(body,'small','mindFoot','心声由本机规则生成，仅保存在这台电脑上。');
  }
  function past(m){
    const head=add(body,'div','row mindFilter');
    add(head,'small','','最近 '+m.thoughts.length+' 条心声');
    const filter=btn(head,onlyDone?'查看全部':'只看心愿达成',()=>{onlyDone=!onlyDone;draw()});
    filter.setAttribute('aria-pressed',onlyDone);
    const entries=m.thoughts.filter(t=>!onlyDone||t.fulfilled);
    if(!entries.length)add(body,'div','empty',onlyDone?'最近的心声中还没有达成的心愿。':'还没有留下心声。');
    for(const t of entries){
      const item=add(body,'div','mindNote'),row=add(item,'div','row');
      add(row,'b','',t.mood);add(row,'small','',stamp(t.at)+' · '+t.reason);
      if(t.kind==='reflect')add(item,'small','mindReflect','✧ 小熊的遐想');
      add(item,'p','',t.text);
      if(t.fulfilled)add(item,'small','mindDone','✓ 已实现 · '+t.fulfilled);
    }
  }
  function options(m){
    const card=add(body,'div','card'),row=add(card,'div','row');
    add(row,'b','','本机心声 · '+(m.paused?'已暂停':'记录中'));
    btn(row,m.paused?'继续记录':'暂停记录',()=>signal(m.paused?'resume':'pause'));
    add(card,'p','','小熊根据作息和互动类型调整心情、精力与好奇心。安静约 90 分钟后，它会自己写下一句心声。有新互动时也可以点「想一想」，回顾过去一天里还没回想过的事。经常做的事会影响性格倾向和心愿，换掉心愿没有惩罚。');
    add(card,'p','','只保留最近 60 条心声、各类互动的累计次数和最近时间等状态。不读取聊天或日记正文，不发送到云端。暂停后保留原有记录，桌宠不再按心情选择动作。');
    add(card,'p','',data.chats?'关闭成长页的对话记录后，聊天不再影响心情。':'成长页已关闭对话记录，聊天不影响心情。');
    btn(card,'清空内心世界',()=>confirmAction('清空心声、心愿与性格倾向，并重置各项数值？不会删除日记或聊天记录。',()=>signal('clear')));
  }
  function draw(){
    if(!data)return;
    for(const b of document.querySelectorAll('[data-mind]'))b.setAttribute('aria-pressed',b.dataset.mind===tab);
    $('#mindSettings').textContent=tab==='options'?'返回':'偏好';
    body.replaceChildren();
    ({now,past,options})[tab](data.mind);
  }
  function receive(d){
    const before=data?.mind;
    data=d;
    const m=d.mind;
    window.bearMood=m.paused?null:{label:d.mood,actions:gestures[d.mood]};
    $('#mindMood').textContent=m.paused?'已暂停':d.mood;
    $('#mindHint').textContent=m.paused?'点开查看过去的心声':latest()?.text||'看看我在想什么';
    if(d.action==='clear'){onlyDone=false;toast('已清空内心世界')}
    if(panel.classList.contains('active')){
      if(d.action!=='tick'||tab==='now'||before?.sequence!==m.sequence)draw();
      if(before && m.completed>before.completed)toast('心愿实现啦！');
    }
  }
  return {receive,open(){onlyDone=false;choose('now')},hear(){
    petMessage(!data||data.mind.paused?'心声记录已暂停':latest()?.text||'我还在想呢…');
  }};
})();
