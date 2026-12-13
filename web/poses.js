// The original rig has a single full-body mesh. Apply a small alternating
// stride below the hips on the collar scratch buffer, never on Cubism memory.
function makeStride(draw,body,canvas){
  const rest=draw.vertexPositions[body],legs=[];
  for(let i=0;i<rest.length;i+=2){
    const x=canvas.CanvasOriginX+rest[i]*canvas.PixelsPerUnit;
    const y=canvas.CanvasOriginY-rest[i+1]*canvas.PixelsPerUnit;
    if(y<1065)continue;
    const f=Math.min(1,(y-1065)/235);
    legs.push({i,side:x<480?-1:1,weight:f*f*(3-2*f)/canvas.PixelsPerUnit});
  }
  return (xy,phase,direction,strength)=>{
    if(strength<0.001)return;
    // Each step moves the window 12 DIPs. The supporting foot moves back
    // at the same velocity. Ease the swinging foot through toe-off and landing.
    const step=Math.floor(phase), t=phase-step;
    const support=(step%2===0?1:-1);
    for(const {i,side,weight} of legs){
      const planted=side===support;
      const shift=planted?1-2*t:-1-2*t+4*t*t*(3-2*t);
      xy[i]+=weight*strength*direction*26*shift;
      if(!planted)xy[i+1]+=weight*strength*35*Math.sin(t*Math.PI)**2;
    }
  };
}

function createPerformance(p,index,expressions){
  const clamp=(x,lo,hi)=>Math.max(lo,Math.min(hi,x));
  let gazeX=0,gazeY=0,focus=0,hold=0,walk=0,phase=0,direction=1,lean=0;
  const target={x:0,y:0,busy:false,held:false,walking:false,step:0,dir:1,perched:false};
  function mix(id,value,weight){
    const i=index[id];
    if(i==null)return;
    p.values[i]=clamp(p.values[i]+(value-p.values[i])*weight,p.minimumValues[i],p.maximumValues[i]);
  }
  function offset(id,value){mix(id,p.values[index[id]]+value,1)}
  function expression(name,w){
    for(const v of expressions[name].Parameters){
      const base=p.values[index[v.Id]];
      mix(v.Id,v.Blend==='Multiply'?base*v.Value:v.Blend==='Add'?base+v.Value:v.Value,w);
    }
  }
  function pose(t,dt,name,age){
    const ease=1-Math.exp(-dt*6);
    gazeX+=(target.x-gazeX)*ease;
    gazeY+=(target.y-gazeY)*ease;
    focus+=(Number(target.busy)-focus)*ease;
    hold+=(Number(target.held)-hold)*ease;
    lean+=(Number(target.perched)-lean)*ease;
    walk+=(Number(target.walking)-walk)*(1-Math.exp(-dt*14));
    if(target.walking){phase=target.step;direction=target.dir}
    offset('ParamAngleX',gazeX*10+focus*2*Math.sin(2*t)+walk*direction*7);
    offset('ParamAngleY',gazeY*6-focus*5+hold*6+lean*3);
    offset('ParamAngleZ',-gazeX*2.5+hold*5*Math.sin(6*t)+lean*4);
    offset('ParamBodyLean',gazeX*0.55+hold*1.4*Math.sin(6*t)+lean*(1.6+.35*Math.cos(t)));
    offset('ParamBodyAngleX',lean*2.2);
    offset('ParamBodyAngleY',-lean*3.5);
    offset('ParamBustY',lean*.5);
    offset('ParamBodyAngleY',walk*4*Math.sin(Math.PI*phase)**2);
    offset('ParamBodyAngleZ',walk*1.5*Math.cos(Math.PI*phase));
    mix('ParamMouthForm',-0.35,focus);
    if(hold>0.005)expression('surprised',hold*.75);
    const duration={look:4.8,stretch:3.8,yawn:3.3,dream:5.4,smile:2.3,proud:2.6,
      puzzled:2.7,sad:2.8,shy:2.1,surprised:1.4,think:3.5,shake:1.67,nod:1.58}[name];
    if(!duration || age>=duration)return;
    const u=age/duration,w=Math.sin(Math.PI*u)**2;
    function turn(x,y,z){
      mix('ParamAngleX',x,w);mix('ParamAngleY',y,w);mix('ParamAngleZ',z,w);
    }
    function closeEyes(amount){
      mix('ParamEyeLOpen',0,amount);mix('ParamEyeROpen',0,amount);
    }
    switch(name){
      case 'look': {
        const s=Math.sin(2*Math.PI*u);
        turn(21*s,3,-5*s);mix('ParamBodyAngleX',4*s,w);break;
      }
      case 'stretch':
        turn(-4,12,-6);mix('ParamBodyAngleY',8,w);mix('ParamBreath',1,w);
        mix('ParamBustY',.7,w);mix('ParamBodyLean',-1.6,w);closeEyes(w);break;
      case 'yawn':
        turn(1,9,-3);closeEyes(Math.min(1,w*1.4));
        mix('ParamO',.9,w*w);mix('ParamMouthOpenY',.75,w*w);break;
      case 'dream':
        turn(8,6,4);mix('ParamMouthForm',0,w);mix('ParamMouthOpenY',.16,w);break;
      case 'think':
        turn(-6,-7,-4);mix('ParamBodyLean',-.8,w);mix('ParamMouthForm',-.5,w);break;
      case 'puzzled':
        turn(-7,1,9);mix('ParamO',.45,w);mix('ParamMouthOpenY',.32,w);break;
      case 'proud':
        turn(5,9,-5);mix('ParamMouthCornerR',1,w);expression('smile',w);break;
      case 'shy':
        turn(-8,-6,5);expression('shy',w);closeEyes(.9*w);break;
      case 'smile':
        expression('smile',w);mix('ParamMouthOpenY',.5,w);
        mix('ParamBodyAngleY',5,w);turn(0,4,3);break;
      case 'sad':
        expression('sad',w);turn(-2,-10,-4);mix('ParamMouthCornerL',-1,w);break;
      case 'surprised':expression('surprised',w);turn(2,6,3);break;
      case 'nod':expression('smile',w);break;
      case 'shake':expression('angry',w);break;
    }
  }
  return {target,pose,feet:(stride,xy)=>stride(xy,phase,direction,walk)};
}
