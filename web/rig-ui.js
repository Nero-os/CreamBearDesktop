'use strict';
const liveRig=(()=>{
  const canvas=$('#rigCanvas'),action=$('#rigAction'),clip=$('#rigClip'),key=$('#rigKey'),param=$('#rigId');
  const voice=$('#rigVoice'),flags={physics:$('#rigPhysics'),gaze:$('#rigGaze'),idle:$('#rigIdle')};
  const clock=()=>performance.now()/1000;
  let item=null,driver=null,cleanup=null,sequence=0,parts=[],status='';
  const bytes=s=>Uint8Array.fromBase64?Uint8Array.fromBase64(s):Uint8Array.from(atob(s),c=>c.charCodeAt(0));
  const options=(el,map)=>{el.replaceChildren();for(const [k,v] of Object.entries(map))el.add(new Option(v,k))};
  options(action,rigActions);options(key,rigParams);action.value='smile';

  function report(){
    if(!driver)return;
    const count=driver.clips.filter(c=>c.expression).length;
    $('#rigReport').textContent='Live2D  ·  '+(driver.clips.length-count)+' 个动作  /  '+count+' 个表情';
    const box=$('#rigBadges');box.replaceChildren();
    const p=driver.params;
    for(const [label,ok] of [['眨眼',p.ParamEyeLOpen!=null||p.ParamEyeROpen!=null||driver.mapped('blink')],
      ['口型',p.ParamMouthOpenY!=null],['呼吸',p.ParamBreath!=null],
      ['视线',p.ParamEyeBallX!=null||p.ParamAngleX!=null],['物理',driver.physics],['行走动作',driver.mapped('walk')]]){
      add(box,'span',ok?'yes':'no',(ok?'✓ ':'－ ')+label);
    }
  }
  function selectClip(){
    const auto=driver.clips.find(c=>c.key===driver.auto[action.value]);
    clip.replaceChildren(new Option('自动 · '+(auto?.label||'通用参数'),''),new Option('仅用通用参数','none'));
    for(const c of driver.clips)clip.add(new Option((c.expression?'表情 · ':'动作 · ')+c.label,c.key));
    clip.value=item.rig.actions[action.value]||'';
    clip.title=clip.selectedOptions[0]?.text||'';
    $('#rigHint').textContent=driver.mapped(action.value)?'使用模型自带的动作或表情。':
      action.value==='walk'?'未绑定行走动作，散步时会移动窗口，并尝试轻摆身体。':
      action.value==='sleep'?'未绑定睡眠动作，将尝试闭眼、低头。':'使用通用参数。模型缺少对应参数时，该部位保持原样。';
  }
  function selectParam(){
    param.replaceChildren(new Option('自动 · '+(driver.defaults[key.value]||'未识别'),''));
    for(const id of driver.ids)param.add(new Option(id,id));
    param.value=item.rig.parameters[key.value]||'';
  }
  function sync(){
    if(!driver)return;
    driver.configure(item.rig);
    window.rigVoice=[...$('#speaker').options].some(o=>o.value===item.rig.voice)?item.rig.voice:'';
    window.rigNoIdle=!item.rig.idle;
    report();
  }
  function controls(){
    $('#rigTools').hidden=!driver;
    if(!driver){$('#rigReport').textContent=status;return}
    sync();selectClip();selectParam();
    for(const [k,el] of Object.entries(flags))el.checked=item.rig[k];
    flags.physics.disabled=!driver.physics;
    voice.replaceChildren(new Option('跟随全局设置',''));
    for(const v of $('#speaker').options)if(v.value)voice.add(new Option(v.text,v.value));
    voice.value=window.rigVoice;
  }
  action.onchange=selectClip;key.onchange=selectParam;
  function map(obj,k,v){if(v)obj[k]=v;else delete obj[k];sync()}
  clip.onchange=()=>{map(item.rig.actions,action.value,clip.value);selectClip()};
  param.onchange=()=>map(item.rig.parameters,key.value,param.value);
  for(const [k,el] of Object.entries(flags))el.onchange=()=>{item.rig[k]=el.checked;sync()};
  voice.onchange=()=>{item.rig.voice=voice.value;sync()};
  $('#rigReset').onclick=()=>{item.rig.actions={};item.rig.parameters={};controls()};
  $('#rigPlay').onclick=()=>driver?.play(action.value,clock(),true,driver.mapped(action.value)?.key);
  function stop(){
    sequence++;parts=[];driver=null;cleanup?.();cleanup=null;
    window.rigVoice='';window.rigNoIdle=false;
    document.body.classList.remove('rigReady');
  }
  function fail(error){
    stop();
    status=error instanceof Error?error.message:'模型加载失败，请检查模型资源。';
    $('#rigReport').textContent=status;
    $('#rigTools').hidden=true;
    document.body.classList.remove('customLook');
    looks.check();
    toast('暂用原版小熊。'+status);
  }
  function select(next){
    $('#rigPanel').hidden=!next?.rig;
    $('#pictureTip').hidden=!!next?.rig;
    if(!next?.rig){if(item)stop();item=null;return}
    if(next.id===item?.id && (driver||status==='正在加载 Live2D…')){
      if(next!==item){item=next;controls()}
      return;
    }
    stop();item=next;
    status='正在加载 Live2D…';controls();
    send('rig',{id:item.id,request:String(sequence)});
  }
  async function receive(d){
    if(d.request!==String(sequence)||d.id!==item?.id)return;
    if(d.error){fail(Error(d.error));return}
    parts.push(d.part);
    if(!d.last)return;
    const token=sequence;
    const urls=[];
    try{
      const pack=JSON.parse(parts.join(''));parts=[];
      const core=window.Live2DCubismCore;
      const mocBytes=bytes(pack.moc).buffer;
      if(!core||new Uint8Array(mocBytes)[4]>core.Version.csmGetLatestMocVersion())
        throw Error('模型需要更高版本的 Cubism Core。');
      if(!core.Moc.prototype.hasMocConsistency(mocBytes))throw Error('模型数据未通过 Cubism 完整性检查。');
      const images=await Promise.all(pack.textures.map(async png=>{
        const image=new Image(),url=URL.createObjectURL(new Blob([bytes(png)],{type:'image/png'}));
        urls.push(url);image.src=url;await image.decode();return image;
      }));
      if(token!==sequence)return;
      const moc=core.Moc.fromArrayBuffer(mocBytes);
      if(!moc)throw Error('无法加载 .moc3 模型。');
      let model,view,frame;
      cleanup=()=>{cancelAnimationFrame(frame);view?.dispose();model?.release();moc._release()};
      model=core.Model.fromMoc(moc);
      if(!model)throw Error('无法初始化模型。');
      driver=rigDriver(model,pack,item.rig);
      view=rigRenderer(canvas,model,images);
      const start=clock();
      driver.update(start,.016,{},false,null);
      view.render(324,432,{zoom:100,x:0,y:0},false);
      const thumbnail=canvas.toDataURL('image/png');
      document.body.classList.add('rigReady');
      status='';controls();
      let last=start;
      function tick(){
        if(token!==sequence)return;
        try{
          const t=clock(),dt=t-last,w=canvas.clientWidth,h=canvas.clientHeight;
          if(w&&h&&dt>.015){
            last=t;
            driver.update(t,Math.min(dt,.08),window.bearSignals,sleeping,window.voiceMouth?.(dt));
            const r=Math.min(devicePixelRatio,2);
            view.render(Math.round(w*r),Math.round(h*r),pet?item.pet:item.main,item.flip);
          }
          frame=requestAnimationFrame(tick);
        }catch(e){fail(e)}
      }
      tick();looks.ready(item.id,thumbnail);
    }catch(e){if(token===sequence)fail(e)}
    finally{for(const url of urls)URL.revokeObjectURL(url)}
  }
  return {select,receive,ready:id=>!!driver&&item?.id===id,play:name=>driver?.play(name,clock())};
})();
