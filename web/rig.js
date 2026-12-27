'use strict';
const rigActions={
  idle:'待机',blink:'眨眼',talk:'说话',nod:'摸头',shake:'摇头',sleep:'打盹',wake:'醒来',walk:'散步',
  smile:'开心',shy:'害羞',sad:'委屈',proud:'得意',surprised:'惊讶',puzzled:'疑惑',think:'思考',
  stretch:'伸懒腰',yawn:'哈欠',look:'张望',dream:'发呆'
};
const rigParams={
  ParamEyeLOpen:'左眼开合',ParamEyeROpen:'右眼开合',ParamMouthOpenY:'嘴巴开合',ParamBreath:'呼吸',
  ParamEyeBallX:'眼球左右',ParamEyeBallY:'眼球上下',ParamAngleX:'左右转头',ParamAngleY:'抬头低头',ParamAngleZ:'歪头',
  ParamBodyAngleX:'身体转向',ParamBodyAngleY:'身体俯仰',ParamBodyAngleZ:'身体倾斜'
};
const rigPatterns={
  idle:/idle|待机|待機/,blink:/blink|眨眼|まばたき/,talk:/talk|speak|说话/,nod:/nod|pathead|点头|摸头/,
  shake:/shake|摇头/,sleep:/sleep|nap|睡觉|打盹/,wake:/wake|醒来/,walk:/walk|行走|散步/,
  smile:/smile|happy|笑|开心/,shy:/shy|blush|害羞|照れ/,sad:/sad|cry|悲伤|委屈|泣/,
  proud:/proud|得意/,surprised:/surpris|shock|惊讶|驚/,puzzled:/puzzl|confus|疑惑/,think:/think|思考/,
  stretch:/stretch|伸懒腰/,yawn:/yawn|哈欠/,look:/look|张望/,dream:/dream|发呆/
};
function validRigCurve(curve){
  const s=curve?.Segments;
  if(!Array.isArray(s)||s.length<2||!s.every(Number.isFinite))return false;
  let end=s[0];
  for(let i=2;i<s.length;){
    const kind=s[i];
    if(![0,1,2,3].includes(kind))return false;
    i+=kind===1?7:3;
    if(i>s.length || s[i-2]<=end)return false;
    end=s[i-2];
  }
  return true;
}

// A constrained chain per physics group, in normalized Cubism parameter space.
function rigPhysics(data,p,ids){
  const groups=[];
  for(const g of data?.PhysicsSettings||[]){
    if(!Array.isArray(g.Vertices)||g.Vertices.length<2||g.Vertices.length>128)continue;
    const input=g.Input.filter(i=>ids[i.Source?.Id]!=null);
    const output=g.Output.filter(o=>ids[o.Destination?.Id]!=null && o.VertexIndex>=1 && o.VertexIndex<g.Vertices.length);
    if(!input.length||!output.length)continue;
    const nodes=g.Vertices.map(v=>({x:v.Position.X,y:v.Position.Y,vx:0,vy:0}));
    groups.push({g,nodes,input,output});
  }
  function update(dt){
    const step=Math.min(.04,dt);
    for(const {g,nodes,input,output} of groups){
      const root=nodes[0];root.x=0;root.y=0;
      let angle=0;
      for(const i of input){
        const j=ids[i.Source.Id],range=g.Normalization[i.Type==='Angle'?'Angle':'Position'];
        const diff=p.values[j]-p.defaultValues[j];
        const extent=diff>0?p.maximumValues[j]-p.defaultValues[j]:p.defaultValues[j]-p.minimumValues[j];
        const target=range.Default+Math.abs(diff)/(extent||1)*((diff>0?range.Maximum:range.Minimum)-range.Default);
        const value=target*i.Weight*.01*(i.Reflect?1:-1);
        if(i.Type==='Angle')angle+=value*Math.PI/180;
        else if(i.Type==='X')root.x+=value;
        else root.y+=value;
      }
      for(let k=1;k<nodes.length;k++){
        const v=g.Vertices[k],a=nodes[k-1],b=nodes[k],r=v.Radius||1;
        const t=Math.max(.001,step*v.Delay*30),acc=v.Acceleration*t*t;
        let x=b.x-a.x+t*b.vx+Math.sin(angle)*acc,y=b.y-a.y+t*b.vy+Math.cos(angle)*acc;
        const len=Math.hypot(x,y)||1;
        x=a.x+r*x/len;y=a.y+r*y/len;
        const drag=Math.pow(Math.max(0,Math.min(1,v.Mobility)),step*60);
        b.vx=(x-b.x)/t*drag;b.vy=(y-b.y)/t*drag;b.x=x;b.y=y;
      }
      for(const o of output){
        const k=o.VertexIndex,a=nodes[k-1],b=nodes[k],x=b.x-a.x,y=b.y-a.y;
        let value=o.Type==='X'?x:o.Type==='Y'?y:Math.atan2(x,y)-
          (k>1?Math.atan2(a.x-nodes[k-2].x,a.y-nodes[k-2].y):angle);
        value*=o.Scale*(o.Reflect?-1:1);
        const j=ids[o.Destination.Id];
        if(Number.isFinite(value))p.values[j]+=(Math.max(p.minimumValues[j],Math.min(p.maximumValues[j],value))-p.values[j])*o.Weight*.01;
      }
    }
  }
  return {update,count:groups.length};
}

function rigDriver(model,pack,settings){
  const p=model.parameters,ids=Object.fromEntries(p.ids.map((s,i)=>[s,i]));
  const groups=name=>(pack.groups||[]).filter(g=>g.Name===name).flatMap(g=>g.Ids).filter(s=>ids[s]!=null);
  const eyes=groups('EyeBlink'),lips=groups('LipSync');
  const params=Object.create(null),defaults={},auto={};
  for(const id of Object.keys(rigParams)){
    const key=id.toLowerCase().replaceAll('_','');
    defaults[id]=p.ids.find(s=>s.toLowerCase().replaceAll('_','')===key) || '';
  }
  defaults.ParamEyeLOpen||=eyes[0]||'';
  defaults.ParamEyeROpen||=eyes[1]||eyes[0]||'';
  defaults.ParamMouthOpenY||=lips[0]||'';
  const clips=pack.library.map(({name,group,expression,data},i)=>{
    const label=(group && group!==name?group+' · ':'')+name;
    const curves=expression?[]:(data.Curves||[]).filter(c=>c.Target==='Parameter'&&ids[c.Id]!=null && validRigCurve(c));
    const values=expression?(data.Parameters||[]).filter(v=>ids[v.Id]!=null && Number.isFinite(v.Value)):[];
    if(expression?!values.length:!curves.length||!(data.Meta?.Duration>0))return null;
    return {key:'clip'+i,label,expression,curves,values,duration:expression?2.3:data.Meta.Duration};
  }).filter(Boolean);
  const library=new Map(clips.map(c=>[c.key,c]));
  for(const [name,regex] of Object.entries(rigPatterns)){
    auto[name]=clips.find(c=>regex.test(c.label.toLowerCase()))?.key||'';
  }
  const physics=rigPhysics(pack.physics,p,ids);
  const actor=createPerformance(p,params,Object.fromEntries(['smile','sad','surprised','angry','shy'].map(s=>[s,{Parameters:[]}])));
  let config,action='',start=0,rest=0,lastBlink=-5,nextBlink=2,preview='',until=0;
  function configure(value){
    config=value;
    Object.assign(params,ids);
    for(const k of Object.keys(defaults))params[k]=ids[value.parameters[k]||defaults[k]];
  }
  configure(settings);
  function mapped(key){return library.get(config.actions[key]||auto[key])}
  function play(name,t,test=false,override=''){
    action=name;start=t;preview=override;
    until=test?t+(override?library.get(override)?.duration||2:Math.max(2,mapped(name)?.duration||0)):0;
    if(name==='blink'){lastBlink=t;nextBlink=t+3}
  }
  function mix(i,x,w=1){
    if(i==null||!Number.isFinite(x))return;
    p.values[i]+=w*(Math.max(p.minimumValues[i],Math.min(p.maximumValues[i],x))-p.values[i]);
  }
  function clip(c,time,repeat=false){
    if(!c||time<0||!repeat&&time>=c.duration)return;
    const local=repeat?time%c.duration:time;
    const weight=repeat?1:Math.min(1,local*7,(c.duration-local)*5);
    for(const v of c.curves)mix(ids[v.Id],window.cubismSample(v.Segments,local),weight);
    for(const v of c.values){
      const j=ids[v.Id],base=p.values[j];
      mix(j,v.Blend==='Multiply'?base*v.Value:v.Blend==='Overwrite'?v.Value:base+v.Value,weight);
    }
  }
  function update(t,dt,signals,sleep,mouth){
    const age=t-start,testing=t<until;
    const resting=testing?action==='sleep':sleep;
    rest=Math.max(0,Math.min(1,rest+dt*(resting?1.35:-1.65)));
    p.values.set(p.defaultValues);
    if(config.idle){
      mix(params.ParamBreath,.5-.42*Math.cos(t*1.8));
      clip(mapped('idle'),t,true);
    }
    const x=config.gaze?signals.x||0:0,y=config.gaze?signals.y||0:0;
    mix(params.ParamEyeBallX,x,.85);mix(params.ParamEyeBallY,y,.85);
    Object.assign(actor.target,signals,{x,y});
    actor.pose(t,dt,action,age);
    if(signals.walking)clip(mapped('walk'),t,true);
    if(!testing && (resting||mouth!=null))clip(mapped(resting?'sleep':'talk'),t,true);
    if(!mapped(action) && age<1.4 && age>=0){
      const strength=Math.sin(age/1.4*Math.PI)**2;
      if(action==='nod')mix(params.ParamAngleY,-14,strength);
      if(action==='shake')mix(params.ParamAngleX,18*Math.sin(age*9),strength);
    }
    if(testing && preview)clip(library.get(preview),age);
    else if(action!=='blink'&&action!=='sleep'&&!(action==='talk'&&mouth!=null))clip(mapped(action),age);
    if(t>=nextBlink){lastBlink=t;nextBlink=t+2.5+Math.random()*3}
    const blink=1-Math.min(1,Math.abs(t-lastBlink-.11)/.11);
    if(mapped('blink')&&!resting&&!(testing&&preview))clip(mapped('blink'),t-lastBlink);
    const close=Math.max(rest,mapped('blink')?0:blink);
    if(close>0)for(const i of new Set([params.ParamEyeLOpen,params.ParamEyeROpen]))mix(i,0,close);
    if(rest>0)mix(params.ParamAngleY,-10,rest);
    if(testing&&action==='talk'&&!preview)mouth=(1-Math.cos(age*13))*.42;
    if(mouth!=null && !resting){
      mix(params.ParamMouthOpenY,mouth);
      if(!config.parameters.ParamMouthOpenY)for(const id of lips)mix(ids[id],mouth);
    }
    if(config.physics)physics.update(dt);
    model.update();
  }
  return {configure,play,update,params,defaults,auto,clips,ids:p.ids,mapped,physics:physics.count};
}
