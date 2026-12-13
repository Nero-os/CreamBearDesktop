'use strict';
const memories=(()=>{
  const kinds={user:'关于你',bear:'小熊人格',story:'共同经历',project:'项目记忆',promise:'重要约定'};
  const sources={manual:'手动记录',chat:'桌面聊天',journal:'小熊日记',persona:'人格设定',hermes:'云端小熊提议'};
  const labels=['仅本机','共享','待确认'];
  const tabs=[$('#privateNotes'),$('#cloudNotes'),$('#candidates')];
  const modal=$('#noteDialog'), editor=$('#noteEditor'), publish=$('#publish'), body=$('#noteBody');
  let local=[],remote=[],tab=0,operation='',editing=null,source,loaded=false,issue='';
  const paired=()=>cfg.provider==='paired';
  const groups=()=>[local,remote.filter(x=>!x.pending),remote.filter(x=>x.pending)];
  const persona='我叫奶油小熊，是你的桌面伙伴。说话温柔、好奇，偶尔俏皮。聊工作时简明直接，遇到不确定的事会坦白说明。';
  for(const [key,title] of Object.entries(kinds)){
    for(const id of ['category','noteKind'])$('#'+id).add(new Option(title,key));
  }
  function setBusy(value){
    operation=value;
    editor.inert=!!value;
    $('#reloadNotes').disabled=!!value || !paired();
    $('#noteList').inert=!!value;
    $('#remember').disabled=$('#personaEdit').disabled=!!value;
    tabs.forEach(t=>t.disabled=!!value);
  }
  function request(change,shared){
    if(operation)return;
    if(shared&&!paired()){toast('请先连接已配对的 Hermes');return}
    setBusy(change.action);
    if(shared)issue='';
    if(modal.open)$('#noteError').textContent=shared?'正在保存到云端…':'正在保存…';
    send('memory',{shared,change});
    draw();
  }
  function refresh(){if(paired())request({action:'list'},true)}
  function select(i){
    tab=i;$('#findNote').value='';$('#category').value='';draw();
  }
  function draw(){
    const lists=groups();
    tabs.forEach((t,i)=>{
      t.classList.toggle('chosen',i===tab);
      t.setAttribute('aria-pressed',i===tab);
      t.textContent=labels[i]+(i&&!loaded?'':'  '+lists[i].length);
    });
    const isCloud=tab!==0;
    const active=lists[tab===2?1:tab].find(x=>x.kind==='bear');
    $('#bearBio').textContent=active?.text || (isCloud?'设定小熊的身份、语气和兴趣，桌面和微信都可以使用。':'写下你心中的小熊，选择共享后才会用于云端对话。');
    $('#personaEdit').textContent=active?'查看人格':'设定人格';
    $('#personaEdit').onclick=()=>{
      if(active){
        select(isCloud?1:0);$('#category').value='bear';draw();
      }else capture(persona,'persona','bear',isCloud);
    };
    $('#reloadNotes').disabled=!!operation || !paired();
    const status=$('#memoryStatus');
    status.textContent=operation==='list'?'正在读取云端记忆…':
      !isCloud?'在这台电脑上加密保存，不会自动用于云端对话。':
      !paired()?'连接已配对的 Hermes，才能查看微信小熊共享的记忆。':
      issue || (tab===1?'桌面聊天会使用共享资料，微信小熊可按需查询。锁定后需先解锁才能更改。':
      '来自云端小熊的建议。确认后才会加入共享记忆，请先核对内容。');
    const host=$('#noteList');host.replaceChildren();
    const category=$('#category').value, query=$('#findNote').value.trim().toLowerCase();
    const rows=lists[tab].filter(x=>(!category||x.kind===category) &&
      [x.text,kinds[x.kind],sources[x.source]].join(' ').toLowerCase().includes(query));
    if(!rows.length){
      const empty=add(host,'div','empty');
      add(empty,'i').innerHTML=icon(tab===1?'cloud':'heart');
      if(isCloud&&!paired())button(empty,'打开云端设置',()=>go('settings'));
      else if(isCloud && issue)button(empty,'重新读取',refresh);
      else if(isCloud && !loaded)add(empty,'span','','等小熊取回记忆…');
      else {
        add(empty,'span','',query||category?'没有匹配的记忆':[
          '点聊天气泡旁的爱心，把喜欢的话留在这里。','还没有共享记忆。可以先设定小熊的人格。','暂时没有需要确认的建议。'][tab]);
        if(tab===2&&!query&&!category){
          add(empty,'small','','在微信或桌面聊天里试着对小熊说');
          add(empty,'div','example','请用 suggest_creambear 提交一条记忆，我喜欢简短的回答。');
        }
      }
    }
    for(const x of rows){
      const row=add(host,'div','card recollection');
      const top=add(row,'div','row');
      add(top,'b','',kinds[x.kind]);
      if(x.locked)add(top,'small','fixed','已锁定');
      add(top,'small','',sources[x.source]+' · '+new Date(x.updated).toLocaleString('zh-CN',{dateStyle:'short',timeStyle:'short'}));
      add(row,'div','thought',x.text);
      const foot=add(row,'div','end');
      const key={id:x.id,rev:x.rev};
      if(!isCloud&&paired())button(foot,'共享副本',()=>capture(x.text,x.source,x.kind,true));
      if(!x.pending)button(foot,x.locked?'解锁':'锁定',()=>request({...key,action:'lock',locked:!x.locked},isCloud));
      if(!x.locked){
        button(foot,x.pending?'核对并确认':'编辑',()=>openEditor(x,isCloud));
        button(foot,x.pending?'忽略':'删除',()=>confirmAction(x.pending?'忽略并删除这条候选？':
          isCloud?'从共享记忆中删除？不会抹去已有对话、其他副本或 Hermes 自身的记忆。':'永久删除这条本机记忆？已有的共享副本会保留。',
          ()=>request({...key,action:'delete'},isCloud)));
      }
    }
  }
  function hints(){
    const shared=publish.checked;
    $('#scopeHint').textContent=shared?
      '保存到配对服务器。该 Hermes 实例中的会话可查询，内容可能发送给模型。请勿记录密码、密钥等敏感信息。':
      '仅保存在本机，云端和微信小熊无法读取。'+(!paired()?' 连接配对版 Hermes 后可共享。':'');
    $('#saveNote').textContent=editing?.pending?'确认并共享':shared?'保存到共享':'保存到本机';
    $('#counter').textContent=body.value.length+' / 400';
  }
  function capture(text='',from='manual',kind='user',shared=false){
    if(operation){toast('请等本次记忆操作完成');return}
    openEditor(null,shared,{text,source:from,kind});
  }
  function openEditor(item,shared,values=item){
    if(shared&&!paired()){go('settings');toast('请先连接已配对的 Hermes');return}
    editing=item;source=values.source;
    $('#editTitle').textContent=item?.pending?'核对候选记忆':item?'编辑记忆':values.kind==='bear'?'设定小熊人格':'新记忆';
    $('#origin').textContent=sources[source];
    $('#noteKind').value=values.kind;
    body.value=values.text.slice(0,400).replace(/[\uD800-\uDBFF]$/,'');
    $('#noteError').textContent=values.text.length>400?'原文较长，已摘取前 400 个字符，请核对后保存。':'';
    publish.checked=shared;publish.disabled=!!item||!paired();
    hints();modal.showModal();body.focus();
  }
  function receive(d){
    setBusy('');
    if(d.shared){remote=paired()?d.items:[];loaded=paired();issue=''}
    else local=d.items;
    if(d.operation!=='list'){
      if(modal.open)modal.close();
      if(['create','edit','approve'].includes(d.operation))select(d.shared?1:0);
      toast(({delete:'已移除',approve:'已加入共享记忆',lock:'锁定状态已更新'})[d.operation]||
        (d.shared?'已保存到共享记忆':'已保存在本机'));
    }
    draw();
  }
  function error(message){
    const reading=operation==='list';setBusy('');
    if(reading)issue=message+(loaded?' 当前显示上次读取的内容。':'');
    if(modal.open)$('#noteError').textContent=message;
    else toast(message);
    draw();
  }
  editor.onsubmit=e=>{
    e.preventDefault();
    const text=body.value.trim();
    if(!text){$('#noteError').textContent='请先填写记忆内容';return}
    request({action:editing?(editing.pending?'approve':'edit'):'create',id:editing?.id,
      rev:editing?.rev,kind:$('#noteKind').value,text,source},publish.checked);
  };
  modal.oncancel=e=>{if(operation)e.preventDefault()};
  $('#closeNote').onclick=()=>modal.close();
  publish.onchange=body.oninput=hints;
  tabs.forEach((t,i)=>t.onclick=()=>{select(i);if(i)refresh()});
  $('#reloadNotes').onclick=refresh;
  $('#remember').onclick=()=>capture('','manual',$('#category').value||'user',tab===1&&paired());
  $('#findNote').oninput=$('#category').onchange=draw;
  return {capture,receive,error,init(items){local=items||[];draw()},
    configure(){if(!paired()){remote=[];loaded=false;issue=''}draw()},
    open(){draw();if(tab)refresh()}};
})();
send('ready');
