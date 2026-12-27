'use strict';
const growth=(()=>{
  const body=$('#bookBody'),modal=$('#bookDialog'),form=$('#bookForm');
  const labels={local:'本机对话',cloud:'云端对话',complete:'Codex 本轮结束',stopped:'Codex 中断',error:'Codex 报错'};
  let book={days:{},dates:[],goals:[]},tab='days',topic='',page='',week='',today=dateKey();
  const date=k=>new Date(k+'T12:00:00');
  function shift(k,n){const d=date(k);d.setDate(d.getDate()+n);return dateKey(d)}
  const monday=k=>shift(k,-((date(k).getDay()+6)%7));
  const short=k=>date(k).toLocaleDateString('zh-CN',{month:'short',day:'numeric'});
  const long=k=>date(k).toLocaleDateString('zh-CN',{year:'numeric',month:'long',day:'numeric',weekday:'short'});
  const change=(action,data={})=>send('growth',{change:{action,...data}});
  const card=()=>add(body,'div','card bookCard');
  function action(parent,text,fn,cls='bookLink'){
    const b=button(parent,text,fn);b.className=cls;return b;
  }
  function head(parent,title){
    const row=add(parent,'div','row');add(row,'b','',title);return row;
  }
  function cover(kicker,title,caption){
    const box=add(body,'div','bookCover');
    add(box,'small','',kicker);
    add(box,'strong','',title);
    add(box,'span','',caption);
    const art=add(box,'div','bookArt');
    add(art,'img','').src=looks.avatar();
    add(art,'i','').innerHTML=icon('paw');
  }
  function stats(days){
    const kinds={},tags=new Map();
    let count=0;
    for(const d of days)for(const e of book.days[d]){
      count++;kinds[e.kind]=(kinds[e.kind]||0)+1;
      for(const t of e.topics)tags.set(t,(tags.get(t)||0)+1);
    }
    const chats=(kinds.local||0)+(kinds.cloud||0);
    return {count,chats,tasks:count-chats,ended:kinds.complete||0,stopped:kinds.stopped||0,errors:kinds.error||0,
      tags:[...tags].sort((a,b)=>b[1]-a[1])};
  }
  function facts(s){
    const lines=[];
    if(s.chats)lines.push('我回复了你 '+s.chats+' 次');
    if(s.tasks){
      const parts=[[s.ended,'结束'],[s.stopped,'中断'],[s.errors,'报错']].filter(([n])=>n).map(([n,v])=>n+' 轮'+v);
      lines.push('我在 Codex 看到 '+parts.join('、'));
    }
    return lines.join('。')+'。'+(s.tags.length?'记录里出现了「'+s.tags.slice(0,3).map(x=>x[0]).join('」「')+'」。':'');
  }
  function narrative(events){
    const sorted=[...events].sort((a,b)=>a.time.localeCompare(b.time));
    const chat=e=>e.kind==='cloud'||e.kind==='local';
    const groups=[sorted.filter(chat),sorted.filter(e=>!chat(e))].filter(g=>g.length)
      .sort((a,b)=>a[0].time.localeCompare(b[0].time));
    return groups.map(group=>{
      const first=group[0],h=Number(first.time.slice(0,2));
      const when=h<6?'凌晨':h<11?'上午':h<14?'中午':h<18?'下午':'晚上';
      const topics=[...new Set(group.flatMap(e=>e.topics))].slice(0,3);
      const words=topics.map(t=>'「'+t+'」').join('、');
      if(chat(first)){
        const line=group.length===1?'我回了你一条消息':'我发出了当天的第一条回复。这一天我一共回了你 '+group.length+' 次';
        return when+' '+first.time+'，'+line+'。'+(words?'你提到了'+words+'。':'');
      }
      const status={complete:'结束了',error:'报错了',stopped:'中断了'};
      const line='我在 '+first.time+' 看到一轮 Codex 任务'+status[first.kind]+'。';
      const rest=group.length>1?'这一天共记录了 '+group.length+' 轮，其中 '+group.filter(e=>e.kind==='complete').length+' 轮标记为结束。':'';
      return line+rest+(words?'任务记录里有'+words+'。':'');
    }).join('');
  }
  function thought(box,s,k){
    const aside=add(box,'div','bookIdea');
    add(aside,'b','','✧  小熊的想法 · 创作');
    const t=s.tags[0]?.[0];
    const ideas=['今天的这一页，我想夹一片小小的叶子，留给翻到这里的你。',
      '如果把每次见面都折成一颗星星，什么时候能装满一整罐呢？',
      '想在下一页画两只并排的爪印。一只给我，一只留给你。'];
    if(t)ideas.push('要是给「'+t+'」画一张小卡片，你觉得第一行该写什么呢？',
      '下次再碰到「'+t+'」，我想试着用一句话把它讲给你听。');
    const text=s.errors||s.stopped?'有一轮不太顺利。下次我们可以先看看停在哪里，再一起挑一个小步骤。':
      ideas[(date(k).getDate()+s.count)%ideas.length];
    add(aside,'div','',text);
  }
  function tags(box,s){
    const row=add(box,'div','bookTags');
    for(const [name,n] of s.tags)
      action(row,name+' · '+n,()=>{topic=topic===name?'':name;page='';open('days')},name===topic?'picked':'');
  }
  function linkDay(d){topic='';page=d;open('days')}
  function days(keys){
    if(topic&&!keys.some(d=>book.days[d].some(e=>e.topics.includes(topic))))topic='';
    const filtered=keys.filter(d=>!topic||book.days[d].some(e=>e.topics.includes(topic)));
    if(!filtered.includes(page))page=filtered[0]||'';
    if(!page){
      topic='';
      cover('第一篇手账','等一个值得记下的瞬间','有了新经历，我会自己动笔。');
      const box=card();
      head(box,'这一页还空着');
      add(box,'p','','我会按本机日期整理收到回复的对话和监工看到的 Codex 轮次。这里仅保留时间、状态和主题，不摘录原文。');
      action(box,book.chats?'去聊天':'选择记录来源',()=>book.chats?go('chat'):open('options'),'small');
      return;
    }
    const s=stats([page]),at=filtered.indexOf(page);
    cover('第 '+(keys.length-keys.indexOf(page))+' 页   /   '+(page===dateKey()?'今天 · 随时更新':'时光回放'),long(page),
      s.chats+' 次对话   ·   '+s.tasks+' 轮任务   ·   '+s.tags.length+' 个主题');
    const nav=add(body,'div','row bookNav');
    action(nav,'‹  前一篇',()=>{page=filtered[at+1];open('days')}).disabled=at===filtered.length-1;
    if(topic)action(nav,topic+' · '+filtered.length+' 天  ×',()=>{topic='';open('days')},'small');
    else {
      const select=add(nav,'select','');
      select.setAttribute('aria-label','选择手账日期');
      for(const d of keys)select.add(new Option(d===keys[0]?'最新一篇':d,d));
      select.value=page;select.onchange=()=>linkDay(select.value);
    }
    action(nav,'后一篇  ›',()=>{page=filtered[at-1];open('days')}).disabled=at===0;
    const box=card(),text=narrative(book.days[page]);
    action(head(box,'真实经历'),'记住经历',()=>memories.capture(page+'  '+text,'journal','story'));
    add(box,'div','bookText',text);
    if(s.count===500)add(box,'small','','已达到本日 500 条记录上限。');
    tags(box,s);thought(box,s,page);
    const details=add(box,'details','bookEvidence');
    add(details,'summary','','查看来源 · '+s.count+' 条');
    for(const e of [...book.days[page]].sort((a,b)=>a.time.localeCompare(b.time))){
      const row=add(details,'div','row');
      add(row,'span','',e.time+'　'+labels[e.kind]);add(row,'small','',e.topics.join(' · '));
    }
    const foot=add(body,'div','row bookNav');
    action(foot,'查看这周',()=>{week=monday(page);open('week')});
    const key=page;
    action(foot,'删除这篇',()=>confirmAction('删除 '+key+' 的经历与主题统计？手记、记忆和原始记录会保留。',()=>change('forget',{date:key})));
  }
  function review(keys){
    const current=monday(dateKey());
    if(!week||week>current)week=current;
    const range=Array.from({length:7},(_,i)=>shift(week,i)),used=range.filter(k=>book.days[k]);
    const s=stats(used);
    const nav=add(body,'div','row bookNav');
    action(nav,'‹  上周',()=>{week=shift(week,-7);open('week')}).disabled=!keys.length||week<=monday(keys.at(-1));
    action(nav,'回到本周',()=>{week=current;open('week')}).disabled=week===current;
    action(nav,'下周  ›',()=>{week=shift(week,7);open('week')}).disabled=week>=current;
    cover(week.slice(0,4)+'  /  '+(week===current?'本周':'每周回顾'),short(week)+' — '+short(range[6]),
      used.length+' 天有记录   ·   '+s.chats+' 次对话   ·   '+s.tasks+' 轮任务');
    const box=card(),chart=add(box,'div','bookChart');
    const max=Math.max(1,...range.map(k=>book.days[k]?.length||0));
    range.forEach((k,i)=>{
      const n=book.days[k]?.length||0;
      const b=button(chart,'',()=>linkDay(k));b.disabled=!n;
      b.title=k+' · '+n+' 条经历';add(b,'span','',String(n));
      add(b,'i','').style.height=(4+46*n/max)+'px';add(b,'small','','一二三四五六日'[i]);
    });
    const steps=book.goals.flatMap(g=>g.steps.filter(x=>range.includes(dateKey(x.at))));
    if(steps.length)add(box,'p','','这一周为成长目标打卡了 '+steps.length+' 次。');
    if(!used.length){add(box,'p','','这一周还没有手账。有记录的日子可以点开回看。');return}
    const peak=used.find(k=>book.days[k].length===max);
    action(head(box,'这一周的足迹'),'回看 '+short(peak),()=>linkDay(peak));
    add(box,'div','bookText',facts(s)+short(peak)+' 的记录最多，共 '+max+' 条。');
    tags(box,s);
    const earlier=new Set(stats(keys.filter(k=>k<week)).tags.map(([tag])=>tag));
    const fresh=s.tags.map(([tag])=>tag).filter(tag=>!earlier.has(tag));
    if(fresh.length)add(box,'p','','这周第一次记下的主题有 '+fresh.join('、')+'。');
    thought(box,s,week);
  }

  function edit(actionName,title,id='',preset=''){
    form.replaceChildren();add(form,'b','',title);
    function field(name,text,type,value){
      const input=add(add(form,'label','',text),'input','');
      input.name=name;input.type=type;input.value=value;input.required=true;return input;
    }
    const step=actionName==='step';
    const label=field('label',step?'这次有什么收获？（可选）':'名称','text',preset);
    label.maxLength=step?100:48;label.required=!step;
    if(actionName==='date'){
      const d=field('date','纪念日','date',dateKey());d.min='1900-01-01';d.max=dateKey();
    }else if(actionName==='goal'){
      const n=field('target','想一起完成几次？','number',7);n.min=1;n.max=365;
    }
    const row=add(form,'div','end');
    action(row,'取消',()=>modal.close(),'small');add(row,'button','primary',step?'记录一步':'保存').type='submit';
    form.onsubmit=e=>{
      e.preventDefault();
      const data=Object.fromEntries(new FormData(form));
      if(data.target)data.target=Number(data.target);
      if(!step&&!data.label.trim()){label.focus();return}
      change(actionName,{id,...data});modal.close();
    };
    modal.showModal();label.focus();
  }
  function anniversary(x){
    const now=dateKey();
    let year=Number(now.slice(0,4)),next;
    do { next=String(year++)+x.date.slice(4) } while(next<now||dateKey(date(next))!==next);
    const delta=Math.round((date(next)-date(now))/86400000);
    return {...x,delta,next};
  }
  function grow(keys){
    const s=stats(keys),steps=book.goals.reduce((n,g)=>n+g.steps.length,0);
    cover('我的成长','一起写下了 '+keys.length+' 天',s.tags.length+' 个兴趣主题   ·   '+steps+' 次打卡   ·   '+book.dates.length+' 个纪念日');
    const summary=card();
    const top=s.tags[0]?.[0];
    const lead=head(summary,'小熊的自我总结');
    const completed=book.goals.filter(g=>g.steps.length===g.target).length;
    if(top && book.goals.length<50)action(lead,'＋ 设为目标',()=>edit('goal','新的成长目标','','一起探索 '+top));
    add(summary,'div','bookText',keys.length?
      '从 '+keys.at(-1)+' 起，我留下了 '+s.chats+' 次对话和 '+s.tasks+' 轮任务的记录。'+
      (top?'「'+top+'」在 '+keys.filter(k=>book.days[k].some(e=>e.topics.includes(top))).length+' 天的记录里出现过。':'')+
      (completed?'我和你一起完成了 '+completed+' 个目标。':steps?'我们已经为目标迈出了 '+steps+' 步。':''):
      '从第一篇手账开始，我会把经常遇见的主题收在这里。');
    if(top){tags(summary,s);add(summary,'small','','按含有该关键词的经历计数，点选主题回看相关日期。')}
    const goals=card();
    action(head(goals,'长期目标'),'＋ 新目标',()=>edit('goal','新的成长目标'),'small').disabled=book.goals.length>=50;
    if(!book.goals.length)add(goals,'p','','给我们定个小目标，比如一起读完 7 篇文章。');
    for(const g of book.goals){
      const item=add(goals,'div','bookItem'),done=g.steps.length===g.target;
      const row=head(item,g.label);
      if(!done)action(row,'＋ 打卡',()=>edit('step',g.label,g.id));
      else add(row,'span','bookLink','✓ 已达成');
      const track=add(item,'div','row');
      const bar=add(track,'progress','');bar.max=g.target;bar.value=g.steps.length;
      add(track,'small','',g.steps.length+' / '+g.target);
      const log=add(item,'details','bookEvidence');
      add(log,'summary','','成长记录与管理');
      for(const [i,step] of g.steps.entries())add(log,'p','',dateKey(step.at)+' · 第 '+(i+1)+' 步　'+step.note);
      const actions=add(log,'div','row');
      if(g.steps.length)action(actions,'撤销最近一步',()=>confirmAction('撤销最后一次打卡及其备注？',()=>change('undo',{id:g.id})));
      action(actions,'删除目标',()=>confirmAction('一并删除这个目标的全部打卡记录？',()=>change('remove',{id:g.id})));
    }
    const dates=card();
    action(head(dates,'重要纪念日'),'＋ 纪念日',()=>edit('date','记住一个日子'),'small').disabled=book.dates.length>=100;
    if(!book.dates.length)add(dates,'p','','第一次见面，或一起完成一件事的那天。');
    for(const x of book.dates.map(anniversary).sort((a,b)=>a.delta-b.delta)){
      const item=add(dates,'div','bookItem');
      add(head(item,x.label),'span','bookLink',x.delta?'还有 '+x.delta+' 天':'就是今天！');
      const row=add(item,'div','row');add(row,'small','',x.date+' 起 · 下次 '+x.next);
      action(row,'移除',()=>confirmAction('移除这个纪念日？',()=>change('undate',{id:x.id})));
    }
  }
  function options(){
    const box=card();head(box,'自主记录 · 仅本机加密保存');
    add(box,'p','','从开启后开始记录，不读取旧聊天。按本机日期归档，每天最多 500 条。主题取自提问和任务标题、摘要的关键词，手账不保存这些原文。');
    function toggle(label,key,state){
      action(head(box,label),state?'已开启':'已关闭',()=>change(key),state?'small picked':'small');
    }
    toggle('已收到回复的桌面对话','chats',book.chats);
    toggle('监工范围内已结束的 Codex 轮次','tasks',book.tasks);
    if(!cfg.monitor)add(box,'p','','监工已暂停，期间不会记录任务。');
    add(box,'p','','关闭来源或清空聊天会保留已有手账。删除手账会同步移除相关主题统计，保留我的手记、目标、纪念日和已保存的记忆。');
    action(box,'清空全部小熊手账',()=>confirmAction('永久删除所有自动手账和兴趣统计？',()=>change('clear')),'small').disabled=!Object.keys(book.days).length;
  }
  function draw(){
    body.replaceChildren();
    body.hidden=tab==='manual';$('#manualDiary').hidden=!body.hidden;
    for(const b of document.querySelectorAll('[data-book]'))b.setAttribute('aria-pressed',String(b.dataset.book===tab));
    $('#bookOptions').classList.toggle('picked',tab==='options');
    if(!body.hidden)({days,week:review,grow,options})[tab](Object.keys(book.days).sort().reverse());
  }
  function open(next=tab){tab=next;draw();$('#diary').scrollTop=0}
  for(const b of document.querySelectorAll('[data-book]'))b.onclick=()=>{
    topic='';page='';week='';open(b.dataset.book);
  };
  $('#bookOptions').onclick=()=>open(tab==='options'?'days':'options');
  setInterval(()=>{
    if(today===dateKey())return;
    today=dateKey();week='';page='';if($('#diary').classList.contains('active'))draw();
  },30000);
  return {open,receive(value){
    if(!topic&&page===Object.keys(book.days).sort().at(-1))page='';
    book=value;if($('#diary').classList.contains('active'))draw();
  }};
})();
