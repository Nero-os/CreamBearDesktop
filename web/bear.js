// Cubism Core owns the deformers. This renderer targets CreamBear's single normal-blend atlas.
(() => {
  const canvas = document.querySelector('#model');
  let action = '', start = 0, sleep = false;
  window.bear = (name) => {
    sleep = name === 'sleep';
    action = name;
    start = performance.now();
    document.body.classList.toggle('sleeping', sleep);
  };

  function sample(segments, time) {
    let x = segments[0], y = segments[1];
    for (let i=2; i<segments.length;) {
      const type = segments[i++];
      if (type === 1) {
        const [a,b,c,d,u,v] = segments.slice(i,i+6);
        if (time <= u) {
          const cubic = (p,q,r,s,t) => p*(1-t)**3 + 3*q*t*(1-t)**2 + 3*r*t*t*(1-t) + s*t**3;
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

  async function live(){
    const core = window.Live2DCubismCore;
    const gl = canvas.getContext('webgl',{alpha:true, premultipliedAlpha:true, antialias:true});
    if(!gl || !core) throw Error('no WebGL');
    const base='model/CreamBear';
    const texture = new Image();
    texture.src=base+'.4096/texture_00.png';
    const names=['idle','blink','nod','talk','shake'];
    const [bytes, motions] = await Promise.all([
      fetch(base+'.moc3').then(r=>r.arrayBuffer()),
      Promise.all(names.map(k=>fetch(base+'.'+k+'.motion3.json').then(r=>r.json()))),
      texture.decode()
    ]);
    const moc=core.Moc.fromArrayBuffer(bytes), model=core.Model.fromMoc(moc);
    const p=model.parameters, draw=model.drawables;
    const index=Object.fromEntries(p.ids.map((id,i)=>[id,i]));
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
    function buffer(target, data){
      const b=gl.createBuffer(); gl.bindBuffer(target,b); gl.bufferData(target,data,gl.STATIC_DRAW);return b;
    }
    const meshes=draw.ids.map((_,i)=>({i,xy:gl.createBuffer(),
      uv:buffer(gl.ARRAY_BUFFER,draw.vertexUvs[i]),tri:buffer(gl.ELEMENT_ARRAY_BUFFER,draw.indices[i])}));
    let last=-100,blink=1.8;
    function render(now){
      if(now-last < (sleep?100:32)) return;
      last=now;
      const w=canvas.clientWidth,h=canvas.clientHeight;
      if(!w||!h) return;
      const d=Math.min(devicePixelRatio,2);
      if(canvas.width!==Math.round(w*d)||canvas.height!==Math.round(h*d)){
        canvas.width=Math.round(w*d);canvas.height=Math.round(h*d);gl.viewport(0,0,canvas.width,canvas.height);
      }
      const t=now/1000, since=(now-start)/1000;
      p.values.set(p.defaultValues);
      apply(clips.idle,t%clips.idle.Meta.Duration);
      const a=clips[action];
      if(a && since<a.Meta.Duration) apply(a,since,Math.min(1,since*6,(a.Meta.Duration-since)*5));
      if(t>=blink){
        if(t-blink>clips.blink.Meta.Duration) blink=t+2+Math.random()*3;
        else apply(clips.blink,t-blink);
      }
      if(sleep) p.values[index.ParamEyeLOpen]=p.values[index.ParamEyeROpen]=0;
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
        gl.bufferData(gl.ARRAY_BUFFER,draw.vertexPositions[i],gl.DYNAMIC_DRAW);
        gl.vertexAttribPointer(pos,2,gl.FLOAT,false,0,0);
        gl.bindBuffer(gl.ARRAY_BUFFER,m.uv);gl.vertexAttribPointer(uv,2,gl.FLOAT,false,0,0);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,m.tri);gl.uniform1f(opacity,draw.opacities[i]);
        gl.drawElements(gl.TRIANGLES,draw.indices[i].length,gl.UNSIGNED_SHORT,0);
      }
      draw.resetDynamicFlags();
      document.body.dataset.model='live';
    }
    function frame(t){render(t);requestAnimationFrame(frame)}
    canvas.addEventListener('webglcontextlost',()=>document.body.dataset.model='fallback');
    frame(performance.now());
  }
  live().catch(e=>{document.body.dataset.model='fallback: '+e.message;});
})();
