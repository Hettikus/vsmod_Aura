const $ = id => document.getElementById(id)
const {schema, modes, descriptions, examples, version} = catalog
const defs = schema.definitions
const ajv = new Ajv({strict:false, verbose:true, strictNumbers:true, allErrors:true, inlineRefs:false, ownProperties:true})
// Keep a stable root for layer validators when Ajv also compiles anonymous conditions.
const validate = ajv.compile({...schema,$id:'aura-effect.json'})
const ref = s => s?.$ref ? defs[s.$ref.split('/').pop()] : s
const own = (o,k) => Object.prototype.hasOwnProperty.call(o,k)
const clone = o => JSON.parse(JSON.stringify(o))
const json = o => JSON.stringify(o,null,2)
const human = key => String(key).replace(/^aura:/,'').replace(/([a-z])([A-Z])/g,(_,a,b)=>a+' '+b.toLowerCase())
  .replace(/[-_]/g,' ').replace(/^./,c=>c.toUpperCase()).replace('Icon uV','Icon UV').replace('Light hSV','Light HSV')
const opName = s => ref(s).properties.type.const
const builtins = defs.operation.oneOf.map(opName).filter(Boolean)
const itemTypes = ['aura:modifyItemStat','aura:silentArmor']
const isItem = t => itemTypes.includes(t)
const eventTypes = defs.reactionAction.oneOf.map(opName).filter(Boolean)
const iconPaths = {
 plus:'M12 5v14M5 12h14', x:'M6 6l12 12M6 18 18 6', down:'m6 9 6 6 6-6',
 upload:'M4 16v4h16v-4M12 16V3m-5 5 5-5 5 5', download:'M4 16v4h16v-4M12 3v12m-5-5 5 5 5-5',
 book:'M12 6Q8 3 2 5v14q6-2 10 1 4-3 10-1V5q-6-2-10 1v14',
 copy:'M9 9h12v12H9zM5 15H3V3h12v2', edit:'M16 4l4 4m-17 13 5-1L22 6l-4-4L4 16z',
 undo:'M9 5 4 10l5 5M4 10h10q6 0 6 6v3', redo:'m15 5 5 5-5 5m5-5H10q-6 0-6 6v3',
 braces:'M9 3H7q-2 0-2 3v3q0 3-3 3 3 0 3 3v3q0 3 2 3h2m6 0h2q2 0 2-3v-3q0-3 3-3-3 0-3-3V6q0-3-2-3h-2',
 clock:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 7v5l3 2',
 spark:'m10 3 2.4 6.6L19 12l-6.6 2.4L10 21l-2.4-6.6L1 12l6.6-2.4ZM19 2v6m-3-3h6m-3 12v4m-2-2h4',
 rules:'M4 6h5m5 0h6M4 17h10m5 0h1M9 6a2.5 2.5 0 1 0 5 0 2.5 2.5 0 1 0-5 0M14 17a2.5 2.5 0 1 0 5 0 2.5 2.5 0 1 0-5 0',
 bolt:'M14 2 4 14h7l-1 8 10-12h-7z',
 eye:'M2 12Q12-4 22 12 12 28 2 12ZM15 12a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
 image:'M3 3h18v18H3zM3 18l6-6 4 4 3-3 5 5M17 8a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
 layers:'m2 8 10-5 10 5-10 5ZM2 12l10 5 10-5M2 16l10 5 10-5',
 stats:'M4 20v-6m6 6V9m6 11V4m5 16V9',
 check:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0m-13 0 3 3 5-6',
 alert:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 7v6m0 3v.4',
 trash:'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7',
 up:'m5 11 7-7 7 7M12 4v16', arrow:'m5 13 7 7 7-7M12 20V4',
 heart:'M12 21 3 12C-2 4 8 1 12 7c4-6 14-3 9 5z',
 boot:'M5 3h10v10l6 3v5H3v-6L5 12zM3 18h18M5 7h6M5 10h6',
 block:'m12 2 10 5v10l-10 5-10-5V7ZM2 7l10 5 10-5M12 12v10',
 search:'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0m-2 5 6 6'
}
function el(tag,cls,...children){
  const n=document.createElement(tag)
  if(cls)n.className=cls
  n.append(...children.filter(c=>c!==null&&c!==undefined))
  return n
}
const div=(cls,...children)=>el('div',cls,...children)
const note=text=>el('p','',text)
function icon(name){
  const svg=document.createElementNS('http://www.w3.org/2000/svg','svg')
  for(const [k,v] of Object.entries({viewBox:'0 0 24 24',fill:'none',stroke:'currentColor',
      'stroke-linecap':'round','stroke-linejoin':'round','stroke-width':1.8,'aria-hidden':'true'}))svg.setAttribute(k,v)
  const p=document.createElementNS(svg.namespaceURI,'path')
  p.setAttribute('d',iconPaths[name])
  svg.append(p)
  return svg
}
function button(label,fn,cls='',symbol){
  const b=el('button',cls,symbol?icon(symbol):null,label)
  b.onclick=fn
  return b
}
function tool(name,label,fn,cls=''){
  const b=button('',fn,'quiet iconbtn '+cls,name)
  b.title=label
  b.setAttribute('aria-label',label)
  return b
}
function input(value,fn,placeholder='',type='text'){
  const n=el('input')
  n.type=type
  n.autocomplete='off'
  n.spellcheck=false
  if(type==='number')n.step='any'
  n.value=value
  n.placeholder=placeholder
  n.oninput=()=>fn(type==='number' && n.value!==''?n.valueAsNumber:n.value)
  return n
}
function select(values,value,fn,cls=''){
  const n=el('select',cls)
  for(const x of values){
    const [key,title]=Array.isArray(x)?x:[x,human(x)]
    n.add(new Option(title,key))
  }
  n.value=value
  n.onchange=()=>fn(n.value)
  return n
}
let serial=0
function field(title,control,extra=null,hint=''){
  const label=el('label','',title)
  const target=control.matches('input,textarea,select')?control:control.querySelector('input,textarea,select')
  if(target)label.htmlFor=target.id||= 'f'+(++serial)
  const item=div('field',div('field-label',label,extra),control)
  if(hint){
    const text=div('help',hint)
    text.id='hint'+(++serial)
    if(target)target.setAttribute('aria-describedby',text.id)
    item.append(text)
  }
  return item
}
const heading=(title,action,count)=>div('split',el('h2','',title,count===undefined?null:el('span','count',String(count))),action)
const section=(title,action,...children)=>div('section',heading(title,action),...children)
function modal(title,...body){
  $('modalTitle').textContent=title
  $('modalBody').replaceChildren(...body)
  $('dialog').showModal()
  $('dialog').scrollTop=0
}
function closeModal(){ $('dialog').close() }
let notice
function toast(message){
  clearTimeout(notice)
  $('toast').hidden=false
  $('toast').textContent=message
  notice=setTimeout(()=>$('toast').hidden=true,2600)
}
document.querySelectorAll('[data-icon]').forEach(n=>n.prepend(icon(n.dataset.icon)))
$('close').onclick=closeModal

const starter = {
  code:'example:windstride',tags:['buff','movement'],
  duration:{type:'time',value:60,unit:'seconds'},
  operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]
}
let effect=clone(starter), tab='Effect', artwork={grid:'',palette:''}
const past=[],future=[]
const snapshot=()=>JSON.stringify({effect,artwork})
let current=snapshot(),lastEdit=null
function commit(redraw=true){
  const next=snapshot()
  if(next!==current){
    const focus=redraw?null:document.activeElement
    if(!focus||focus!==lastEdit)past.push(current)
    if(past.length>80)past.shift()
    current=next
    future.length=0
    lastEdit=focus
  }
  if(redraw)render()
  else preview()
}
function restore(from,to){
  if(!from.length)return
  to.push(current)
  current=from.pop()
  ;({effect,artwork}=JSON.parse(current))
  lastEdit=null
  render()
}
function loadSpec(spec){
  effect=clone(spec)
  artwork={grid:'',palette:''}
  tab='Effect'
  closeModal()
  commit()
  window.scrollTo(0,0)
  $('preview').scrollTop=0
}
$('undo').onclick=()=>restore(past,future)
$('redo').onclick=()=>restore(future,past)
function modeOf(e){
  if(e.target==='block')return 'block'
  if(!e.duration||e.duration.type==='instant')return 'instant'
  const t=e.trigger?.type
  if(t==='interval')return 'interval'
  if(t==='onHitReceived')return 'hit'
  if(t && t!=='whileEnabled' && t!=='onApply')return 'event'
  if(e.wearerEffects||e.operations?.some(op=>isItem(op.type)))return 'item'
  return 'continuous'
}
const modeNames={instant:'Instant',interval:'Interval',hit:'On hit',event:'Event',item:'Item',continuous:'Continuous',block:'Block'}
const allowed={...modes,continuous:modes.continuous.filter(t=>!isItem(t)&&t!=='aura:deflect'),
  item:itemTypes,block:['aura:emitLight'],hit:['aura:deflect'],event:eventTypes}
function accepts(mode,type){
  return allowed[mode].includes(type)||(!type.startsWith('aura:')&&!['block','hit','item'].includes(mode))
}
function rulesFor(type,op,mode){
  if(mode==='block'&&type==='aura:emitLight')return defs.blockLight
  if(mode==='event'){
    const variants=defs.reactionAction.oneOf.map(ref).filter(s=>opName(s)===type)
    if(variants.length)return variants.find(s=>s.required.includes('valueFrom')===own(op,'valueFrom'))||variants[0]
  }
  return builtins.includes(type)?defs[type.slice(5)]:defs.providerOperation
}
// Ajv reports failures for every rejected oneOf alternative. Keep only
// diagnostics that belong to the branch displayed for this specific value.
function displayedSchema(root,path){
  let s=root.target==='block'?defs.blockEffect:defs.effectBody
  let value=root
  for(const key of path){
    if(value==null||!s)return null
    if(s===defs.effectBody.properties.operations&&value[key]?.type){
      s=rulesFor(value[key].type,value[key],modeOf(root))
    }else if(s===defs.reaction.properties.operations&&value[key]?.type){
      s=rulesFor(value[key].type,value[key],'event')
    }else {
      s=ref(Array.isArray(value)?(Array.isArray(s.items)?s.items[key]:s.items):
        (s.properties&&own(s.properties,key)?s.properties[key]:s.additionalProperties))
    }
    value=value[key]
    if(s===defs.blockEffect.properties.duration)s=defs.duration
    if(s===defs.trigger&&value?.type&&value.type!=='onApply'&&!variants(defs.trigger,'type').some(o=>o.v===value.type))s=defs.eventTrigger
    if(s?.oneOf&&!s.type)s=ref(unionBranch(s.oneOf,value))
  }
  return s
}
function fieldProblems(e,errors){
  const messages=[]
  for(const err of errors){
    if(['if','anyOf','oneOf','contains'].includes(err.keyword))continue
    const keys=err.instancePath.split('/').slice(1).map(k=>k.replaceAll('~1','/').replaceAll('~0','~'))
    const branch=displayedSchema(e,keys)
    if(branch!==err.parentSchema&&!(branch?.anyOf?.includes(err.parentSchema)&&err.keyword==='pattern'))continue
    const path=keys.join('.')||'Effect'
    let reason=err.message
    if(err.keyword==='pattern'&&err.params.pattern==='\\S')reason='must not be empty'
    if(err.keyword==='additionalProperties')reason='does not support “'+err.params.additionalProperty+'”'
    if(err.keyword==='enum')reason='must be one of '+err.params.allowedValues.join(', ')
    if(err.keyword==='not'&&err.parentSchema.not?.const===0)reason='must be nonzero'
    if(err.keyword==='dependencies')reason='requires '+err.params.missingProperty+' when using '+err.params.property
    messages.push(path+' '+reason+'.')
  }
  return messages
}
function explain(e){
  if(validate(e))return []
  const errors=validate.errors
  const issues=[]
  const mode=modeOf(e)
  if(!/^[\w.-]+:[\w.-]+$/.test(e.code||''))issues.push('Enter a qualified effect code such as example:windstride.')
  if(mode==='instant' && e.operations?.length!==1)issues.push('An instant effect needs exactly one operation.')
  if(!e.operations?.length&&!e.wearerEffects&&!e.reactions&&!e.presentation?.whileActive)
    issues.push('Add an operation or configure an active presentation, reaction or wearer effect.')
  if(mode==='instant'){
    if(e.trigger&&e.trigger.type!=='onApply')issues.push('Instant effects can only trigger on apply.')
    if(e.overflow||e.wearerEffects||e.reactions||e.presentation?.whileActive)issues.push('Choose a lasting duration to use overflow, wearer effects, reactions or active layers.')
    if(e.stacking&&Object.entries(e.stacking).some(([k,v])=>k!=='sameEffect'||v!==0))issues.push('Instant effects only support a sameEffect limit of 0.')
  }else if(e.trigger?.type==='onApply')issues.push('Choose an instant duration or change the trigger.')
  if(mode==='hit'&&e.operations?.length!==1)issues.push('On hit requires a single deflect operation.')
  if(e.activation&&!e.wearerEffects)issues.push('Activation requires a wearer effect.')
  if(e.overflow==='replaceWeakest'&&e.comparisonValue===undefined)issues.push('Replace weakest requires a comparison value.')
  if(!['event','hit'].includes(mode)&&!e.reactions&&(e.charges||e.presentation?.onTrigger))
    issues.push('Charges and on-trigger layers require a hit trigger, event or reaction.')
  if(mode==='item'&&e.overflow&&e.overflow!=='suppress')issues.push('Item operations only support suppress overflow.')
  for(const op of e.operations||[]){
    const name=human(op.type||'Operation')
    if(!op.type||!accepts(mode,op.type)){
      issues.push(name+' is unavailable in '+modeNames[mode].toLowerCase()+' mode. Change the operation, duration or trigger.')
      continue
    }
    const contract=rulesFor(op.type,op,mode)
    for(const k of contract.required||[])if(!own(op,k))issues.push(name+' requires '+k+'.')
    if(op.damageTypes&&['aura:modifyHealth','aura:modifyHealthPercent'].includes(op.type)&&(op.percent??op.value)>=0)
      issues.push(name+' requires a negative amount when damage types are specified.')
    if(contract.properties.valueByTier&&own(op,'value')===own(op,'valueByTier'))issues.push(name+' needs either a value or values by tier.')
  }
  if(Array.isArray(e.conditions))e.conditions.forEach((c,i)=>{
    if(!c||typeof c!=='object')return
    const branch=unionBranch(defs.condition.oneOf,c)
    if(branch.properties.min&&c.min==null&&c.max==null)issues.push('Condition '+(i+1)+' needs a minimum or maximum.')
  })
  if(!issues.length)issues.push(...fieldProblems(e,errors))
  if(!issues.length)issues.push('Check the combination of fields against the Aura schema.')
  return [...new Set(issues)].slice(0,4)
}

function preview(){
  const raw=json(effect), issues=explain(effect)
  const title=effect.code.split(':').pop().split(/[-_.]/).filter(Boolean).map(human).join(' ')
  $('title').textContent=title||'Untitled effect'
  const duration=effect.duration||{type:'instant'}
  const unit=human(duration.unit||'').toLowerCase()
  const label=duration.type==='time'?duration.value+' '+(duration.value===1?unit.replace(/s$/,''):unit):human(duration.type)
  const count=effect.operations?.length||0
  $('summary').replaceChildren(icon('clock'),label,el('span','dot','·'),icon('layers'),count+' operation'+(count===1?'':'s'))
  const lines=raw.split('\n').map(line=>{
    const row=el('span')
    let end=0
    for(const m of line.matchAll(/"(?:[^"\\]|\\.)*"|-?\d+(?:\.\d+)?(?:e[+-]?\d+)?|true|false|null/g)){
      const token=m[0]
      row.append(line.slice(end,m.index))
      end=m.index+token.length
      row.append(el('span',token[0]==='"'?(line[end]===':'?'key':'str'):/^[a-z]/.test(token)?'bool':'num',token))
    }
    row.append(line.slice(end))
    return row
  })
  $('preview').replaceChildren(...lines)
  $('status').className=issues.length?'error':''
  $('status').title='Draft-07 validation only. Server registrations, assets and gameplay rules still require Aura.'
  $('status').replaceChildren(div('status-line',div('row',icon(issues.length?'alert':'check'),
    issues.length?'Check effect':'Schema valid'),el('small','', 'Aura '+version)),
    ...issues.map(t=>div('issue',t)))
  $('export').disabled=!!issues.length
  $('export').title=issues.join(' ')
  $('undo').disabled=!past.length
  $('redo').disabled=!future.length
  drawFeather()
  if(artwork.grid&&artwork.palette)paint($('glyph'))
}

// A schema can require a field directly, conditionally, or as one of
// several alternatives. Resolve these rules for the current form values.
function requirements(s,obj){
  const fields=new Map()
  function requireKey(k,extra){
    const base=fields.get(k)||s.properties[k]
    // A conditional constant overrides the ordinary default and enum.
    if(extra&&own(extra,'const'))fields.set(k,extra)
    else fields.set(k,extra?{...base,...extra}:base)
  }
  for(const k of s.required||[])requireKey(k)
  for(const rule of [s,...(s.allOf||[])]){
    if(!rule.if)continue
    const branch=ajv.compile(rule.if)(obj)?rule.then:rule.else
    for(const k of branch?.required||[])requireKey(k,branch.properties?.[k])
  }
  for(const choices of [s.oneOf,s.anyOf]){
    if(!choices?.every(c=>c.required?.length===1))continue
    const keys=choices.map(c=>c.required[0])
    const selected=keys.filter(k=>own(obj,k))
    if(selected.length<=1)requireKey(selected[0]??keys[0])
  }
  if(s.minProperties&&Object.keys(obj).length<=s.minProperties){
    for(const k of Object.keys(obj))requireKey(k)
  }
  return fields
}

// Called only on creation and form edits. Opening an imported document or
// switching tabs must never materialize defaults in the exported effect.
function fillRequired(s,obj){
  let changed=false
  // A field added by one condition may activate another, e.g. speed >
  // zero requires normal velocity, which requires surface or face emission.
  for(let pass=0;pass<Object.keys(s.properties).length;pass++){
    let filled=false
    for(const [key,rule] of requirements(s,obj)){
      const forced=own(rule,'const')&&obj[key]!==rule.const
      const restricted=rule!==s.properties[key]&&rule.enum&&!rule.enum.includes(obj[key])
      if(!own(obj,key)||forced||restricted){
        obj[key]=defaultFor(rule,key)
        filled=true
      }
    }
    if(!filled)break
    changed=true
  }
  return changed
}
function newObject(s,values={}){
  fillRequired(s,values)
  return values
}
function defaultFor(s,key=''){
  s=ref(s)
  if(own(s,'const'))return s.const
  if(own(s,'default')&&(!s.enum||s.enum.includes(s.default)))return clone(s.default)
  if(s.enum)return s.enum[0]
  if(s.type==='object'){
    const obj={}
    if(s.properties)fillRequired(s,obj)
    if(key==='parameters'&&s.minProperties&&!s.properties)obj.param1=1
    if(s.minProperties&&!Object.keys(obj).length&&s.properties){
      const k=Object.keys(s.properties)[0]
      obj[k]=defaultFor(s.properties[k],k)
    }
    return obj
  }
  if(s.type==='array')return Array.from({length:s.minItems||0},(_,i)=>defaultFor(Array.isArray(s.items)?s.items[i]:s.items,key))
  if(s.type==='boolean')return true
  if(Array.isArray(s.type))return defaultFor({type:s.type[0]},key)
  if(s.oneOf||s.anyOf)return defaultFor((s.oneOf||s.anyOf)[0],key)
  if(s.type==='string'){
    if(key==='sound')return 'example:sounds/effect'
    if(key==='texture')return 'example:textures/effects/icon.png'
    if(key==='shader')return 'example:glow'
    if(key==='color')return '#FFCC88'
    if(key==='tags')return 'buff'
    return s.pattern?.includes(':')?'example:effect':'example'
  }
  return Math.max(s.minimum??0,1)
}
function numberInput(s,value,fn){
  const n=input(value,fn,'','number')
  if(s.minimum!=null)n.min=s.minimum
  if(s.maximum!=null)n.max=s.maximum
  if(s.type==='integer')n.step=1
  return n
}
function arrayInput(value,fn,s){
  const items=Array.isArray(s.items)?s.items[0]:s.items
  const numbers=['number','integer'].includes(items?.type)
  const n=input(value.join(', '),v=>{
    const parts=v.split(',').map(p=>p.trim()).filter(Boolean)
    fn(numbers?parts.map(p=>Number.isFinite(+p)?+p:p):items?.type==='boolean'?parts.map(p=>p==='true'?true:p==='false'?false:p):parts)
  },'Comma-separated values')
  if(!items?.enum)return n
  return div('row',n,select([['','Add…'],...items.enum.map(v=>[v,v])],'',v=>{
    if(v){n.value=n.value?n.value+', '+v:v;n.oninput();commit()}
  },'compact'))
}
function unionBranch(choices,value){
  const score=s=>{
    s=ref(s)
    if(s.enum)return s.enum.includes(value)?50:-1
    if(own(s,'const'))return s.const===value?50:-1
    if(Array.isArray(value))return s.type==='array'?
      (s.items?.type===typeof value[0]?10:1):-5
    if(s.type==='object'&&value&&typeof value==='object'){
      let result=0
      for(const [k,v] of Object.entries(value)){
        const prop=s.properties?.[k]
        if(!prop)result-=3
        else if(prop.const!==undefined)result+=prop.const===v?5:-20
        else if(prop.enum)result+=prop.enum.includes(v)?2:-20
        else result++
      }
      return result
    }
    return s.type===typeof value?2:0
  }
  return choices.reduce((best,s)=>score(s)>score(best)?s:best)
}
function control(s,owner,key,parent){
  s=ref(s)
  const value=owner[key]
  const set=(v,redraw=false)=>{
    owner[key]=v
    const added=parent&&fillRequired(parent,owner)
    commit(redraw||!!added)
  }
  if(key==='scaling'&&s.oneOf)return sourceControl(s,value,v=>set(v,true))
  if(s.anyOf?.[0].enum&&s.anyOf[1]?.type==='string'){
    const options=s.anyOf[0].enum
    const custom=!options.includes(value)
    const sel=select([...options.map(v=>[v,v]),['','Custom…']],custom?'':value,v=>set(v,true))
    if(!custom)return sel
    sel.setAttribute('aria-label','Stat type')
    return div('stack',sel,input(value,set,'Custom stat key'))
  }
  if(s.oneOf||s.anyOf||Array.isArray(s.type)){
    const choices=s.oneOf||s.anyOf||s.type.map(type=>({type}))
    const active=unionBranch(choices,value)
    if(choices.some(c=>ref(c).type==='object'))return control(active,owner,key,parent)
    const titles=choices.map((v,i)=>{
      const t=ref(v)
      const label=t.const|| (t.enum?'Built-in':t.type==='array'?(t.maxItems===2?
        (parent===defs.voiceNote?'Start → end':'Range'):human(t.items.type)+' list'):human(t.type))
      return [i,label]
    })
    return div('row',control(active,owner,key,parent),select(titles,choices.indexOf(active),index=>set(defaultFor(choices[index],key),true),'compact'))
  }
  if(s.enum)return select(s.enum.map(v=>[v,v]),value,v=>{
    if(owner.type==='aura:modifyStackLimit'&&key==='scope'){
      if(v==='sameType'){delete owner.effect;owner.tag||='buff'}
      else {delete owner.tag;owner.effect||='example:effect'}
    }
    if(owner.type==='aura:modifyEntityProperty'&&key==='property'){
      const flag=defs.modifyEntityProperty.if.properties.property.enum.includes(v)
      owner.operation=flag?'set':'add'
      if(flag)delete owner.scaling
      if(own(owner,'value'))owner.value=flag?true:1
      if(owner.valueByTier)for(const k of Object.keys(owner.valueByTier))owner.valueByTier[k]=flag?true:1
    }
    set(v,true)
  })
  if(own(s,'const'))return el('code','fixed',String(s.const))
  if(s.type==='boolean')return select([['true','True'],['false','False']],String(value),v=>set(v==='true',true))
  if(s.type==='number'||s.type==='integer')return numberInput(s,value,set)
  if(s.type==='array'){
    const item=ref(s.items)
    const conditions=item===defs.condition||item===defs.entityCondition
    if(item?.type==='object'||conditions){
      const list=div('stack')
      value.forEach((v,i)=>{
        const after=item===defs.entityCondition&&key==='conditions'?()=>delete owner[key]:null
        const child=conditions?conditionCard(value,i,after,item):div('card',arrayTools(value,i),objectFields(item,v))
        list.append(child)
      })
      list.append(button('Add entry',()=>{value.push(defaultFor(s.items));commit()},'small','plus'))
      return list
    }
    return arrayInput(value,set,s)
  }
  if(s.type==='object')return s.properties?objectFields(s,value):mapControl(s,value,key)
  const n=input(value,set)
  if(key!=='color')return n
  const color=input(String(value).slice(0,7),v=>{n.value=v+String(owner[key]).slice(7);set(n.value)},'','color')
  color.setAttribute('aria-label','Pick color')
  return div('row',color,n)
}
function mapControl(s,value,key){
  const list=div('stack')
  for(const [name,v] of Object.entries(value)){
    const entry=input(name,()=>{})
    entry.setAttribute('aria-label','Key')
    entry.onchange=()=>{
      const k=entry.value.trim()
      if(!k||own(value,k)){entry.value=name;return}
      delete value[name]
      Object.defineProperty(value,k,{value:v,enumerable:true,writable:true,configurable:true})
      commit()
    }
    const val=control(s.additionalProperties,value,name)
    val.setAttribute('aria-label',name+' value')
    const remove=Object.keys(value).length>(s.minProperties||0)?
      tool('trash','Remove '+name,()=>{delete value[name];commit()},'danger'):null
    list.append(div('row',entry,val,remove))
  }
  list.append(button('Add entry',()=>{
    let i=1
    const base=key==='valueByTier'?'':key==='stacking'?'tag':'param'
    while(own(value,base+i))i++
    value[base+i]=key==='stacking'?0:typeof Object.values(value)[0]==='boolean'?true:1
    commit()
  },'small','plus'))
  return list
}
function objectFields(s,obj,skip=[]){
  const grid=div('fields'), optional=[]
  const required=requirements(s,obj)
  const flag=obj.type==='aura:modifyEntityProperty'&&defs.modifyEntityProperty.if.properties.property.enum.includes(obj.property)
  for(const [key,rule] of Object.entries(s.properties)){
    if(rule===false||skip.includes(key))continue
    if(!own(obj,key)){
      if(key==='scaling'&&flag)continue
      if(obj.type==='aura:modifyStackLimit'&&key===(obj.scope==='sameType'?'effect':'tag'))continue
      optional.push(key)
      continue
    }
    const remove=required.has(key)?null:tool('x','Remove '+human(key),()=>{delete obj[key];commit()})
    const current=required.get(key)||rule
    const hint=key==='conditions'&&obj!==effect?rule.description:obj===effect?settingNotes[key]:''
    const item=field(human(key),control(current,obj,key,s),remove,hint)
    if(required.has(key)){
      item.classList.add('required')
      item.querySelector('label').title='Required'
    }
    if(typeof obj[key]==='object'||Array.isArray(rule.type))item.classList.add('full')
    if(rule.description)item.title=rule.description
    grid.append(item)
  }
  if(optional.length){
    const sel=select([['','+ Add field'],...optional],'',k=>{
      if(!k)return
      // A comparison or a tier table replaces its mutually exclusive sibling.
      const exclusive=s.oneOf?.flatMap(choice=>choice.required||[])
      const previous=obj.value??obj.valueByTier?.['1']??(flag?true:1)
      if(exclusive?.includes(k))for(const other of exclusive)delete obj[other]
      obj[k]=defaultFor(s.properties[k],k)
      if(k==='scaling')obj[k]={source:'durability',zeroEffectAt:0,fullEffectAt:1}
      if(k==='valueByTier')obj[k]={'1':previous}
      if(k==='value'&&s.properties.valueByTier)obj.value=previous
      if(k==='face'&&s.properties.distribution)obj.distribution='face'
      if(k==='fullEffectAt'&&obj.zeroEffectAt===1)obj[k]=0
      if(obj.type==='aura:emitLight'){
        if(k==='value'){obj.operation='add';delete obj.lightHSV}
        if(k==='lightHSV'){obj.operation='set';delete obj.value}
      }
      fillRequired(s,obj)
      commit()
    },'compact')
    sel.setAttribute('aria-label','Add field')
    grid.append(div('extras full',sel))
  }
  return grid
}
function arrayTools(list,i,after){
  const row=div('row tools')
  const move=delta=>{list.splice(i+delta,0,list.splice(i,1)[0]);commit()}
  if(i)row.append(tool('up','Move up',()=>move(-1)))
  if(i+1<list.length)row.append(tool('arrow','Move down',()=>move(1)))
  row.append(tool('copy','Duplicate',()=>{list.splice(i+1,0,clone(list[i]));commit()}),
    tool('trash','Remove',()=>{list.splice(i,1);if(!list.length)after?.();commit()},'danger'))
  return row
}
function searchList(title,rows,placeholder,extra){
  const items=div('choices')
  function filter(query){
    items.replaceChildren()
    const matches=rows.filter(r=>[r.title,r.detail,r.key,r.badge].join(' ').toLowerCase().includes(query.trim().toLowerCase()))
    for(const row of matches){
      const b=button('',row.select,'choice')
      const mark=icon(row.icon||'spark')
      mark.classList.add('op-badge')
      b.append(mark,div('',el('b','',row.title),el('small','',row.detail||'')))
      if(row.badge)b.append(el('span','count',row.badge))
      items.append(b)
    }
    if(!items.children.length)items.append(note('No matches. Try a different name or code.'))
    items.scrollTop=0
  }
  const search=input('',filter,placeholder,'search')
  search.setAttribute('aria-label',placeholder)
  search.onkeydown=ev=>{if(ev.key==='Enter')items.querySelector('button')?.click()}
  filter('')
  modal(title,search,extra,items)
  search.focus()
}
const seeds={
  modifyStat:{stat:'walkspeed',value:.1},modifyStackLimit:{scope:'sameEffect',effect:'example:effect',value:1},
  modifyEntityProperty:{property:'canClimb',operation:'set',value:true},modifyItemStat:{stat:'attackPower',value:1},
  modifyWatchedAttribute:{key:'health.currenthealth',operation:'add',value:1},
  nightVision:{strength:.6},emitLight:{lightHSV:[0,0,10]},healingMultiplier:{value:1.2},
  naturalRegenMultiplier:{value:1.2},groundSpeed:{value:1.2},fallGravity:{value:.5},
  damageResistance:{damageTypes:['Fire'],value:.25},effectResistance:{tags:['debuff'],magnitude:.25},
  applyEffect:{effect:{code:'example:child',duration:{type:'time',unit:'seconds',value:10},operations:[{type:'aura:waterBreathing'}]}}
}
function makeOp(type,mode){
  const s=rulesFor(type,{},mode)
  return newObject(s,{type,...clone(seeds[type.slice(5)]||{})})
}
function operationIcon(type){
  if(/Stat|Limit|Multiplier/.test(type))return 'stats'
  if(/Health|Regen|Healing/.test(type))return 'heart'
  if(/Speed|step|Climb|Gravity/.test(type))return 'boot'
  return 'bolt'
}
function chooseOperation(owner,index,isReaction=false){
  const mode=isReaction?'event':modeOf(owner)
  const change=index!==undefined
  const list=owner.operations||[]
  const single=['hit','instant'].includes(mode)
  const options=isReaction||mode==='event'?eventTypes:builtins
  const optMode=t=>['hit','item','continuous','instant','interval'].find(m=>accepts(m,t))
  function pick(type){
    const compatible=accepts(mode,type)
    const next=compatible?mode:optMode(type)
    const replace=!compatible||(!change&&single&&list.length)
    const apply=()=>{
      if(!compatible){
        if(next==='instant'){owner.duration={type:'instant'};delete owner.trigger}
        else {
          if(mode==='instant')owner.duration={type:'time',value:60,unit:'seconds'}
          if(next==='hit')owner.trigger={type:'onHitReceived'}
          else if(next==='interval')owner.trigger={type:'interval',value:3,unit:'seconds'}
          else delete owner.trigger
        }
      }
      const op=makeOp(type,next)
      if(replace)owner.operations=[op]
      else if(change)list[index]=op
      else (owner.operations??=[]).push(op)
      closeModal()
      commit()
    }
    if(replace){
      const message=compatible?'This effect allows one operation. Replace the current operation?':
        'Switch to '+modeNames[next].toLowerCase()+' mode and replace the operation list? Check any remaining settings after the switch.'
      modal(human(type),note(message),div('split',button('Back',()=>chooseOperation(owner,index,isReaction)),
        button('Replace operations',apply,'primary')))
    }else apply()
  }
  const rows=[...new Set(options)].filter(t=>mode!=='block'||accepts(mode,t)).map(t=>({
    title:human(t),key:t,detail:descriptions[t]||'Apply a nested effect to the selected target.',icon:operationIcon(t),
    badge:accepts(mode,t)?'':modeNames[optMode(t)],select:()=>pick(t)
  })).sort((a,b)=>Number(!!a.badge)-Number(!!b.badge)||a.title.localeCompare(b.title))
  searchList(change?'Change operation':'Add operation',rows,'Search operations by name, code or description',
    rows.some(r=>r.badge)?note('Compatible operations appear first. Labeled entries require switching modes.'):null)
}
function operations(owner,isReaction=false){
  const list=owner.operations||[]
  const mode=isReaction?'event':modeOf(owner)
  const add=button('Add operation',()=>chooseOperation(owner,undefined,isReaction),'small secondary','plus')
  const part=div('section',heading('Operations',add,list.length))
  if(!list.length)part.append(div('empty',note('Choose an operation to define what this effect does.')))
  list.forEach((op,i)=>{
    const s=rulesFor(op.type,op,mode)
    const title=button(human(op.type),()=>chooseOperation(owner,i,isReaction),'quiet op-name',operationIcon(op.type))
    title.append(icon('down'))
    title.title=op.type
    const card=div('card',div('op-head',title,arrayTools(list,i,()=>{if(!isReaction)delete owner.operations})))
    if(s===defs.providerOperation||op.effect){
      card.append(note(s===defs.providerOperation?'Provider-defined operation. Use Edit in the JSON preview to change its settings.':'Edit the nested effect in the JSON preview.'))
    }
    const grid=objectFields(s,op,['type','effect'])
    if(grid.children.length){
      if(op.stat==='arrowBreakageReduction'&&['aura:modifyStat','aura:modifyItemStat'].includes(op.type)){
        grid.append(div('help full','Use add. A value of 0.05 reduces arrow breakage by 5 percentage points. Shooter and arrow bonuses add together at launch.'))
      }else if(op.type==='aura:modifyStat'&&own(catalog.statHints,op.stat)){
        grid.append(div('help full',catalog.statHints[op.stat]))
      }
      card.append(grid)
    }
    else if(descriptions[op.type])card.append(note(descriptions[op.type]))
    if(['aura:modifyHealth','aura:modifyHealthPercent'].includes(op.type)&&!op.valueFrom){
      card.append(div('help','Positive amounts heal. Use a negative amount for damage. Only damage accepts a damage type.'))
    }
    if(mode==='event'&&op.type==='aura:modifyHealth'){
      card.append(button(op.valueFrom?'Use a fixed value':'Use an event value',()=>{
        if(op.valueFrom){delete op.valueFrom;op.value=1}
        else {delete op.value;op.valueFrom={source:'event.damage',multiplier:1}}
        commit()
      },'small'))
    }
    part.append(card)
  })
  return part
}

function tags(owner,key){
  const n=input('',()=>{},'Add tag…')
  const box=div('tags')
  box.onclick=()=>n.focus()
  function update(){
    box.replaceChildren()
    for(const [i,t] of (owner[key]||[]).entries()){
      const tag=button(t,()=>{
        owner[key].splice(i,1)
        if(!owner[key].length)delete owner[key]
        update();commit(false)
      },'tag')
      tag.append(icon('x'))
      tag.title='Remove '+t
      box.append(tag)
    }
    box.append(n)
  }
  function finish(){
    const tokens=n.value.split(/[\s,]+/).filter(Boolean)
    if(!tokens.length)return
    owner[key]=[...new Set([...(owner[key]||[]),...tokens])]
    n.value=''
    const focused=n===document.activeElement
    update()
    if(focused)n.focus()
    commit(false)
  }
  n.onblur=finish
  n.onkeydown=ev=>{
    if(['Enter',',',' '].includes(ev.key)){ev.preventDefault();finish()}
    if(ev.key==='Backspace'&&!n.value&&owner[key]?.length)box.querySelectorAll('button')[owner[key].length-1].click()
  }
  update()
  return box
}
function durationPanel(){
  const d=effect.duration||{type:'instant'}
  const kinds=[['time','Timed'],['permanent','Permanent']]
  if(effect.target!=='block')kinds.push(['instant','Instant'],['durability','Durability'])
  const kind=select(kinds,d.type,t=>{
    effect.duration=t==='time'?clone(starter.duration):t==='durability'?{type:t,fraction:.1}:{type:t}
    if((t==='instant'&&effect.trigger?.type==='whileEnabled')||(t!=='instant'&&effect.trigger?.type==='onApply'))delete effect.trigger
    commit()
  })
  const box=div('grid triple',field('Duration',kind))
  if(d.type==='time'){
    box.append(field('Amount',control(defs.period.properties.value,d,'value')),
      field('Unit',select(defs.period.properties.unit.enum,d.unit,v=>{d.unit=v;commit()})))
  }else if(d.type==='durability'){
    const k=own(d,'fraction')?'fraction':'value'
    box.append(field('Amount',control(defs.duration.oneOf[2].properties[k],d,k)),
      field('Unit',select([['fraction','Fraction'],['value','Points']],k,v=>{delete d[k];d[v]=v==='fraction'?.1:1;commit()})))
  }
  box.append(div('help full',durationHelp(d)))
  return box
}
function effectPanel(){
  const code=input(effect.code,v=>{effect.code=v.trim();commit(false)},'mymod:effect')
  code.className='mono'
  const basics=div('section',div('grid',
    field('Effect code',code,null,'Use modid:name. Aura groups copies by this code.'),
    field('Tags',tags(effect,'tags'),null,'Press Enter to add a tag for filtering. Set stack limits in Rules.')),durationPanel())
  if(effect.target==='block')basics.prepend(note('Block effect · Light and appearance for a placed block.'))
  if(effect.trigger)basics.append(div('split',note('Trigger · '+human(effect.trigger.type)),button('Edit trigger',()=>switchTab('Reactions'),'small quiet add','bolt')))
  return [basics,operations(effect)]
}
function variants(s,property){
  const rows=[]
  for(const entry of s.oneOf.map(ref)){
    const prop=entry.properties?.[property]
    if(!prop)continue
    for(const v of prop.enum||[prop.const||prop.anyOf?.[0]?.const]){
      if(v!==undefined)rows.push({v,entry})
    }
  }
  return rows
}
function sourceControl(s,value,change){
  const values=variants(s,'source').map(({v})=>v)
  const choices=[...new Set(values)]
  const branch=unionBranch(s.oneOf,value)
  return div('stack',field('Source',select(choices,value.source,v=>{
    const next={source:v}
    const shape=variants(s,'source').find(row=>row.v===v).entry
    if(shape.required.includes('key'))next.key=defaultFor(shape.properties.key,'key')
    for(const k of ['zeroEffectAt','fullEffectAt','exponent'])if(own(value,k))next[k]=value[k]
    change(next)
  }),null,sourceNotes[value.source]),objectFields(branch,value,['source']))
}
function makeConditionOptions(schema,initial){
  const options=variants(schema,'source').map(({v,entry})=>{
    const compare=own(entry.properties,'equals')
    return {title:human(v)+(compare?' · Compare':''),entry,make:()=>{
      return newObject(entry,compare?{source:v,equals:true}:{source:v})
    }}
  })
  for(const key of ['any','all']){
    options.push({title:key==='any'?'Any of':'All of',entry:schema.oneOf.find(s=>s.properties[key]),
      make:()=>({[key]:[clone(initial)]})})
  }
  return options
}
const conditionOptions=makeConditionOptions(defs.condition,{source:'movement',key:'sneaking',value:true})
const entityConditionOptions=makeConditionOptions(defs.entityCondition,{source:'healthPercent',max:50})
function conditionCard(list,i,after,schema=defs.condition){
  const obj=list[i]
  const options=schema===defs.entityCondition?entityConditionOptions:conditionOptions
  const shape=unionBranch(schema.oneOf,obj)
  const idx=options.findIndex(o=>o.entry===shape&&(!obj.source||o.make().source===obj.source))
  const sel=select(options.map((o,i)=>[i,o.title]),idx,n=>{list[i]=options[n].make();commit()})
  sel.setAttribute('aria-label','Condition')
  const hint=div('help',conditionHelp(obj))
  hint.id='hint'+(++serial)
  sel.setAttribute('aria-describedby',hint.id)
  return div('card',div('op-head',sel,arrayTools(list,i,after)),hint,objectFields(shape,obj,['source']))
}
function toggleSection(title,key,initial,body){
  const active=own(effect,key)
  const action=button(active?'Remove':'Add',()=>{
    if(active)delete effect[key]
    else {
      effect[key]=clone(initial)
      if(key==='iconUV'&&!effect.icon)effect.icon='example:textures/effects/icon.png'
    }
    commit()
  },'small '+(active?'quiet danger':'secondary'),active?'trash':'plus')
  return section(title,action,active?body(effect[key]):null)
}
function rulesPanel(){
  const parts=[]
  const block=effect.target==='block'
  if(!block){
    const add=button('Add condition',()=>{
      ;(effect.conditions??=[]).push({source:'movement',key:'sneaking',value:true});commit()
    },'small secondary','plus')
    const conditions=section('Conditions',add,note('All conditions must match. Use “Any of” to group alternatives.'))
    effect.conditions?.forEach((_,i)=>conditions.append(conditionCard(effect.conditions,i,()=>delete effect.conditions)))
    parts.push(conditions)
  }
  const props=defs.effectBody.properties
  const stacking=toggleSection('Stack limits','stacking',{sameEffect:0},o=>mapControl(props.stacking,o,'stacking'))
  stacking.children[0].after(div('help','Limits start at one. Set sameEffect to 1 for two copies of this code, or add a shared category to limit different codes together.'))
  const choices=block?['suppress']:props.overflow.enum
  const overflow=select([['','Default'],...choices],effect.overflow||'',v=>{
    if(v)effect.overflow=v
    else delete effect.overflow
    if(v==='replaceWeakest')effect.comparisonValue??=1
    commit()
  })
  stacking.append(field('Overflow',overflow,null,overflowHelp(effect)))
  if(!block){
    const keys=['comparisonValue','dispellable','persistThroughDeath','excludedTargetTags','excludedHostTags']
    const required=effect.overflow==='replaceWeakest'?['comparisonValue']:[]
    const settings=objectFields({properties:Object.fromEntries(keys.map(k=>[k,props[k]])),required},effect)
    parts.push(stacking,section('Effect settings',null,div('help','Choose how cleansing, death and tag exclusions affect this status.'),settings))
    const wearer=toggleSection('Wearer effects','wearerEffects',[{code:'example:wearer',duration:{type:'permanent'},operations:[{type:'aura:waterBreathing'}]}],
      list=>div('stack',note('Wearer effects require a lasting item host. Use Edit in the JSON preview for nested settings.'),
        ...list.map((o,i)=>div('card',div('split',el('code','',o.code),arrayTools(list,i,()=>delete effect.wearerEffects))),
        )))
    if(!effect.wearerEffects)wearer.append(div('help','Grant an effect to the player while an item is worn, held or carried.'))
    if(effect.wearerEffects||effect.activation){
      const activations=variants(defs.activation,'location')
      const activation=select([['','Default'],...activations.map(a=>a.v)],effect.activation?.location||'',v=>{
        if(v)effect.activation={location:v}
        else delete effect.activation
        commit()
      })
      wearer.append(field('Activation',activation,null,activationNotes[effect.activation?.location||'equipped']))
      if(effect.activation?.location==='held')wearer.append(objectFields(activations.find(a=>a.v==='held').entry,effect.activation,['location']))
    }
    parts.push(wearer)
  }else parts.push(stacking,section('Exclusions',null,div('grid',field('Target tags',tags(effect,'excludedTargetTags'),null,settingNotes.excludedTargetTags),
    field('Host tags',tags(effect,'excludedHostTags'),null,settingNotes.excludedHostTags))))
  return parts
}
function triggerFields(owner,isReaction){
  const entries=isReaction?variants(defs.eventTrigger,'type'):
    [...variants(defs.trigger,'type'),...variants(defs.eventTrigger,'type').filter(o=>o.v!=='onApply')]
  const t=owner.trigger
  const choices=entries.map(o=>o.v)
  const selected=t?.type||''
  if(selected&&!choices.includes(selected))choices.push(selected)
  if(!isReaction)choices.unshift(['','Automatic'])
  const sel=select(choices,selected,key=>{
    if(!key)delete owner.trigger
    else{
      const shape=entries.find(o=>o.v===key).entry
      owner.trigger=newObject(shape,{type:key})
      if(key==='interval')owner.trigger={type:key,value:3,unit:'seconds'}
    }
    commit()
  })
  const hint=t?(triggerNotes[selected]||'A provider mod supplies this event. Check its trigger and target rules.'):
    'Automatic runs once for instant effects and continuously for lasting effects.'
  const box=div('stack',field('Trigger',sel,null,hint))
  if(t){
    const entry=entries.find(o=>o.v===selected)?.entry||entries.find(o=>o.v==='onHealReceived').entry
    const fields=objectFields(entry,t,['type'])
    if(fields.children.length)box.append(fields)
  }
  return box
}
function reactionsPanel(){
  if(effect.target==='block')return [note('Placed blocks use whileEnabled and do not support event reactions.')]
  const main=section('Operation trigger',null,triggerFields(effect,false))
  const charges=toggleSection('Charges','charges',1,()=>field('Available uses',control(defs.effectBody.properties.charges,effect,'charges')))
  charges.children[0].after(div('help','Reactions share the same charges. Each eligible attempt spends one, even if the roll fails.'))
  const list=section('Reactions',button('Add reaction',()=>{
    ;(effect.reactions??=[]).push({trigger:{type:'onDamageReceived'},operations:[{type:'aura:modifyHealth',value:1}]})
    commit()
  },'small secondary','plus'),note('Run additional actions when an event occurs during a lasting effect.'))
  effect.reactions?.forEach((r,i)=>{
    list.append(div('card',div('split',el('h3','','Reaction '+(i+1)),arrayTools(effect.reactions,i,()=>delete effect.reactions)),
      triggerFields(r,true),operations(r,true)))
  })
  return [main,charges,list]
}
function layerOptions(group){
  const layers=effect.target==='block'?defs.blockEffect.properties.presentation.properties.whileActive:ref(defs.presentation.properties[group])
  return layers.items.oneOf.flatMap(s=>{
    const id=s.$ref.split('/').pop()
    const entry=ref(s)
    const type=entry.properties.type
    const custom=!!type.pattern
    return (type.enum||[type.const??'example:signal']).map(t=>({
      title:custom?'Custom provider layer':type.enum?human(t):human(id.replace(/^(active|cast)/,'')),entry,id,type:t,custom,
      make:()=>{
        const obj={type:t}
        const props=entry.properties
        if(props.mode?.const)obj.mode=props.mode.const
        if(t==='aura:voice'){
          if(props.notes)obj.notes=[{duration:.15,pitch:[.8,1.2],volume:[.3,.8]},
            {duration:.65,pitch:[1.2,.65],volume:[.8,.1]}]
          if(props.interval)obj.interval=10
        }
        if(t.endsWith('Appearance'))obj.glow=120
        if(t==='aura:particles'){
          obj.color=props.shape.const==='twinStreams'?'#35DDAC32':'#FFCA79'
          if(props.shape.enum)obj.shape=props.shape.default
        }
        // Some layers only require their type. Start with visible controls
        // using Aura's defaults, leaving the other settings optional.
        if(id.endsWith('Screen')){
          obj.color=t==='aura:frost'?'#C6E9FF':'#FFFFFF'
          obj.opacity=props.opacity.default
        }
        if(t==='aura:highlightEntities'){
          obj.color=props.color.default
          obj.maxRange=props.maxRange.default
        }
        return newObject(entry,obj)
      }
    }))
  })
}
function visualsPanel(){
  const groups=effect.target==='block'?['whileActive']:Object.keys(defs.presentation.properties)
  return groups.map(key=>{
    const list=effect.presentation?.[key]||[]
    const opts=layerOptions(key)
    const action=button('Add layer',()=>searchList(human(key),opts.map(o=>({title:o.title,key:o.type,detail:layerHelp(o.id,o.type,key),
      select:()=>{
        effect.presentation??={}
        ;(effect.presentation[key]??=[]).push(o.make())
        closeModal();commit()
      }})),'Search layers by name, code or description'),'small secondary','plus')
    action.disabled=list.length>=8
    const part=section(human(key),action,div('help',groupNotes[key]))
    list.forEach((layer,i)=>{
      const matching=opts.filter(o=>o.custom?!layer.type.startsWith('aura:'):o.type===layer.type)
      const best=unionBranch((matching.length?matching:opts).map(o=>o.entry),layer)
      const option=matching.find(o=>o.entry===best)
      const title=option?.title||human(layer.type)
      const hint=option&&layerHelp(option.id,layer.type,key,layer)
      const chart=layer.type==='aura:voice'&&layer.notes?voiceTimeline(layer):null
      const player=layer.type==='aura:voice'&&option?voicePlayer(layer,option.id,chart):null
      const fields=objectFields(best,layer)
      const card=div('card',div('op-head',el('h3','',title),arrayTools(list,i,()=>{
        delete effect.presentation[key]
        if(!Object.keys(effect.presentation).length)delete effect.presentation
      })),hint?div('help',hint):null,player,chart,fields)
      if(player)fields.addEventListener('input',()=>{stopVoice();chart?.redraw()})
      part.append(card)
    })
    return part
  })
}

function paint(canvas){
  const grid=artwork.grid.trim().split(/\r?\n/).map(line=>line.trim())
  if(!grid[0]||!artwork.palette.trim())return 'Enter a grid and palette to preview the PNG.'
  if(grid.length>256||grid[0].length>256)return 'Use at most 256 × 256 pixels.'
  if(grid.some(row=>row.length!==grid[0].length))return 'All rows must have the same width.'
  const palette=new Map()
  for(const line of artwork.palette.trim().split(/\r?\n/)){
    if(!line.trim())continue
    const m=line.trim().match(/^([^.\s])\s*=\s*(#[\da-f]{6}(?:[\da-f]{2})?)$/i)
    if(!m)return 'Use one color per line, such as 1 = #FFCC88.'
    if(palette.has(m[1]))return 'Duplicate color for '+m[1]+'.'
    palette.set(m[1],m[2])
  }
  for(const row of grid)for(const ch of row)if(ch!=='.'&&!palette.has(ch))return 'Missing color for '+ch+'.'
  canvas.width=grid[0].length
  canvas.height=grid.length
  const ctx=canvas.getContext('2d')
  grid.forEach((row,y)=>[...row].forEach((ch,x)=>{
    if(ch!=='.'){ctx.fillStyle=palette.get(ch);ctx.fillRect(x,y,1,1)}
  }))
  return ''
}
function iconPanel(){
  if(effect.target==='block')return [note('The block effect schema has no HUD icon field. Add a block appearance under Visuals.')]
  const path=input(effect.icon||'',v=>{
    if(v.trim())effect.icon=v.trim()
    else delete effect.icon
    commit(false)
  },'example:textures/effects/windstride.png')
  path.className='mono'
  const asset=section('HUD icon',null,field('Icon path',path),note('Use an existing asset path, or leave this empty for Aura’s fallback icon. The banner feather is a placeholder.'))
  const crop=toggleSection('Sprite sheet crop','iconUV',[0,0,16,16],()=>field('Left, top, right, bottom (pixels)',control(defs.effectBody.properties.iconUV,effect,'iconUV')))
  const canvas=el('canvas')
  canvas.id='pixels'
  const status=note('')
  const download=button('Download PNG',()=>{
    canvas.toBlob(blob=>saveFile(blob,(effect.icon?.split('/').pop()||fileName()).replace(/\.png$/i,'')+'.png'))
  },'small','download')
  function refresh(){
    canvas.width=1
    const msg=paint(canvas)
    download.disabled=!!msg
    status.textContent=msg||canvas.width+' × '+canvas.height+' pixels'
  }
  function textBox(k,example){
    const t=el('textarea')
    t.wrap='off'
    t.spellcheck=false
    t.placeholder=example
    t.value=artwork[k]
    t.oninput=()=>{artwork[k]=t.value;refresh();commit(false)}
    return t
  }
  const grid='...1....\n...1....\n..121...\n1123211.\n..121...\n...1....\n...1....\n........'
  const colors='1 = #C98736\n2 = #FFD36C\n3 = #FFFCE0'
  const controls=div('grid',field('Icon schema',textBox('grid',grid)),field('Colors',textBox('palette',colors)))
  controls.id='iconFields'
  const generate=section('Generate a PNG',button('Use sample',()=>{artwork={grid,palette:colors};commit()},'small'),
    note('Each character is one pixel. A dot leaves the pixel transparent. Download the PNG separately and put its asset path above.'),
    controls,div('row',canvas,div('stack',status,download)))
  refresh()
  return [asset,crop,generate]
}
const panels={Effect:['spark',effectPanel],Rules:['rules',rulesPanel],Reactions:['bolt',reactionsPanel],Visuals:['eye',visualsPanel],Icon:['image',iconPanel]}
function switchTab(name){tab=name;render()}
function render(){
  stopVoice()
  $('tabs').replaceChildren()
  for(const [name,[symbol]] of Object.entries(panels)){
    const b=button(name,()=>switchTab(name),'',symbol)
    if(tab===name)b.setAttribute('aria-current','page')
    $('tabs').append(b)
  }
  $('form').replaceChildren(...panels[tab][1]())
  preview()
}
$('art').onclick=()=>switchTab('Icon')
$('new').onclick=()=>{
  const presets=[
    ['Timed','Last for a set amount of time.','clock',{duration:clone(starter.duration)}],
    ['Permanent','Remain active until removed.','spark',{duration:{type:'permanent'}}],
    ['Instant','Apply a single operation once.','bolt',{operations:[{type:'aura:modifyHealth',value:1}]}],
    ['Interval','Repeat at a regular interval.','heart',examples.bleeding],
    ['On hit','Deflect incoming attacks.','rules',{duration:clone(starter.duration),trigger:{type:'onHitReceived'},operations:[{type:'aura:deflect'}]}],
    ['Event','Run actions in response to an event.','bolt',examples.vampirism],
    ['Item','Change the attributes of an item.','boot',{duration:{type:'permanent'},operations:[makeOp('aura:modifyItemStat','item')]}],
    ['Block','Add light to a placed block.','block',{target:'block',duration:{type:'permanent'},operations:[makeOp('aura:emitLight','block')]}]
  ]
  modal('New effect',note('Choose a starting point. Undo returns to the previous effect.'),div('choices',...presets.map(([title,detail,symbol,spec])=>{
    const preset={operations:starter.operations,...spec,code:'mymod:new-effect'}
    const b=button('',()=>loadSpec(preset),'choice',symbol)
    b.append(div('',el('b','',title),el('small','',detail)))
    return b
  })))
}
$('examples').onclick=()=>searchList('Example effects',Object.entries(examples).map(([name,spec])=>({
  title:human(name),detail:spec.code+' · '+(spec.operations?.map(op=>human(op.type)).join(', ')|| (spec.wearerEffects?'Wearer effects':'Presentation')),
  key:json(spec),badge:modeNames[modeOf(spec)],select:()=>loadSpec(spec)
})),'Search examples by code, operation or setting',note('Open an editable copy. Undo restores the previous effect.'))
function fileName(){
  return (effect.code.split(':').pop()||'effect').replace(/[^a-zA-Z0-9._-]/g,'-')
}
function saveFile(blob,name){
  const a=el('a')
  a.href=URL.createObjectURL(blob)
  a.download=name
  a.click()
  setTimeout(()=>URL.revokeObjectURL(a.href),30000)
}
$('export').onclick=()=>{
  if(validate(effect))saveFile(new Blob([json(effect)+'\n'],{type:'application/json'}),fileName()+'.json')
}
$('copy').onclick=async()=>{
  const raw=json(effect)
  try {await navigator.clipboard.writeText(raw)}
  catch {
    const t=el('textarea')
    t.value=raw
    document.body.append(t)
    t.select()
    const copied=document.execCommand('copy')
    t.remove()
    if(!copied){rawDialog(true);$('raw').select();return}
  }
  toast('JSON copied')
}
// JSON.parse keeps only the last duplicate property. Check keys before
// allowing an imported effect to replace the current document.
function parseDocument(text){
  const obj=JSON.parse(text,(_,v)=>{
    if(typeof v==='number'&&!Number.isFinite(v))throw Error('Use finite numbers.')
    return v
  })
  const stack=[]
  for(const [match] of text.matchAll(/"(?:[^"\\]|\\.)*"\s*:?|[{}]/g)){
    if(match==='{')stack.push(new Set())
    else if(match==='}')stack.pop()
    else if(match.endsWith(':')){
      const key=JSON.parse(match.slice(0,-1))
      const names=stack.at(-1)
      if(names.has(key))throw Error('Duplicate field “'+key+'”.')
      names.add(key)
    }
  }
  if(!obj||typeof obj!=='object'||Array.isArray(obj))throw Error('Use one standalone Aura effect object.')
  return obj
}
function rawDialog(edit){
  const t=el('textarea')
  t.id='raw'
  t.spellcheck=false
  t.setAttribute('aria-label','Effect JSON')
  t.placeholder='Paste one Aura effect here…'
  if(edit)t.value=json(effect)
  const status=div('error')
  status.setAttribute('role','alert')
  const file=el('input')
  file.type='file'
  file.accept='.json,application/json'
  file.onchange=async()=>{
    if(!file.files[0])return
    try {t.value=await file.files[0].text();status.textContent=''}
    catch(err){status.textContent=err.message}
  }
  const apply=button(edit?'Apply changes':'Import effect',()=>{
    try {
      const obj=parseDocument(t.value)
      if(!validate(obj)){
        status.textContent='This effect does not match the Aura schema.'
        if(!own(obj,'operations')||Array.isArray(obj.operations)&&obj.operations.every(o=>typeof o?.type==='string')){
          status.append(...explain(obj).map(s=>div('issue',s)))
        }
        return
      }
      if(edit){effect=obj;closeModal();commit()}
      else loadSpec(obj)
    }catch(err){status.textContent=err.message}
  },'primary')
  modal(edit?'Edit JSON':'Import JSON',edit?null:file,t,status,div('split',button('Format',()=>{
    try {t.value=json(parseDocument(t.value));status.textContent=''} catch(err){status.textContent=err.message}
  }),apply))
  t.focus()
}
$('edit').onclick=()=>rawDialog(true)
$('import').onclick=()=>rawDialog(false)
render()
