'use strict';

function bearClock(date){
  const m=date.getHours()*60+date.getMinutes();
  return {
    sky:m<360||m>=1200?'night':m<510?'dawn':m<1020?'day':'dusk',
    rest:m>=750&&m<780?'nap':m>=1410||m<420?'night':'',
    sleepy:m>=1320 || m<420
  };
}
const life=(()=>{
  const signals=window.bearSignals,scene=$('#scene'),model=$('#model');
  const menu=$('#lifeMenu'),badge=$('#lifeBadge');
  const labels={nod:'好开心呀',look:'四处张望',stretch:'伸个懒腰',dream:'放空一会儿',yawn:'有点困啦',
    smile:'好耶',puzzled:'咦？',sad:'有点委屈',proud:'得意一下',shy:'有点害羞',wake:'睡醒啦',
    talk:'说给你听',shake:'别挠啦',think:'认真思考',surprised:'吓我一跳'};
  const signs={smile:'♪',proud:'✦',surprised:'!',puzzled:'?',sad:'…',shy:'♥',shake:'!',think:'···',stretch:'✧'};
  const settings={idle:'idleOn',roam:'roamOn',gaze:'gazeOn',routine:'routineOn'};
  let activityAt=Date.now(),stayAwake=0,autoRest='',press=null,held=false,perched=false,working=false;
  let nextIdle=activityAt+14000,nextWalk=activityAt+36000,notice='',until=0,lastTask=null;
  let pendingClick,returnToSettings=false,previousMove='';
  function showMenu(open){
    menu.hidden=!open;
    badge.setAttribute('aria-expanded',String(open));
    if(open){stop();signals.x=signals.y=0}
  }
  function stop(){if(signals.walking)send('halt')}
  function title(){
    const phase=bearClock(new Date());
    document.body.classList.toggle('thinking',(pending||working&&!window.companionQuiet)&&!held&&!sleeping&&Date.now()>=until);
    const text=held?'被拎起来啦':sleeping?(autoRest==='nap'?'午休中':'睡梦中'):
      signals.walking?'散步中':window.voiceActive&&!pending?'语音中':Date.now()<until?notice:pending?'想一想…':window.companionQuiet?'安静陪伴':working?'陪你工作':
      perched?'趴一会儿':phase.sleepy&&cfg.petRoutine?'有点困啦':window.bearMood?.label||'悠闲中';
    if($('#lifeText').textContent!==text)$('#lifeText').textContent=text;
    $('#petSleep').textContent=sleeping?'叫醒我':'打个盹';
    $('#walkNow').textContent=signals.walking?'停下来':'去散步';
    $('#walkNow').disabled=sleeping||perched;
    $('#perch').textContent=perched?'站起来':'趴在桌边';
  }
  function changed(name,automatic,waking){
    if(!automatic){
      activityAt=Date.now();
      if(waking)stayAwake=activityAt+1800000;
      autoRest='';
    }
    if(name==='sleep'){
      stop();signals.x=signals.y=0;
    }
    if(signs[name]){
      const sign=add(scene,'span','feeling',signs[name]);
      setTimeout(()=>sign.remove(),2100);
    }
    notice=labels[name]||'休息一下';
    until=Date.now()+(name==='look'||name==='dream'?4600:2600);
    title();
  }
  const active=()=>{activityAt=Date.now()};
  document.addEventListener('keydown',active);
  document.addEventListener('pointerdown',e=>{
    active();
    if(!e.target.closest('#lifeMenu,#lifeBadge'))showMenu(false);
  });
  badge.onclick=()=>showMenu(menu.hidden);
  model.oncontextmenu=e=>{e.preventDefault();showMenu(menu.hidden)};
  document.querySelectorAll('[data-act]').forEach(b=>b.onclick=()=>{
    showMenu(false);motion(b.dataset.act);
  });
  $('#tryPet').onclick=()=>send('pet');
  $('#lifeSetup').onclick=()=>{
    showMenu(false);
    if(pet){returnToSettings=true;send('pet')}
    else {go('settings');$('#habitSettings').scrollIntoView()}
  };
  $('#perch').onclick=()=>{showMenu(false);send('perch')};
  $('#petSleep').onclick=()=>{showMenu(false);motion(sleeping?'wake':'sleep')};
  $('#hearBear').onclick=()=>{showMenu(false);innerMind.hear()};
  $('#walkNow').onclick=()=>{
    showMenu(false);
    if(signals.walking)stop();else send('walk',{automatic:false});
  };
  function touch(x,y){
    if(sleeping){motion('wake');return}
    if(y<(pet?.13:.25)){pat();return}
    if(y<(pet?.25:.46)){motion('shy');return}
    if(pet&&y>.76){motion('surprised');return}
    if(x<.4)motion('shake');else motion('smile');
  }
  model.onmousedown=e=>{
    if(e.button!==0)return;
    stop();press={x:e.clientX,y:e.clientY};
  };
  model.onmousemove=e=>{
    active();
    if(press&&!(e.buttons&1))press=null;
    if(press&&pet&&!held&&Math.hypot(e.clientX-press.x,e.clientY-press.y)>5){
      press=null;clearTimeout(pendingClick);
      held=signals.held=true;title();send('petDrag');return;
    }
    if(cfg.petGaze&&!sleeping&&!held&&menu.hidden){
      const r=model.getBoundingClientRect();
      signals.x=Math.max(-1,Math.min(1,2*(e.clientX-r.left)/r.width-1));
      signals.y=Math.max(-1,Math.min(1,((pet?.15:.32)-(e.clientY-r.top)/r.height)*2));
    }
  };
  model.onmouseleave=()=>{signals.x=signals.y=0};
  model.onmouseup=e=>{
    if(!press||held||e.button!==0)return;
    press=null;
    const r=model.getBoundingClientRect();
    const x=(e.clientX-r.left)/r.width,y=(e.clientY-r.top)/r.height;
    if(!pet){touch(x,y);return}
    clearTimeout(pendingClick);
    pendingClick=setTimeout(()=>touch(x,y),240);
  };
  model.ondblclick=()=>{if(pet){clearTimeout(pendingClick);send('pet')}};
  function drop(){
    if(!held)return;
    held=signals.held=false;signals.x=signals.y=0;press=null;active();
    nextWalk=Date.now()+50000;
    if(!sleeping)motion('surprised');
  }
  function walk(d){
    Object.assign(signals,{walking:d.walking,dir:d.dir||1,step:d.step||0});
    if(d.walking!==document.body.classList.contains('walking')){
      document.body.classList.toggle('walking',d.walking);
      if(!d.walking)nextWalk=Date.now()+45000+Math.random()*50000;
      title();
    }
  }
  function perch(value){
    signals.perched=perched=value;document.body.classList.toggle('perched',value);title();
  }
  function mode(){
    clearTimeout(pendingClick);
    signals.x=signals.y=0;
    showMenu(false);walk({walking:false});perch(false);active();
    nextWalk=Date.now()+30000;
    if(!pet&&returnToSettings){returnToSettings=false;go('settings');$('#habitSettings').scrollIntoView()}
  }
  function weather(value){
    if(document.body.dataset.weather===value)return;
    document.body.dataset.weather=value;
    const box=$('#weather');box.replaceChildren();
    if(value==='clear')return;
    for(let i=0;i<38;i++){
      const flake=add(box,'span','');
      flake.style.left=(i*43%104)+'%';
      flake.style.animationDuration=(value==='rain'?1+i%5*.12:7+i%7)+'s';
      flake.style.animationDelay=-i*.74+'s';
      flake.style.opacity=.32+.12*(i%5);
    }
  }
  function savePrefs(){
    const data={weather:$('#weatherMode').value};
    for(const [key,id] of Object.entries(settings))data[key]=$('#'+id).checked;
    send('lifePrefs',data);
  }
  for(const id of [...Object.values(settings),'weatherMode'])$('#'+id).onchange=savePrefs;
  function config(){
    $('#idleOn').checked=cfg.petIdle;$('#roamOn').checked=cfg.petRoam;
    $('#roamOn').disabled=!cfg.petIdle;
    $('#routineOn').checked=cfg.petRoutine;$('#gazeOn').checked=cfg.petGaze;
    $('#weatherMode').value=cfg.weather;weather(cfg.weather);
    if(!cfg.petGaze)signals.x=signals.y=0;
    if(autoRest&&!cfg.petRoutine){autoRest='';motion('wake',true)}
    if(!cfg.monitor){working=false;lastTask=null;signals.busy=pending}
    title();
  }
  function tasks(){
    const t=selectedTask();
    working=t?.state==='started';
    signals.busy=!!(working||pending);
    const previous=lastTask;
    lastTask=t;
    if(autoRest&&working){autoRest='';motion('wake',true)}
    if(t&&previous&&t.id===previous.id&&t.state!==previous.state&&!sleeping&&!held&&!pending&&!window.companionQuiet){
      const act={started:'think',waiting:'puzzled',complete:'proud',error:'sad',stopped:'sad',quiet:'look'}[t.state];
      if(act)motion(act,true);
    }
    title();
  }
  function busy(value){
    if(value&&sleeping)motion('wake');
    signals.busy=!!(working||value);
    if(value)motion('think');
  }
  function tick(now=Date.now()){
    const phase=bearClock(new Date(now));
    if(document.body.dataset.sky!==phase.sky)document.body.dataset.sky=phase.sky;
    if(autoRest&&phase.rest!==autoRest){autoRest='';motion(cfg.petIdle?'stretch':'wake',true)}
    title();
    if(held||press||sleeping||pending||window.voiceActive||!menu.hidden||document.hidden||now<until)return;
    if(cfg.petRoutine&&phase.rest&&!working&&now>stayAwake&&now-activityAt>120000){
      autoRest=phase.rest;motion('sleep',true);return;
    }
    if(window.companionQuiet||!cfg.petIdle||now-activityAt<9000||signals.walking)return;
    if(pet&&!perched&&cfg.petRoam&&!working&&now>=nextWalk&&!scene.matches(':hover')){
      nextWalk=now+60000;send('walk',{automatic:true});return;
    }
    if(now<nextIdle||window.rigNoIdle)return;
    nextIdle=now+18000+Math.random()*18000;
    const actions=working?['think','look']:phase.sleepy&&cfg.petRoutine?
      ['yawn','dream','stretch']:window.bearMood?.actions||['look','stretch','dream','yawn','smile'];
    const choices=actions.filter(x=>x!==previousMove);
    previousMove=choices[Math.floor(Math.random()*choices.length)];
    motion(previousMove,true);
  }
  setInterval(()=>tick(),1000);tick();
  return {changed,mode,config,tasks,busy,drop,walk,perch,tick};
})();
