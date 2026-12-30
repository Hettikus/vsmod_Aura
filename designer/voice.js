// A note's two endpoints share their timing across the pitch and volume tracks.
function voiceTimeline(layer){
  const area=div('voice-editor')
  const ns='http://www.w3.org/2000/svg'
  function shape(tag,attrs,label){
    const node=document.createElementNS(ns,tag)
    for(const [k,v] of Object.entries(attrs))node.setAttribute(k,v)
    if(label!=null)node.textContent=label
    return node
  }
  const plot=shape('svg',{viewBox:'0 0 540 238',role:'group','aria-label':'Voice timeline'})
  const cursor=shape('line',{y1:19,y2:210,stroke:'#fff','stroke-width':1.5,'pointer-events':'none'})
  area.seek=time=>{
    if(time==null)return cursor.remove()
    const x=62+460*time/extent
    cursor.setAttribute('x1',x)
    cursor.setAttribute('x2',x)
    if(!cursor.parentNode)plot.append(cursor)
  }
  const readout=div('help','Drag the circles to adjust time and pitch or volume. Use the note fields below for exact values.')
  area.append(plot,readout)
  let extent,high,drag
  const clamp=(n,min,max)=>Math.max(min,Math.min(max,n))
  const round=n=>Math.round(n*1000)/1000
  const pair=v=>Array.isArray(v)?v:[v??1,v??1]
  function times(){
    let end=0
    return layer.notes.map(n=>{
      const start=Number(n.start??end)
      end=start+Number(n.duration)
      return [start,end]
    })
  }
  function draw(){
    const offsets=times()
    if(!drag){
      extent=Math.max(.5,Math.ceil(Math.max(0,...offsets.flat())*10)/10)
      high=Math.max(2,...layer.notes.flatMap(n=>pair(n.pitch).filter(Number.isFinite)))
    }
    plot.replaceChildren()
    const x=t=>62+460*t/extent
    for(let i=0;i<=4;i++){
      const t=extent*i/4
      plot.append(shape('line',{x1:x(t),x2:x(t),y1:18,y2:210,class:'gridline'}),
        shape('text',{x:x(t),y:228,'text-anchor':'middle'},round(t)+'s'))
    }
    for(const [key,y0,low,max,color] of [['pitch',19,.1,high,'#ffcf85'],['volume',130,0,1,'#86dac4']]){
      const y=v=>y0+78*(1-(clamp(Number(v)||0,low,max)-low)/(max-low))
      plot.append(shape('text',{x:6,y:y0+42,fill:color},human(key)))
      for(const v of [low,(max+low)/2,max]){
        plot.append(shape('line',{x1:62,x2:522,y1:y(v),y2:y(v),class:'gridline'}))
        if(v!==(max+low)/2)plot.append(shape('text',{x:54,y:y(v)+4,'text-anchor':'end'},round(v)))
      }
      layer.notes.forEach((note,i)=>{
        const values=pair(note[key]),[a,b]=offsets[i]
        plot.append(shape('line',{x1:x(a),x2:x(b),y1:y(values[0]),y2:y(values[1]),stroke:color,'stroke-width':3}))
        for(const k of [0,1]){
          const title='Note '+(i+1)+' '+key+' '+(k?'end':'start')
          const handle=shape('circle',{cx:x(offsets[i][k]),cy:y(values[k]),r:5,fill:color,
            'data-point':title,stroke:'#151422','stroke-width':1.5})
          handle.append(shape('title',{},title+' · '+round(offsets[i][k])+'s · '+values[k]))
          handle.onpointerdown=e=>{
            if(drag||e.button!==0)return
            stopVoice()
            e.preventDefault()
            plot.setPointerCapture(e.pointerId)
            drag={id:e.pointerId,i,k,key,y0,max,low,a,b,values,original:clone(note)}
          }
          plot.append(handle)
        }
      })
    }
  }
  plot.onpointermove=e=>{
    if(!drag||drag.id!==e.pointerId)return
    const {i,k,key,y0,max,low,a,b,values}=drag
    const p=new DOMPoint(e.clientX,e.clientY).matrixTransform(plot.getScreenCTM().inverse())
    const t=round((p.x-62)*extent/460)
    const value=round(clamp(max-(p.y-y0)/78*(max-low),low,key==='pitch'?4:1))
    const note=layer.notes[i]
    if(k)note.duration=round(clamp(t-a,.01,10))
    else{
      note.start=round(clamp(t,Math.max(0,b-10),Math.min(60,b-.01)))
      note.duration=round(b-note.start)
    }
    note[key]=[...values]
    note[key][k]=value
    readout.textContent='Note '+(i+1)+' · '+round(times()[i][k])+' s · '+human(key)+' '+value
    draw()
    preview()
  }
  function finish(e,cancel){
    if(!drag||drag.id!==e.pointerId)return
    if(cancel)layer.notes[drag.i]=drag.original
    drag=null
    commit()
  }
  plot.onpointerup=e=>finish(e,false)
  plot.onpointercancel=e=>finish(e,true)
  plot.onlostpointercapture=e=>finish(e,true)
  area.redraw=draw
  draw()
  return area
}
