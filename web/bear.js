// Cubism Core owns the deformers. This renderer targets CreamBear's single normal-blend atlas.
(() => {
  const canvas = document.querySelector('#model');
  let action = '', start = 0, sleep = false, starting = false;
  const signals={};
  window.bearSignals=signals;
  window.endSpeech=()=>{if(action==='talk'&&!sleep)window.bear('idle')};
  window.bear = (name) => {
    sleep = name === 'sleep';
    if (!sleep && name!=='wake') {
      starting = true;
      action = name;
      start = performance.now();
    }
    document.body.classList.toggle('sleeping', sleep);
  };

  function cubic(p,q,r,s,t) {
    return p*(1-t)**3 + 3*q*t*(1-t)**2 + 3*r*t*t*(1-t) + s*t**3;
  }
  function sample(segments, time) {
    let x = segments[0], y = segments[1];
    for (let i=2; i<segments.length;) {
      const type = segments[i++];
      if (type === 1) {
        const a=segments[i], b=segments[i+1], c=segments[i+2], d=segments[i+3], u=segments[i+4], v=segments[i+5];
        if (time <= u) {
          let lo=0, hi=1;
          for(let k=0; k<10; k++){
            const mid=(lo+hi)/2;
            if(cubic(x,a,c,u,mid)<time) lo=mid; else hi=mid;
          }
          return cubic(y,b,d,v,(lo+hi)/2);
        }
        x=u; y=v; i+=6;
      } else {
        const u=segments[i++], v=segments[i++];
        if(time <= u) return type===2 ? y : type===3 ? v : y+(v-y)*(time-x)/(u-x);
        x=u; y=v;
      }
    }
    return y;
  }

  window.cubismSample=sample;
  async function live(){
    const core = window.Live2DCubismCore;
    const gl = canvas.getContext('webgl',{alpha:true, premultipliedAlpha:true, antialias:true});
    if(!gl || !core) throw Error('no WebGL');
    const base='model/CreamBear';
    const texture = new Image();
    texture.src=base+'.4096/texture_00.png';
    const names=['idle','blink','nod','talk','shake'];
    const faces=['smile','shy','sad','surprised','angry'];
    const [bytes, motions,expressions] = await Promise.all([
      fetch(base+'.moc3').then(r=>r.arrayBuffer()),
      Promise.all(names.map(k=>fetch(base+'.'+k+'.motion3.json').then(r=>r.json()))),
      Promise.all(faces.map(k=>fetch(base+'.'+k+'.exp3.json').then(r=>r.json()))),
      texture.decode()
    ]);
    const moc=core.Moc.fromArrayBuffer(bytes), model=core.Model.fromMoc(moc);
    const p=model.parameters, draw=model.drawables;
    model.update();
    const neck=bindCreamBearNeck(draw,model.canvasinfo);
    const index=Object.fromEntries(p.ids.map((id,i)=>[id,i]));
    const stride=makeStride(draw,neck.body,model.canvasinfo);
    const actor=createPerformance(p,index,Object.fromEntries(faces.map((k,i)=>[k,expressions[i]])));
    const clips=Object.fromEntries(names.map((k,i)=>[k,motions[i]]));
    function apply(clip,t,weight=1) {
      for(const c of clip.Curves){
        const i=index[c.Id];
        if(i != null) p.values[i]+=weight*(sample(c.Segments,t)-p.values[i]);
      }
    }
    const prog=gl.createProgram();
    function shader(kind,src){
      const s=gl.createShader(kind);
      gl.shaderSource(s,src); gl.compileShader(s);
      if(!gl.getShaderParameter(s,gl.COMPILE_STATUS)) throw Error('shader');
      gl.attachShader(prog,s);
    }
    shader(gl.VERTEX_SHADER,'attribute vec2 pos,uv; varying vec2 tex; uniform vec4 framing; void main(){tex=vec2(uv.x,1.-uv.y); gl_Position=vec4(pos*framing.xy+framing.zw,0.,1.);}');
    shader(gl.FRAGMENT_SHADER,'precision mediump float; varying vec2 tex; uniform sampler2D atlas; uniform float opacity; void main(){gl_FragColor=texture2D(atlas,tex)*opacity;}');
    gl.linkProgram(prog); gl.useProgram(prog);
    gl.bindTexture(gl.TEXTURE_2D,gl.createTexture());
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,texture);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.enable(gl.BLEND);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
    const framing=gl.getUniformLocation(prog,'framing'), opacity=gl.getUniformLocation(prog,'opacity');
    const pos=gl.getAttribLocation(prog,'pos'),uv=gl.getAttribLocation(prog,'uv');
    gl.enableVertexAttribArray(pos);gl.enableVertexAttribArray(uv);
    function buffer(target, data, usage=gl.STATIC_DRAW){
      const b=gl.createBuffer(); gl.bindBuffer(target,b); gl.bufferData(target,data,usage);return b;
    }
    const meshes=draw.ids.map((_,i)=>({i,xy:buffer(gl.ARRAY_BUFFER,draw.vertexPositions[i].byteLength,gl.DYNAMIC_DRAW),
      uv:buffer(gl.ARRAY_BUFFER,draw.vertexUvs[i]),tri:buffer(gl.ELEMENT_ARRAY_BUFFER,draw.indices[i])}));
    let last=0,next=0,blink=1.8,rest=0,ready=false;
    const previous=p.defaultValues.slice(), startPose=p.defaultValues.slice();
    function blend(i,target,weight) {
      p.values[i]+=(target-p.values[i])*weight;
    }
    function doze(t,dt) {
      rest=Math.max(0,Math.min(1,rest+dt*(sleep?1/0.95:-1/0.72)));
      if(!rest) return;
      const amount=rest*rest*(3-2*rest);
      const phase=t*2*Math.PI/5.6;
      const wave=Math.sin(phase);
      blend(index.ParamBreath,0.5+0.4*wave,amount);
      blend(index.ParamBodyAngleX,0,amount);
      blend(index.ParamBodyAngleY,-1.6+1.1*wave,amount);
      blend(index.ParamBodyAngleZ,-0.6,amount);
      blend(index.ParamAngleX,0,amount);
      blend(index.ParamAngleY,-8+1.2*Math.sin(phase-0.4),amount);
      blend(index.ParamAngleZ,-3+0.4*Math.cos(phase),amount);
      const lids=Math.min(1,rest*3);
      const closed=lids*lids*(3-2*lids);
      blend(index.ParamEyeLOpen,0,closed);
      blend(index.ParamEyeROpen,0,closed);
    }
    function render(now){
      if(document.body.classList.contains('customLook'))return;
      // Keep the cadence across fractional refresh intervals, skipping missed frames.
      if(now+1<next) return;
      const interval=1000/60;
      next+=interval*(1+Math.floor((now+1-next)/interval));
      const dt=Math.min(0.1,(now-last)/1000);
      last=now;
      const w=canvas.clientWidth,h=canvas.clientHeight;
      if(!w||!h) return;
      const d=Math.min(devicePixelRatio,2);
      if(canvas.width!==Math.round(w*d)||canvas.height!==Math.round(h*d)){
        canvas.width=Math.round(w*d);canvas.height=Math.round(h*d);gl.viewport(0,0,canvas.width,canvas.height);
      }
      const t=now/1000, since=Math.max(0,(now-start)/1000);
      if(starting) {
        startPose.set(previous);
        starting=false;
      }
      p.values.set(p.defaultValues);
      apply(clips.idle,t%clips.idle.Meta.Duration);
      const a=clips[action];
      if(a && since<a.Meta.Duration) {
        apply(a,since,Math.min(1,since*6,(a.Meta.Duration-since)*5));
      }
      Object.assign(actor.target,signals);
      actor.pose(t,dt,action,since);
      if(since<0.16 && action) {
        const f=since/0.16;
        for(let i=0;i<p.values.length;i++) blend(i,startPose[i],1-f*f*(3-2*f));
      }
      previous.set(p.values);
      if(t>=blink){
        if(t-blink>clips.blink.Meta.Duration) blink=t+2+Math.random()*3;
        else apply(clips.blink,t-blink);
      }
      doze(t,dt);
      const mouth=window.voiceMouth?.(dt);
      if(mouth!=null){
        blend(index.ParamMouthOpenY,mouth,1);
        blend(index.ParamA,.62*mouth,1);
        blend(index.ParamO,.22*mouth,1);
      }
      model.update();
      // Frame the bust on the companion page, and show the complete model in pet mode.
      const pet=document.body.classList.contains('pet');
      const scale=pet?Math.min(h/1.345,w/.64):Math.min(w/.48,h/.57);
      const x=pet?.012:.034, top=pet?.675:.68;
      gl.uniform4f(framing,2*scale/w,2*scale/h,2*x*scale/w,1-2*top*scale/h);
      gl.clear(gl.COLOR_BUFFER_BIT);
      meshes.sort((a,b)=>draw.renderOrders[a.i]-draw.renderOrders[b.i]);
      for(const m of meshes){
        const i=m.i;
        if(draw.opacities[i]<=0) continue;
        gl.bindBuffer(gl.ARRAY_BUFFER,m.xy);
        const xy=i===neck.body?neck.positions():draw.vertexPositions[i];
        if(i===neck.body)actor.feet(stride,xy);
        gl.bufferSubData(gl.ARRAY_BUFFER,0,xy);
        gl.vertexAttribPointer(pos,2,gl.FLOAT,false,0,0);
        gl.bindBuffer(gl.ARRAY_BUFFER,m.uv);gl.vertexAttribPointer(uv,2,gl.FLOAT,false,0,0);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,m.tri);gl.uniform1f(opacity,draw.opacities[i]);
        gl.drawElements(gl.TRIANGLES,draw.indices[i].length,gl.UNSIGNED_SHORT,0);
      }
      draw.resetDynamicFlags();
      if(!ready) {
        document.body.dataset.model='live';
        ready=true;
      }
    }
    function frame(t){render(t);requestAnimationFrame(frame)}
    canvas.addEventListener('webglcontextlost',()=>document.body.dataset.model='fallback');
    frame(performance.now());
  }
  live().catch(e=>{document.body.dataset.model='fallback: '+e.message;});
})();
