'use strict';
const explore=(()=>{
  const panel=$('#explore'),body=$('#exploreBody'),dialog=$('#exploreDialog');
  const tabs=document.querySelectorAll('[data-explore]');
  const command=(action,data={})=>send('explore',{change:{action,...data}});
  let msg,tab='news',current='',parent='',filter='',starred=false,area='',notice='';
  const items=()=>msg.state.findings;
  function btn(host,label,fn,cls='small'){
    const b=button(host,label,fn);b.className=cls;return b;
  }
  function changeView(view,id=''){
    tab=view;current=id;draw();panel.scrollTop=0;
  }
  function ask(term='',id=''){
    parent=id;$('#expTerm').value=term;
    $('#expQuota').textContent='今天还可联网查阅 '+msg.remaining+' 次';
    $('#lookup').disabled=!msg.remaining||msg.busy;
    dialog.showModal();$('#expTerm').focus();
  }
  $('#askForm').onsubmit=e=>{
    e.preventDefault();
    const term=$('#expTerm').value.trim();
    if(!term||msg.busy||!msg.remaining)return;
    dialog.close();command('search',{term,id:parent});
  };
  $('#askClose').onclick=()=>dialog.close();
  $('#askBear').onclick=()=>ask();
  $('#expCancel').onclick=()=>command('cancel');
  $('#showExplore').onclick=()=>go('explore');
  $('#exploreBack').onclick=()=>go('companion');
  tabs.forEach(b=>b.onclick=()=>changeView(b.dataset.explore));

  function selectEntry(id){changeView('detail',id)}
  function star(host,f){
    const mark=btn(host,f.star?'★ 已收藏':'☆ 收藏',()=>command('star',{id:f.id}));
    mark.setAttribute('aria-pressed',String(f.star));mark.disabled=msg.busy;
  }
  function hero(trail,kicker,caption){
    const cover=add(body,'div','expHero');
    add(cover,'small','',kicker);
    add(cover,'h2','',trail.question);
    add(cover,'span','',caption);
    // Original telescope illustration. Dynamic text is always inserted as textContent.
    add(cover,'div','expScope').innerHTML=`<svg viewBox="0 0 138 128" aria-hidden="true">
      <circle cx="69" cy="64" r="54" fill="#fff" opacity=".38"/>
      <path d="M69 74 46 113M69 74l25 39M69 75v32" stroke="#695393" stroke-width="6" stroke-linecap="round"/>
      <g transform="rotate(-27 69 60)" stroke="#56427c" stroke-width="3" stroke-linejoin="round">
        <path d="M16 53h36v14H16z" fill="#b9a5f3"/><rect x="12" y="49" width="10" height="22" rx="4" fill="#7762ad"/>
        <path d="M35 48 110 37v46L35 72Z" fill="#8d75db"/><path d="m54 46 10-2v32l-10-1z" fill="#ffce86"/>
        <rect x="100" y="33" width="17" height="54" rx="6" fill="#ffcf8d"/>
        <path d="m72 51 20-3" stroke="#dacdff" stroke-linecap="round"/>
      </g>
      <circle cx="69" cy="74" r="9" fill="#fff1d3" stroke="#65508e" stroke-width="4"/>
      <path fill="#fff" d="m42 9 3 10 10 3-10 3-3 11-3-11-10-3 10-3Z"/>
      <path fill="#ffb561" d="m116 70 2 7 7 2-7 2-2 8-2-8-7-2 7-2Z"/>
      <circle cx="20" cy="42" r="3" fill="#fff"/><circle cx="71" cy="16" r="3" fill="#ffba77"/></svg>`;
  }
  function next(){
    if(msg.linked){
      const follow=add(body,'div','card expNext');
      add(follow,'b','','下次自主追问');
      add(follow,'div','expText',msg.linked.question);
      btn(follow,'回看线索 ›',()=>selectEntry(msg.from),'expLink');
    }
    const box=add(body,'div','card expNext');
    const row=add(box,'div','row');
    add(row,'b','',(msg.linked?'另一个问题':'下一问')+'  ·  '+msg.next.topic);
    add(row,'small','',msg.remaining+' 次联网可用');
    add(box,'div','expText',msg.next.question);
    add(box,'small','',msg.reason);
    const line=add(box,'div','end');
    btn(line,'看离线笔记',()=>command('read')).disabled=msg.busy;
    btn(line,'联网查阅',()=>ask(msg.next.term),'primary').disabled=!msg.remaining||msg.busy;
  }
  function finding(f){
    const t=f.trail,online=f.sources.length>0;
    const previous=items().find(x=>x.id===f.parent);
    if(previous)btn(body,'‹ 从「'+previous.trail.term+'」追问',()=>selectEntry(previous.id),'expLink');
    hero(t,t.topic+'   /   '+(online?'联网查阅':'离线探索'),f.reason);
    const box=add(body,'div','card expStory'),row=add(box,'div','row');
    add(row,'b','',online?'阅读摘录':'内置笔记');
    add(row,'small','',stamp(f.at));star(row,f);
    if(f.online&&!online)add(box,'p','','当时没有读到在线资料，保留了离线笔记。');
    if(t.note)add(box,'div','expText',(online?'内置笔记 · ':'')+t.note);
    f.sources.forEach((r,i)=>{
      const detail=add(box,'details','expRef');detail.open=i===0;
      add(detail,'summary','',r.title);
      add(detail,'div','expText',r.excerpt);
      const via=r.url.startsWith('https://zh.wikipedia.org/')?'中文维基百科 · CC BY-SA':'Microsoft Learn';
      const link=btn(detail,via+'　查看原文 ↗',()=>command('open',{id:f.id,term:r.url}),'expLink');
      link.title=r.url;
    });
    if(online)add(box,'p','','以上是检索到的资料片段，相关性和结论请对照原文核实。');
    if(t.try){
      const experiment=add(box,'div','expThink');
      add(experiment,'b','','✧  小熊想试试');add(experiment,'div','',t.try);
    }
    if(f.clues?.length){
      const clue=add(box,'div','expThink');
      add(clue,'b','','这些词在多篇资料里出现过');
      add(clue,'div','','「'+t.term+'」和「'+f.clues[0]+'」有什么联系？');
      const links=add(clue,'div','expChips');
      for(const word of f.clues)btn(links,'追问 '+word,()=>ask(word,f.id));
    }
    const actions=add(box,'div','expChips');
    if(msg.state.topics.includes(t.topic))
      btn(actions,'同方向再读',()=>command('follow',{id:f.id})).disabled=msg.busy;
    btn(actions,online?'继续追问':'查阅资料',()=>ask(t.term,f.id)).disabled=msg.busy;
    btn(actions,'记住',()=>{
      const source=online?f.sources[0]:null;
      const fact=source?'摘录自《'+source.title+'》 '+source.excerpt+'\n'+source.url:'内置笔记 · '+t.term+'\n'+t.note;
      memories.capture(fact,'manual','story');
    });
    btn(actions,'删除',()=>confirmAction('删除这条探索记录？已另存的记忆会保留。',()=>command('delete',{id:f.id})),'expLink').disabled=msg.busy;
    const replies=items().filter(x=>x.parent===f.id);
    for(const x of replies)btn(box,'后续发现 · '+x.trail.term+' ›',()=>selectEntry(x.id),'expLink');
  }
  function library(){
    const filters=add(body,'div','expFilters');
    const search=add(filters,'input','');search.type='search';search.placeholder='查找问题、关键词或摘录';search.value=filter;
    const dropdown=add(filters,'select','');dropdown.setAttribute('aria-label','兴趣方向');
    dropdown.add(new Option('全部方向',''));
    for(const a of [...msg.areas,'自由探索'])dropdown.add(new Option(a,a));
    dropdown.value=area;
    const favorites=btn(filters,'★ 收藏',()=>{starred=!starred;list()});
    const host=add(body,'div','');
    function list(){
      favorites.setAttribute('aria-pressed',String(starred));
      host.replaceChildren();
      const rows=items().filter(f=>(!starred||f.star)&&(!area||f.trail.topic===area)&&
        [f.trail.term,f.trail.question,f.trail.note,...f.sources.flatMap(r=>[r.title,r.excerpt])]
          .join(' ').toLowerCase().includes(filter.toLowerCase().trim()));
      add(host,'p','',rows.length?'找到 '+rows.length+' 条记录':'没有匹配的记录。试试另一个关键词吧。');
      for(const f of rows){
        const item=add(host,'div','expRow');
        const view=btn(item,'',()=>selectEntry(f.id),'expView');
        add(view,'small','',f.trail.topic+'　·　'+stamp(f.at)+'　·　'+(f.sources.length?f.sources.length+' 篇资料':'内置笔记'));
        add(view,'b','',f.trail.question);
        star(item,f);
      }
    }
    search.oninput=()=>{filter=search.value;list()};
    dropdown.onchange=()=>{area=dropdown.value;list()};list();
  }
  function settings(){
    const opts=msg.state;
    const box=add(body,'form','card expPrefs');
    const selected=new Set(opts.topics);
    add(box,'b','','我的兴趣方向');
    add(box,'p','','我会优先试试没看过的问题，收藏越多的方向越容易入选。数字是已探索的次数。');
    const chips=add(box,'div','expChips');
    for(const name of msg.areas){
      const b=btn(chips,name+' · '+items().filter(x=>x.trail.topic===name).length,()=>{
        if(selected.has(name))selected.delete(name);else selected.add(name);
        b.setAttribute('aria-pressed',String(selected.has(name)));
      });
      b.setAttribute('aria-pressed',String(selected.has(name)));
    }
    function toggle(label,key){
      const c=add(add(box,'label','row',label),'input','');c.type='checkbox';c.checked=opts[key];return c;
    }
    const tags=toggle('在本机参考近 14 天手账的主题标签','useTags');
    const daily=toggle('每天自主探索一次','daily');
    const hour=add(add(box,'label','row','开始时间（本机）'),'select','');
    for(let h=0;h<24;h++)hour.add(new Option(String(h).padStart(2,'0')+':00',h));
    hour.value=opts.hour;
    const online=toggle('允许每日自动联网查阅','online');
    add(box,'p','','仅在桌面端运行，错过时间当天再打开也能探索。自动联网只向中文维基百科和 Microsoft Learn 发送内置关键词，也会从多篇资料的共同线索中选词追问。手动和自动每天共 6 次，失败或停止也计次。');
    const submit=add(add(box,'div','end'),'button','primary','保存设置');submit.type='submit';submit.disabled=msg.busy;
    box.onsubmit=e=>{
      e.preventDefault();
      if(!selected.size){toast('请至少选择一个方向');return}
      command('settings',{useTags:tags.checked,daily:daily.checked,online:online.checked,hour:Number(hour.value),topics:[...selected]});
    };
    add(body,'p','','本机加密保留最近 150 条，优先保留收藏。清空档案不会重置联网次数，也不会删除已保存的记忆。');
    btn(body,'清空探索档案',()=>confirmAction('清空本机全部探索记录和收藏？',()=>command('clear'))).disabled=msg.busy||!items().length;
  }
  function draw(){
    if(!msg)return;
    const detail=items().find(x=>x.id===current);
    if(tab==='detail'&&!detail)tab='library';
    tabs.forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.explore===(tab==='detail'?'library':tab))));
    $('#askBear').disabled=msg.busy;$('#expProgress').hidden=!notice;
    $('#expProgress span').textContent=notice;$('#expCancel').hidden=!msg.busy;
    body.replaceChildren();
    if(tab==='interests')settings();
    else if(tab==='library')library();
    else if(tab==='detail'){
      btn(body,'‹ 返回筛选结果',()=>changeView('library'),'expLink');
      finding(detail);
    }else{
      if(items().length)finding(items()[0]);
      else hero(msg.next,'第一趟探索','先读内置笔记，或带着问题查资料。');
      next();
    }
  }
  function receive(d){
    const fresh=d.state.findings[0]?.id!==msg?.state.findings[0]?.id;
    msg=d;notice=d.notice;
    $('#exploreCount').textContent=items().length?items().length+' 条发现 · '+items().filter(f=>f.star).length+' 个收藏':'提问与探索';
    if(d.operation==='settings')toast('探索设置已保存');
    if(!panel.classList.contains('active'))return;
    if(fresh&&['read','search','follow'].includes(d.operation))changeView('news');
    else draw();
  }
  return {open(){changeView('news');if(!msg?.busy)command('list')},ask,receive,error:toast};
})();
