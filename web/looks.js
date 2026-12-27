'use strict';
const looks=(()=>{
  const panel=$('#looks'),portrait=$('#portrait img'),sample=$('#lookSample img');
  const sliders={zoom:$('#lookZoom'),x:$('#lookX'),y:$('#lookY'),focus:$('#lookFocus')};
  let state={items:[],active:'',limit:6},selected=null,shown=null,part='main',busy=false;
  const active=()=>state.items.find(i=>i.id===state.active)||null;
  const pictures=new Map();
  function picture({id,png}){
    if(pictures.has(id))return;
    const bytes=Uint8Array.fromBase64?Uint8Array.fromBase64(png):Uint8Array.from(atob(png),c=>c.charCodeAt(0));
    pictures.set(id,URL.createObjectURL(new Blob([bytes],{type:'image/png'})));
  }
  const source=item=>pictures.get(item?.id)||'avatar.png';
  const avatar=()=>source(shown);
  const visible=()=>panel.classList.contains('active');
  function command(operation,data={}){
    if(busy)return;
    busy=true;panel.inert=true;
    send('look',{operation,...data});
  }
  function vars(el,frame){
    el.style.setProperty('--size',frame.zoom/100);
    el.style.setProperty('--dx',frame.x+'%');
    el.style.setProperty('--dy',frame.y+'%');
  }
  function paint(item){
    if(shown?.id!==item?.id){
      if(item)portrait.src=source(item);else portrait.removeAttribute('src');
      document.querySelectorAll('.avatar,.persona img,.bookArt img,#editLooks img').forEach(img=>img.src=source(item));
    }
    shown=item;
    document.body.classList.toggle('customLook',!!item);
    liveRig.select(item);
    if(!item)return;
    const style=document.body.style;
    style.setProperty('--mirror',item.flip?-1:1);
    style.setProperty('--crop',item.focus+'%');
    for(const key of ['main','pet']){
      const f=item[key];
      style.setProperty('--'+key+'-scale',f.zoom/100);
      style.setProperty('--'+key+'-x',f.x+'%');
      style.setProperty('--'+key+'-y',f.y+'%');
    }
  }
  portrait.onerror=()=>{
    if(!shown)return;
    paint(null);
    toast('无法显示图片，已暂用原版小熊。');
  };
  function frame(){
    if(!selected)return;
    paint(selected);
    const face=part==='face';
    $('#lookSample').dataset.part=part;
    if(sample.getAttribute('src')!==source(selected))sample.src=source(selected);
    if(!face)vars(sample,selected[part]);
    for(const [key,slider] of Object.entries(sliders)){
      const label=slider.parentElement;
      label.hidden=face!==(key==='focus');
      if(label.hidden)continue;
      slider.value=face?selected.focus:selected[part][key];
      label.querySelector('output').textContent=slider.value+'%';
    }
    document.querySelectorAll('[data-view-look]').forEach(b=>b.setAttribute('aria-pressed',part===b.dataset.viewLook));
  }
  function choose(item){
    selected=structuredClone(item);
    part='main';
    paint(selected);
    const list=$('#lookList');
    list.replaceChildren();
    const items=[null,...state.items];
    if(state.draft)items.push(state.draft);
    for(const entry of items){
      const b=button(list,'',()=>choose(entry));
      b.setAttribute('aria-pressed',selected?.id===entry?.id);
      const img=add(b,'img','');img.alt='';img.src=source(entry);img.dataset.lookId=entry?.id||'';
      add(b,'span','',entry?.name||'原版');
      if((entry?.id||'')===state.active)add(b,'small','','使用中');
      else if(entry && entry===state.draft)add(b,'small','','待保存');
    }
    $('#lookCount').textContent=state.items.length+' / '+state.limit;
    $('#pickLook').disabled=$('#pickModel').disabled=$('#pickFolder').disabled=state.items.length>=state.limit;
    $('#lookHelp').textContent=$('#pickLook').disabled?'形象库已满，移除一个自定义形象后可继续导入。':
      '导入 PNG、JPG 或 Live2D 模型（.model3.json、ZIP 或文件夹）。仅保存在本机。';
    $('#lookEditor').hidden=!item;
    $('#defaultLook').hidden=!!item;
    check();
    if(item){
      $('#lookName').value=item.name;
      $('#lookFlip').checked=item.flip;
      $('#removeLook').textContent=state.draft?.id===item.id?'放弃导入':'移除';
      frame();
    }
  }
  $('#editLooks').onclick=()=>go('looks');
  $('#leaveLooks').onclick=()=>go('settings');
  $('#pickLook').onclick=()=>command('pick');
  $('#pickModel').onclick=()=>command('model');
  $('#pickFolder').onclick=()=>command('folder');
  function check(){
    $('#applyLook').disabled=!!selected&&(!selected.name||!!selected.rig&&!liveRig.ready(selected.id));
  }
  function ready(id,thumbnail){
    if(!pictures.has(id)){
      pictures.set(id,thumbnail);
      if(shown?.id===id){
        portrait.src=thumbnail;
        document.querySelectorAll('.avatar,.persona img,.bookArt img,#editLooks img').forEach(img=>img.src=thumbnail);
      }
      const tile=$('#lookList img[data-look-id="'+id+'"]');
      if(tile)tile.src=thumbnail;
      if(visible()&&selected?.id===id)sample.src=thumbnail;
    }
    check();
  }
  $('#lookName').oninput=e=>{
    selected.name=e.target.value.trim();
    $('#lookList [aria-pressed=true] span').textContent=selected.name||'未命名';
    check();
  };
  $('#lookFlip').onchange=e=>{selected.flip=e.target.checked;frame()};
  document.querySelectorAll('[data-view-look]').forEach(b=>b.onclick=()=>{part=b.dataset.viewLook;frame()});
  for(const [key,slider] of Object.entries(sliders))slider.oninput=()=>{
    if(key==='focus')selected.focus=+slider.value;
    else selected[part][key]=+slider.value;
    frame();
  };
  $('#resetFrame').onclick=()=>{
    if(part==='face')selected.focus=30;
    else selected[part]={zoom:100,x:0,y:0};
    frame();
  };
  $('#applyLook').onclick=()=>command('apply',{look:selected,
    thumbnail:selected?.rig&&state.draft?.id===selected.id?source(selected).split(',')[1]:undefined});
  $('#removeLook').onclick=()=>{
    const id=selected.id;
    if(id===state.draft?.id){command('discard');return}
    confirmAction('从形象库移除这个形象？不会删除原文件。移除使用中的形象会换回原版。',()=>command('remove',{id}));
  };
  function receive(d){
    busy=false;panel.inert=false;
    state=d;
    for(const [id,url] of pictures){
      if(id!==d.draft?.id && !d.items.some(i=>i.id===id)){
        URL.revokeObjectURL(url);pictures.delete(id);
      }
    }
    $('#editLooks').disabled=!d.available;
    $('#currentLook').textContent=d.available?(active()?.name||'奶油小熊 · 原版 Live2D'):d.error;
    if(d.error){toast(d.error);return}
    if(d.operation==='cancel')return;
    if(visible()){
      choose(d.operation==='pick'?d.draft:active());
      if(d.operation==='pick')panel.scrollTop=0;
    }else{
      paint(active());
      if(d.draft)command('discard');
    }
    if(d.operation==='apply')toast(d.active?'已应用新形象':'已换回原版小熊');
    if(d.operation==='remove')toast('已移除形象');
  }
  function motion(name){
    if(shown?.rig){liveRig.play(name);return}
    if(!shown||matchMedia('(prefers-reduced-motion: reduce)').matches)return;
    const layer=$('#portrait');
    layer.getAnimations().forEach(a=>a.cancel());
    if(name==='sleep')return;
    const gesture=name==='nod'?'translateY(2%) rotate(3deg)':name==='shake'?'rotate(-5deg)':
      ['smile','proud','surprised','wake'].includes(name)?'translateY(-3%)':'rotate(2.5deg)';
    layer.animate([{transform:'none'},{transform:gesture},{transform:'none'}],{duration:name==='nod'?600:900,easing:'ease-in-out'});
  }
  return {receive,picture,avatar,motion,ready,check,
    open(){choose(active());panel.scrollTop=0},
    close(){paint(active());if(state.draft&&!busy)command('discard')}
  };
})();
