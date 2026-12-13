// Run the real model and motion curves against a deterministic clock, without a GPU.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const {join} = require('node:path');
const read = path => fs.readFileSync(join(__dirname,'../web',path));
const loadCore=vm.compileFunction(read('vendor/live2dcubismcore.js')+'\nreturn Live2DCubismCore;', ['__dirname','require']);
const Live2DCubismCore=loadCore(__dirname,require);

async function check() {
  let now=0, next, model, frames=0, collar;
  const core=Live2DCubismCore;
  const gl=new Proxy({
    getShaderParameter:()=>true,
    clear:()=>frames++,
    bufferSubData:(_,offset,xy)=>{
      const d=model.drawables;
      if(xy.length===d.vertexPositions[d.ids.indexOf('ArtMeshTopwear')].length) collar=xy;
    }
  },{get:(obj,key)=>obj[key] ?? (()=>{})});
  const canvas={getContext:()=>gl,clientWidth:460,clientHeight:650,addEventListener(){}};
  const body={dataset:{},classList:{toggle(){},contains:()=>false}};
  const env=vm.createContext({
    document:{body,querySelector:()=>canvas}, devicePixelRatio:1,
    performance:{now:()=>now}, requestAnimationFrame:f=>next=f,
    Image:class {decode(){}},
    fetch:async path=>({json:()=>JSON.parse(read(path)),arrayBuffer:()=>new Uint8Array(read(path)).buffer}),
    window:{Live2DCubismCore:{Moc:core.Moc,Model:{fromMoc:m=>model=core.Model.fromMoc(m)}}}
  });
  vm.runInContext('Math.random=()=>0.4',env);
  vm.runInContext(read('neck.js').toString(),env);
  vm.runInContext(read('poses.js').toString(),env);
  vm.runInContext(read('bear.js').toString(),env);
  await new Promise(resolve=>setImmediate(resolve));
  assert.equal(body.dataset.model,'live');
  const d=model.drawables, p=model.parameters;
  const value=id=>p.values[p.ids.indexOf(id)];
  const bodyId=d.ids.indexOf('ArtMeshTopwear');
  const tri=d.indices[bodyId];
  function area(x,k) {
    const a=2*tri[k],b=2*tri[k+1],c=2*tri[k+2];
    return (x[b]-x[a])*(x[c+1]-x[a+1])-(x[b+1]-x[a+1])*(x[c]-x[a]);
  }
  const original=d.vertexPositions[bodyId].slice();
  let corrected=0;
  function advance(count,hz=60) {
    for(let i=0;i<count;i++) {
      now+=1000/hz;
      next(now);
      const raw=d.vertexPositions[bodyId];
      assert.notEqual(collar,raw);
      for(let k=0;k<tri.length;k+=3)
        assert.ok(area(collar,k)*area(original,k)>0,'collar triangle folded or invalid');
      for(let k=0;k<raw.length;k+=2) {
        if(!env.window.bearSignals.walking && original[k+1]<0.25) assert.equal(collar[k+1],raw[k+1]);
        corrected=Math.max(corrected,Math.abs(collar[k+1]-raw[k+1]));
      }
    }
  }
  const act=env.window.bear;
  advance(720);
  act('nod'); advance(23);
  assert.ok(corrected*model.canvasinfo.PixelsPerUnit>15);
  const low=value('ParamAngleY');
  act('nod'); advance(1);
  assert.ok(Math.abs(low-value('ParamAngleY'))<1,'interrupted nod snapped');
  advance(100);
  act('sleep'); advance(8);
  assert.ok(value('ParamEyeLOpen')>0 && value('ParamEyeLOpen')<1);
  act('wake'); advance(1);
  assert.ok(value('ParamEyeLOpen')>0 && value('ParamEyeLOpen')<1);
  act('sleep'); advance(90);
  for(const hz of [60,120,144]) {
    const start=frames;
    advance(hz,hz);
    assert.ok(Math.abs(frames-start-60)<=1);
    assert.equal(value('ParamEyeLOpen'),0);
    assert.equal(value('ParamEyeROpen'),0);
    assert.ok(value('ParamAngleY') < -6);
  }
  act('wake'); advance(60);
  assert.ok(value('ParamEyeLOpen')>0.9);
  for(const name of ['look','stretch','yawn','puzzled','smile','sad','proud','shy','surprised','think','dream','shake']){
    act(name); advance(90);
    if(name==='yawn')assert.ok(value('ParamO')>.6);
    if(name==='puzzled')assert.ok(value('ParamAngleZ')>6);
    advance(110);
  }
  const signals=env.window.bearSignals;
  signals.perched=true; signals.x=1;signals.y=1; signals.busy=true;
  advance(120);assert.ok(value('ParamBodyLean')>1);
  signals.held=true;act('puzzled');advance(180);
  Object.assign(signals,{perched:false,held:false,busy:false,x:0,y:0});
  signals.walking=true;
  for(const dir of [-1,1]){
    signals.dir=dir;
    let lift=0;
    for(let k=0;k<120;k++){
      signals.step=k/24;advance(1);
      const raw=d.vertexPositions[bodyId];
      for(let j=1;j<raw.length;j+=2)
        if(original[j]<-.5)lift=Math.max(lift,collar[j]-raw[j]);
    }
    assert.ok(lift*model.canvasinfo.PixelsPerUnit>30,'feet did not lift');
  }
  console.log('PASS expressive poses and alternating gait without triangle inversion');
  console.log('PASS collar geometry, interrupted nod, doze, wake and 60/120/144 Hz timing');
}
setImmediate(()=>check().catch(e=>{console.error(e);process.exitCode=1}));
