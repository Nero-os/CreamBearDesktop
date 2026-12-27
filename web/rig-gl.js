'use strict';
// Independent Cubism renderer for imported meshes. Never apply the built-in neck/stride corrections here.
function rigRenderer(canvas,model,images){
  const gl=canvas.getContext('webgl',{alpha:true,premultipliedAlpha:true,antialias:true});
  if(!gl)throw Error('当前设备无法启用 WebGL。');
  const d=model.drawables,c=model.canvasinfo,u=window.Live2DCubismCore.Utils;
  if(!d.count||d.count>5000||!c.CanvasWidth||!c.CanvasHeight||!c.PixelsPerUnit||
    Array.from(d.textureIndices).some(n=>!images[n]))throw Error('模型网格或贴图索引不完整。');
  const release=[];
  function own(kind){
    const obj=gl['create'+kind]();
    if(!obj)throw Error('显存不足，无法打开模型。');
    release.push(()=>gl['delete'+kind](obj));return obj;
  }
  function dispose(){while(release.length)release.pop()()}
  try{
    const program=own('Program');
    function compile(type,src){
      const shader=gl.createShader(type);
      gl.shaderSource(shader,src);gl.compileShader(shader);
      gl.attachShader(program,shader);gl.deleteShader(shader);
    }
    compile(gl.VERTEX_SHADER,
      'attribute vec2 pos,uv; uniform vec4 frame; varying vec2 tex; void main(){tex=vec2(uv.x,1.-uv.y);gl_Position=vec4(pos*frame.xy+frame.zw,0.,1.);}');
    compile(gl.FRAGMENT_SHADER,[
      'precision mediump float;',
      'uniform sampler2D atlas,mask; uniform float opacity,clipMode; uniform vec2 view;',
      'uniform vec3 mult,screen; varying vec2 tex;',
      'void main(){vec4 col=texture2D(atlas,tex);',
      'col.rgb*=mult;col.rgb+=screen*(col.a-col.rgb);',
      'float a=1.;if(clipMode!=0.){a=texture2D(mask,gl_FragCoord.xy/view).a;if(clipMode<0.)a=1.-a;}',
      'gl_FragColor=col*(opacity*a);}'].join('\n'));
    gl.linkProgram(program);
    if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error('无法创建模型着色器。');
    gl.useProgram(program);
    const pos=gl.getAttribLocation(program,'pos'),uv=gl.getAttribLocation(program,'uv');
    gl.enableVertexAttribArray(pos);gl.enableVertexAttribArray(uv);
    const loc=Object.fromEntries(['frame','view','atlas','mask','mult','screen','opacity','clipMode'].map(k=>[k,gl.getUniformLocation(program,k)]));
    gl.uniform1i(loc.atlas,0);gl.uniform1i(loc.mask,1);
    gl.enable(gl.BLEND);gl.disable(gl.CULL_FACE);gl.clearColor(0,0,0,0);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    function texture(){
      const tex=own('Texture');
      gl.bindTexture(gl.TEXTURE_2D,tex);
      for(const wrap of [gl.TEXTURE_WRAP_S,gl.TEXTURE_WRAP_T])gl.texParameteri(gl.TEXTURE_2D,wrap,gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
      return tex;
    }
    const textures=images.map(img=>{
      if(Math.max(img.width,img.height)>gl.getParameter(gl.MAX_TEXTURE_SIZE))throw Error('贴图超过当前显卡支持的尺寸。');
      const tex=texture();
      gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,img);
      if(gl.getError()!==gl.NO_ERROR)throw Error('无法载入模型贴图，请降低分辨率。');
      return tex;
    });
    const mask=texture(),fbo=own('Framebuffer');
    function buffer(array,target=gl.ARRAY_BUFFER){
      const b=own('Buffer');gl.bindBuffer(target,b);
      gl.bufferData(target,array,typeof array==='number'?gl.DYNAMIC_DRAW:gl.STATIC_DRAW);
      return b;
    }
    const meshes=d.ids.map((_,i)=>({
      xy:buffer(d.vertexPositions[i].byteLength),uv:buffer(d.vertexUvs[i]),
      triangles:buffer(d.indices[i],gl.ELEMENT_ARRAY_BUFFER),masks:Array.from(d.masks[i]||[])
    }));
    const order=meshes.map((_,i)=>i);
    function draw(i,writing=false){
      const m=meshes[i],flags=d.constantFlags[i],color=4*i;
      if(!m||!d.indices[i].length)return;
      gl.uniform1f(loc.opacity,writing?1:d.opacities[i]);
      gl.uniform1f(loc.clipMode,writing||!m.masks.length?0:u.hasIsInvertedMaskBit(flags)?-1:1);
      gl.uniform3fv(loc.mult,d.multiplyColors.subarray(color,color+3));
      gl.uniform3fv(loc.screen,d.screenColors.subarray(color,color+3));
      if(!writing&&u.hasBlendAdditiveBit(flags))gl.blendFuncSeparate(gl.ONE,gl.ONE,gl.ZERO,gl.ONE);
      else if(!writing&&u.hasBlendMultiplicativeBit(flags))gl.blendFuncSeparate(gl.DST_COLOR,gl.ONE_MINUS_SRC_ALPHA,gl.ZERO,gl.ONE);
      else gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
      gl.bindTexture(gl.TEXTURE_2D,textures[d.textureIndices[i]]);
      gl.bindBuffer(gl.ARRAY_BUFFER,m.xy);
      gl.bufferSubData(gl.ARRAY_BUFFER,0,d.vertexPositions[i]);
      gl.vertexAttribPointer(pos,2,gl.FLOAT,false,0,0);
      gl.bindBuffer(gl.ARRAY_BUFFER,m.uv);gl.vertexAttribPointer(uv,2,gl.FLOAT,false,0,0);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,m.triangles);
      gl.drawElements(gl.TRIANGLES,d.indices[i].length,gl.UNSIGNED_SHORT,0);
    }
    let initialized=false;
    function render(w,h,frame,flip){
      if(gl.isContextLost())throw Error('显卡连接中断，请重新选择模型。');
      if(!initialized||canvas.width!==w||canvas.height!==h){
        initialized=true;
        canvas.width=w;canvas.height=h;
        gl.viewport(0,0,w,h);gl.uniform2f(loc.view,w,h);
        gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,mask);
        gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,w,h,0,gl.RGBA,gl.UNSIGNED_BYTE,null);
        gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);
        gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,mask,0);
        gl.bindFramebuffer(gl.FRAMEBUFFER,null);gl.activeTexture(gl.TEXTURE0);
      }
      const scale=Math.min(w/c.CanvasWidth,h/c.CanvasHeight)*frame.zoom/100,sign=flip?-1:1;
      gl.uniform4f(loc.frame,2*sign*c.PixelsPerUnit*scale/w,2*c.PixelsPerUnit*scale/h,
        .02*frame.x+sign*(2*c.CanvasOriginX-c.CanvasWidth)*scale/w,
        -.02*frame.y+(c.CanvasHeight-2*c.CanvasOriginY)*scale/h);
      gl.clear(gl.COLOR_BUFFER_BIT);
      order.sort((a,b)=>d.renderOrders[a]-d.renderOrders[b]);
      let prev='';
      for(const i of order){
        if(d.opacities[i]<=0||!u.hasIsVisibleBit(d.dynamicFlags[i]))continue;
        const group=meshes[i].masks, key=group.join(',');
        if(group.length && key!==prev){
          // Render the union of this mesh's masks without sampling the attached texture.
          gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,textures[0]);gl.activeTexture(gl.TEXTURE0);
          gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);gl.clear(gl.COLOR_BUFFER_BIT);
          for(const id of group)draw(id,true);
          gl.bindFramebuffer(gl.FRAMEBUFFER,null);
          gl.activeTexture(gl.TEXTURE1);gl.bindTexture(gl.TEXTURE_2D,mask);gl.activeTexture(gl.TEXTURE0);
          prev=key;
        }
        draw(i);
      }
      d.resetDynamicFlags();
    }
    return {render,dispose};
  }catch(e){dispose();throw e}
}
