// The chin is painted into both the face and the collar. Bind the overlap in
// rest space once, then transfer the face's displacement to the collar.
function bindCreamBearNeck(draw, canvas) {
  const face = draw.ids.indexOf('ArtMeshFace');
  const body = draw.ids.indexOf('ArtMeshTopwear');
  const head = draw.vertexPositions[face].slice();
  const rest = draw.vertexPositions[body].slice();
  const triangles = draw.indices[face];
  const result = new Float32Array(rest.length);
  const bindings = [];

  // Use barycentric coordinates inside the face. Beyond the silhouette,
  // use the nearest edge so the collar never extrapolates a thin triangle.
  function locate(x, y) {
    let best, distance = Infinity;
    function edge(a, b) {
      const dx=head[b]-head[a], dy=head[b+1]-head[a+1];
      const rx=x-head[a], ry=y-head[a+1];
      const t=Math.max(0,Math.min(1,(rx*dx+ry*dy)/(dx*dx+dy*dy || 1)));
      const d=(rx-t*dx)**2+(ry-t*dy)**2;
      if(d<distance) {
        distance=d;
        best={a,b,c:b,u:1-t,v:t,w:0};
      }
    }
    for(let i=0;i<triangles.length;i+=3) {
      const a=2*triangles[i], b=2*triangles[i+1], c=2*triangles[i+2];
      const bx=head[b]-head[a], by=head[b+1]-head[a+1];
      const cx=head[c]-head[a], cy=head[c+1]-head[a+1];
      const rx=x-head[a], ry=y-head[a+1];
      const det=bx*cy-by*cx;
      if(det) {
        const v=(rx*cy-ry*cx)/det, w=(bx*ry-by*rx)/det;
        if(v>=0 && w>=0 && v+w<=1) return {a,b,c,u:1-v-w,v,w};
      }
      edge(a,b); edge(b,c); edge(c,a);
    }
    return best;
  }
  function smooth(lo,hi,x) {
    const t=Math.max(0,Math.min(1,(x-lo)/(hi-lo)));
    return t*t*(3-2*t);
  }
  for(let k=0;k<rest.length;k+=2) {
    const x=canvas.CanvasOriginX+rest[k]*canvas.PixelsPerUnit;
    const y=canvas.CanvasOriginY-rest[k+1]*canvas.PixelsPerUnit;
    // Full contact at the jaw, feather into the original shoulder animation.
    const weight=smooth(255,350,x)*(1-smooth(665,805,x))*(1-smooth(300,430,y));
    if(weight) bindings.push({k,weight,...locate(rest[k],rest[k+1])});
  }
  function positions() {
    const live=draw.vertexPositions[face];
    result.set(draw.vertexPositions[body]);
    for(const {k,weight,a,b,c,u,v,w} of bindings) {
      for(let j=0;j<2;j++) {
        const delta=u*(live[a+j]-head[a+j])+v*(live[b+j]-head[b+j])+w*(live[c+j]-head[c+j]);
        result[k+j]+=weight*(rest[k+j]+delta-result[k+j]);
      }
    }
    return result;
  }
  return {body,positions};
}
