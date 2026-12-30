// Display text only. Keep the keys aligned with Aura's schema and the units
// in EffectTypes.md, DEVELOPERS.md, Reactions.md and VisualsandSound.md.
function durationHelp(d){
  switch(d.type){
    case 'time': return d.unit.startsWith('game')
      ? 'Aura converts game calendar units to elapsed time at the current game speed when the effect starts.'
      : 'The timer uses elapsed time. Choose a game unit to measure the duration by the world calendar.'
    case 'permanent': return 'The effect has no time limit. It ends when removed or when its source stops granting it.'
    case 'instant': return 'Run one operation once. Use a timed effect with an interval trigger for repeated pulses.'
    case 'durability': return 'Actual wear spends the budget. Repairs do not restore it. '+(own(d,'fraction')
      ? 'A fraction of 0.1 gives 100 points on an item with 1,000 maximum durability.'
      : 'Enter a whole number of durability points, such as 100.')
  }
}

const sourceNotes={
  durability:'Remaining item durability or clothing condition. A value of 0.5 means half remains.',
  altitude:'Relative height runs from −1 at the world bottom through 0 at sea level to 1 at the top.',
  generation:'Breeding generation of the host creature. A missing generation counts as 0.',
  healthPercent:'Current health as a percentage of maximum HP. Set Max to 50 for half health or less.',
  saturationPercent:'Current satiety as a percentage of maximum. Set Min to 75 to require at least 75% satiety.',
  temporalStability:'Stability runs from 0 to 1. Set Max to 0.25 for 25% stability or less.',
  bodyTemperature:'Body temperature in °C. Use Temperature to check the surrounding climate.',
  light:'The brighter of block light and time-adjusted daylight at the recipient.',
  sunlight:'Sky exposure independent of time. A sealed room has 0 sunlight.',
  daylight:'Sky light adjusted for the time of day. Artificial light does not count.',
  blockLight:'Light from sources such as torches, excluding daylight.',
  maxLight:'The higher of block light and raw sky light, independent of time.',
  temperature:'Local climate temperature in °C at the recipient.',
  hourOfDay:'World calendar hour. Fractional hours work too, so 6.5 means 06:30.',
  month:'The current month number in the world calendar.',
  dayOfYear:'The current day number within the world year.',
  stackAttribute:'Read an attribute on the individual item stack, such as a crafting mark.',
  collectibleAttribute:'Read an attribute from the shared item or block definition, such as its material.',
  entityAttribute:'Read a recipient attribute by its path. Separate nested keys with dots.',
  watchedAttribute:'Read a synchronized attribute on the entity being checked by path, such as health.currenthealth.',
  effectCount:'Count other active instances with this exact effect code, such as example:exhausted.',
  effectTagCount:'Count other active instances with this descriptive tag, such as debuff. Each copy counts.',
  stat:'Read the combined value of an entity stat. Enter the exact stat key, such as walkspeed.',
  external:'Read a numeric property supplied by another behavior. Use its case-sensitive key, such as thirst:CurrentHydration.',
  underwater:'Check whether the recipient’s eyes are submerged. Use Liquids to limit which liquids count.',
  movement:'Choose a movement state. For example, Sneaking with True requires the recipient to crouch.',
  trait:'Enter a class or extra trait code. Set Value to False to require its absence.',
  characterClass:'Match the player’s class code. Set Value to False to exclude that class.'
}
function conditionHelp(c){
  if(c.any)return 'At least one condition in this group must match.'
  if(c.all)return 'Every condition in this group must match.'
  const notes=[sourceNotes[c.source]]
  if(own(c,'min')||own(c,'max'))notes.push('Min and Max include the boundary values.')
  if(c.relativeTo)notes.push('Aura divides the reading by the value at Relative to.')
  if(own(c,'exists'))notes.push('Exists tests whether the key is present, even when its value is false.')
  if(own(c,'equals'))notes.push('Equals compares a single value. Match its type as well as its contents.')
  if(c.oneOf)notes.push('The stored value must match one of the listed values.')
  if(own(c,'contains'))notes.push('The stored array must contain this value.')
  if(c.containsAny)notes.push('The stored array must contain at least one listed value.')
  if(c.containsAll)notes.push('The stored array must contain every listed value.')
  if(c.negate)notes.push('Negate reverses this check.')
  return notes.join(' ')
}

const overflowNotes={
  refresh:'When full, refresh the shortest timer for the same code or replace the oldest conflicting category member.',
  reject:'Refuse the incoming effect when a limit is full. Existing effects stay in place.',
  replaceOldest:'Make room by replacing the effect applied first.',
  replaceNewest:'Make room by replacing the effect applied most recently.',
  replaceShortest:'Replace the effect with the least time remaining.',
  replaceWeakest:'Replace the lowest-rated existing effect. Set Comparison value on every competing effect.',
  suppress:'Keep excess effects inactive until a slot opens. Timed effects still count down while waiting.'
}
function overflowHelp(e){
  if(e.overflow)return overflowNotes[e.overflow]
  const mode=modeOf(e)
  if(mode==='instant')return 'Leave Overflow at Default. Instant effects do not occupy a lasting slot.'
  if(mode==='item')return 'New item modifiers take priority. Choose Suppress to retain displaced temporary modifiers until they expire.'
  if(mode==='block')return 'Use Suppress to let excess block effects wait for a free slot.'
  return overflowNotes.refresh
}
const settingNotes={
  comparisonValue:'Numeric rating for Replace weakest. Lower values are replaced first.',
  dispellable:'Allow cleansing to remove or weaken this effect.',
  persistThroughDeath:'Keep the effect across player death. A timed effect resumes its countdown on respawn.',
  excludedTargetTags:'Skip recipients with a matching tag.',
  excludedHostTags:'Exclude items or blocks carrying a matching host tag.'
}
const activationNotes={
  equipped:'Grant the child effects while the item is worn as clothing or armor.',
  held:'Grant the effects while held. Choose a hand and optionally check the other hand’s contents.',
  hotbar:'Include unselected hotbar slots and the offhand.',
  backpack:'Count backpack contents, excluding the bags themselves.',
  inventory:'Include worn gear, hotbar, offhand, backpack contents and equipped bags.'
}

const triggerNotes={
  onApply:'Run once when first applied. Refreshing the timer does not replay this action.',
  whileEnabled:'Keep the operations active while the effect is enabled and its conditions pass.',
  interval:'Repeat the operations at this interval. Duration on the Effect tab controls how long the pulses continue.',
  onHitReceived:'Intercept an incoming hit after armor and before HP loss. Use one Deflect operation.',
  onAttack:'Respond to an attack that reaches the target, including blocked contact.',
  onBlock:'Respond when a shield reduces some or all of an incoming hit.',
  onDeflect:'Respond when Aura successfully deflects a hit.',
  onDamageReceived:'Run after the recipient loses HP to damage.',
  onDamageDealt:'Run after the recipient causes a victim to lose HP.',
  onHealReceived:'Respond to restored HP. Overhealing and passive regeneration do not qualify.',
  onDeath:'Run when the recipient dies, before Aura clears player effects.',
  onKill:'Run when the game credits the recipient with a kill.',
  onConditionMet:'Run when the combined conditions change from failing to passing.',
  onConditionLost:'Run when the combined conditions change from passing to failing.',
  onSuppress:'Run when an active effect loses its slot to stacking or immunity.',
  onResume:'Run when a suppressed effect regains its slot.',
  onExpire:'Run when the duration reaches zero.',
  onCleanse:'Run when cleansing removes this effect.',
  onDeplete:'Run when the last charge is spent, even if the roll fails.',
  onRemove:'Choose which removal reasons should fire this reaction.'
}

const groupNotes={
  onCast:'Play once when the effect is applied.',
  onTrigger:'Play on a successful deflection or event reaction. Choose the trigger under Reactions.',
  whileActive:'Show or play these layers while a lasting effect is active.'
}
const screenNotes={
  'aura:tint':'Apply a uniform color across the screen.',
  'aura:screenFlash':'Flash a color across the screen. The default fade-in is zero.',
  'aura:vignette':'Tint the screen edges while keeping the center clear.',
  'aura:frost':'Draw icy edges without changing body temperature.'
}
const particleNotes={
  burst:'Send particles outward in all directions.',
  implosion:'Draw particles inward from a spherical shell.',
  point:'Spawn particles at one point. Add velocity to move them.',
  box:'Scatter particles inside a cube. Radius sets its half-width in blocks.',
  sphere:'Scatter particles throughout a sphere.',
  ring:'Place particles around a horizontal circle. Radius sets its size in blocks.',
  spiral:'Arrange particles in two rising turns around the recipient.'
}
const layerNotes={
  entityPresentation:'Use the namespaced type registered by the provider for an entity. Edit provider-specific fields in the JSON preview.',
  blockPresentation:'Use the namespaced type registered by the provider for a placed block. Edit provider-specific fields in the JSON preview.',
  NativeShader:'Apply a built-in game shader to the recipient’s view. Strength runs from 0 to 1.',
  PerceptionShader:'Choose a game perception effect by numeric ID. ID 2 uses the drunk effect.',
  CustomShader:'Use a shader supplied by a mod. Enter its namespaced shader code and any numeric parameters it needs.',
  Texture:'Overlay a PNG on the screen. Use a path such as mymod:textures/effects/mist.png. Fit controls how it fills the view.',
  Animation:'Play a character gesture once. Enter the animation code and optionally add sounds at specific frames.',
  PeriodicAnimation:'Try a character gesture every Interval seconds. Chance runs from 0 to 1 per attempt.',
  ContinuousAnimation:'Keep a looping or held animation active. Use a clip configured to repeat or hold.',
  Streams:'Emit two rotating streams of falling particles. Angular speed controls their rotation.',
  Plane:'Launch particles from a rectangle. Width and height are in blocks. Direction sets their path.',
  HighlightEntities:'Outline or fill matching creatures. Min range includes its boundary and Max range excludes it, in blocks.',
  ItemParticles:'Emit particles from a named anchor on the item model. Face distribution limits emission to one face.',
  itemAppearance:'Change the item texture or glow. Use an anchor to limit the change to part of the model.',
  blockParticles:'Emit particles from a named anchor on the placed block. Choose a distribution to control where they appear.',
  blockAppearance:'Change the placed block’s texture or glow. Use a light operation to illuminate nearby blocks.'
}
function layerHelp(id,type,group,layer){
  const kind=id.replace(/^(active|cast)/,'')
  if(kind==='VoiceResponse'||kind==='VoiceSequence'){
    const text=kind==='VoiceResponse'?'Play a vanilla response using the player’s voice and pitch.':
      'Compose notes in the player’s voice. Pitch and volume pairs glide from start to end. Omit Start to follow the previous note.'
    return text+(group==='whileActive'?' Interval sets seconds between phrases.':' Delay sets seconds before the phrase.')+
      (layer?' Preview plays one phrase immediately. Instrument and character pitch apply only here.':'')
  }
  if(kind==='Screen')return screenNotes[type]+' Opacity ranges from 0 to 1. Fade times are in seconds.'
  if(kind==='Sound')return 'Use a sound path without its extension. '+(group==='whileActive'
    ? 'Leave Interval out to loop, or set seconds between plays.'
    : 'Delay sets the wait in seconds before playback.')
  if(kind==='Particles')return (layer?particleNotes[layer.shape||'burst']:'Choose a particle pattern such as a burst, ring or spiral.')+
    (group==='whileActive'?' Quantity applies per batch. Interval is in seconds.':' Quantity sets the particle count. Lifetime is in seconds.')
  return layerNotes[kind]
}
