// Mirror VoiceResponses.Make for vanilla players. Keep the random draws for a
// take so an edit or instrument change can be heard against the same phrase.
function voiceResponse(type,pitch,sampleLength,random){
  const delay=1.1 // BehaviorExtraSkinnable.ApplyVoice
  const between=(a,b)=>a+Math.floor(random()*(b-a))
  const [min,max,gap]={
    Meet:[2,12,.13],Idle:[3,15,.1],IdleShort:[3,7,.1],Complain:[10,22,.09],
    Laugh:[4,8,.2],Hurt:[2,5,.07],Hurt2:[2,5,.07],Smallhurt:[1,3,.08],
    Purchase:[2,4,.15],Goodbye:[2,4,.07],Death:[1,1,.3],Thrust:[1,1,.15],Shrug:[1,1,.15]
  }[type]
  let count=min===max?min:between(min,max)
  if(type==='Laugh')count=Math.floor(count*Math.max(1,pitch))
  const notes=[]
  let start=gap,word=0
  for(let i=0;i<count;i++,word++){
    const t=i/count,length=.1+random()*random()*.5
    let next=gap,p
    function pause(seconds){
      if(word>1&&random()<.35){next=seconds*delay;word=0}
    }
    function note(a,b,v,w,duration,vibrato=false){
      notes.push({start,duration,pitch:[a,b],volume:[v,w],
        vibrato:vibrato?{frequency:4/Math.PI,amplitude:.05}:null})
    }
    switch(type){
      case 'Meet':
        p=.75+.5*random()+t/3
        note(p,p*1.5,.75,.75,length)
        pause(.15)
        break
      case 'Idle': case 'IdleShort':
        note(.75+.25*random(),.75+.25*random(),.75,.75,length)
        pause(.35)
        break
      case 'Complain':
        p=.75+.5*random()
        note(p,p+.15,p,p+.15,.05)
        pause(.45)
        break
      case 'Laugh': {
        const factor=Math.min(1,1/(pitch*pitch))
        p=1.5+.1*random()-word*factor/20
        note(p,p-.05,1,.8,.1)
        next=.2*delay*factor
        break
      }
      case 'Hurt':
        p=1.75+.5*random()-t
        note(p,p-.2,1.5-t,1.5-t,length/4)
        pause(.25)
        break
      case 'Hurt2':
        p=1.75+.4*random()-t
        note(p,p,1.3-.8*t,1.3-.8*t,length)
        next=0
        break
      case 'Smallhurt':
        p=1.75+.4*random()-t
        note(p,p-.1,.7,.4,length)
        next=0
        break
      case 'Purchase': note(1.5,i===0?1.5:.9,1,.8,length);next=.3*delay;break
      case 'Goodbye': p=1.25-.6*t;note(p,p*.9,.7,.6,length);next=.25*delay;break
      case 'Death': note(.75,.3,1,.2,2.3,true);break
      case 'Thrust': note(.5,.8,.4,1,.12,true);break
      case 'Shrug': note(.9,1.5,.8,.8,.6);break
    }
    start+=next+Math.min(notes[i].duration,sampleLength)*delay
  }
  return notes
}

// VoiceLayer.Sequence applies one variation factor to both pitch endpoints.
// Only start and duration scale with speed. Vibrato is added afterwards.
function voiceNotes(layer,characterPitch,sampleLength,take){
  let draw=0,end=0
  const random=()=>take[draw++]??=Math.random()
  const speed=layer.speed??1
  const notes=layer.response?voiceResponse(layer.response,characterPitch,sampleLength,random):layer.notes
  const pair=(value=1)=>Array.isArray(value)?value:[value,value]
  return notes.map(n=>{
    const start=n.start??end
    end=start+n.duration
    const scale=characterPitch*(layer.pitch??1)*(1+(2*random()-1)*(layer.pitchVariation??0))
    return {start:start/speed,duration:n.duration/speed,vibrato:n.vibrato,
      pitch:pair(n.pitch).map(v=>v*scale),volume:pair(n.volume).map(v=>v*.8*(layer.volume??1))}
  })
}

// Schedule on the audio clock. Animation frames only move the playhead.
function scheduleVoice(context,output,buffer,notes,loopSample,begin){
  return notes.map(n=>{
    const source=context.createBufferSource(),gain=context.createGain()
    source.buffer=buffer
    source.loop=loopSample
    source.connect(gain).connect(output)
    const start=begin+n.start
    function curve(param,[a,b],low,high,vibrato){
      const amp=vibrato?.amplitude??0,hz=vibrato?.frequency??5
      // Clamp after interpolation. A glide starting above the limit has a plateau.
      const steps=amp?Math.max(16,Math.ceil(n.duration*hz*16)):a===b?1:64
      const samples=new Float32Array(steps+1)
      for(let j=0;j<=steps;j++){
        const t=j/steps
        const value=a+(b-a)*t+amp*Math.sin(2*Math.PI*hz*n.duration*t)
        samples[j]=Math.max(low,Math.min(high,value))
      }
      param.setValueCurveAtTime(samples,start,n.duration)
    }
    curve(source.playbackRate,n.pitch,.1,4,n.vibrato)
    curve(gain.gain,n.volume,0,1)
    source.start(start)
    source.stop(start+n.duration)
    return source
  })
}

const decodedVoices=new Map(),localVoices=new WeakMap(),voiceSettings=new WeakMap()
let voiceContext,activeVoice
function stopVoice(){ activeVoice?.stop() }
window.addEventListener('pagehide',stopVoice)
document.addEventListener('visibilitychange',()=>{if(document.hidden)stopVoice()})

async function voiceBuffer(context,sample){
  const bundled=typeof sample==='string'
  const cache=bundled?decodedVoices:localVoices
  if(!cache.has(sample)){
    const bytes=bundled?Uint8Array.from(atob(voiceSamples[sample]),c=>c.charCodeAt(0)).buffer:await sample.arrayBuffer()
    cache.set(sample,await context.decodeAudioData(bytes))
  }
  return cache.get(sample)
}

function showVoiceCredits(){
  const credits=div('voice-credits')
  for(const line of $('voice-credits').textContent.split('\n')){
    if(line.startsWith('https://')){
      const link=el('a','',line)
      link.href=line
      link.target='_blank'
      link.rel='noopener noreferrer'
      credits.append(link,'\n')
    }else credits.append(line+'\n')
  }
  modal('Voice credits',credits)
}

function voicePlayer(layer,definition,chart){
  const names={altoflute:'Alto flute',harmonica:'Harmonica',oboe:'Oboe',clarinet:'Clarinet',
    accordion:'Accordion',trumpet:'Trumpet',sax:'Saxophone',tuba:'Tuba'}
  const choices=Object.entries(names).filter(([name])=>name in voiceSamples)
  if(!choices.length)choices.push(['','Select a sample'])
  if(!voiceSettings.has(layer))voiceSettings.set(layer,{name:choices[0][0],pitch:1,volume:60,loop:false,take:[]})
  const settings=voiceSettings.get(layer)
  const picker=el('input')
  picker.type='file'
  picker.accept='audio/ogg,audio/wav,.ogg,.wav'
  if(settings.file)choices.push(['local',settings.file.name])
  choices.push(['browse','Choose local file…'])
  const instruments=select(choices,settings.name,name=>{
    stop()
    if(name==='browse'){
      instruments.value=settings.name
      picker.click()
    }else settings.name=name
  })
  picker.onchange=()=>{
    if(!picker.files.length)return
    settings.file=picker.files[0]
    instruments.querySelector('[value="local"]')?.remove()
    instruments.add(new Option(settings.file.name,'local'),instruments.length-1)
    instruments.value=settings.name='local'
  }
  const pitches=select([['0.6','Very low ×0.6'],['0.8','Low ×0.8'],['1','Medium ×1'],['1.2','High ×1.2']],
    settings.pitch,v=>{stop();settings.pitch=Number(v)})
  const volume=el('input')
  volume.type='range'
  volume.value=settings.volume
  const level=el('span','',settings.volume+'%')
  volume.oninput=()=>{
    settings.volume=volume.valueAsNumber
    level.textContent=settings.volume+'%'
    if(run?.output)run.output.gain.setTargetAtTime(settings.volume/100,voiceContext.currentTime,.01)
  }
  const loop=el('input')
  loop.type='checkbox'
  loop.checked=settings.loop
  loop.onchange=()=>{settings.loop=loop.checked}
  const play=button('Play',()=>run?stop():start(),'primary small')
  const reroll=button('New take',()=>{settings.take=[];start()},'small')
  reroll.title='Play with fresh random choices'
  const time=el('span','voice-time','0.00 s')
  const message=div('help')
  message.setAttribute('role','status')
  const panel=div('voice-player',
    div('voice-options',field('Instrument',instruments),field('Character pitch',pitches),field('Preview volume',volume,level)),
    div('voice-transport',play,layer.response||layer.pitchVariation?reroll:null,el('label','',loop,'Loop'),time,
      button('Voice credits',showVoiceCredits,'small quiet')),message)
  let run
  function stop(){
    if(!run)return
    cancelAnimationFrame(run.frame)
    for(const source of run.sources)source.stop()
    run.output?.disconnect()
    run=activeVoice=null
    play.textContent='Play'
    time.textContent='0.00 s'
    chart?.seek(null)
  }
  async function start(){
    stopVoice()
    message.textContent=''
    if(!settings.name){
      message.textContent='Choose a local instrument sample first.'
      return
    }
    if(!ajv.getSchema('aura-effect.json#/definitions/'+definition)(layer)){
      message.textContent='Check the voice fields before playing.'
      return
    }
    const session=run=activeVoice={stop,sources:[]}
    play.textContent='Stop'
    time.textContent='Loading…'
    try{
      const ctx=voiceContext??=new AudioContext()
      await ctx.resume()
      const buffer=await voiceBuffer(ctx,settings.name==='local'?settings.file:settings.name)
      if(run!==session)return
      const notes=voiceNotes(layer,settings.pitch,buffer.duration,settings.take)
      const length=Math.max(...notes.map(n=>n.start+n.duration))
      const output=run.output=ctx.createGain()
      output.gain.value=settings.volume/100
      output.connect(ctx.destination)
      let begin
      function schedule(){
        begin=ctx.currentTime+.03
        run.sources=scheduleVoice(ctx,output,buffer,notes,!layer.response,begin)
      }
      function tick(){
        const elapsed=Math.max(0,ctx.currentTime-begin)
        if(elapsed>=length){
          if(!settings.loop)return stop()
          schedule()
        }
        const t=elapsed>=length?0:elapsed
        time.textContent=t.toFixed(2)+' / '+length.toFixed(2)+' s'
        chart?.seek(t*(layer.speed??1))
        run.frame=requestAnimationFrame(tick)
      }
      schedule()
      tick()
    }catch{
      if(run!==session)return
      stop()
      message.textContent='Cannot play this voice. Check audio permission and OGG Vorbis support in your browser.'
    }
  }
  return panel
}
