"""Generate the standalone draft-07 editor schema. Run from the Aura project root."""
import json
from pathlib import Path

D = {}
def ref(name):
    return {"$ref": "#/definitions/" + name}

def obj(fields, required="", **rules):
    result = dict(type="object", properties=fields, additionalProperties=False, **rules)
    if required:
        result["required"] = required.split()
    return result

def arr(items, minimum=1, **rules):
    return dict(type="array", items=items, minItems=minimum, **rules)

def enum(names, **rules):
    return dict(type="string", enum=names.split(), **rules)

def const(value):
    return {"const": value}

def require(*keys):
    return {"required": list(keys)}

def has(key, value):
    return dict(properties={key: const(value)}, required=[key])

def when(test, consequence, otherwise=None):
    return {"if": test, "then": consequence, **({} if otherwise is None else {"else": otherwise})}

def number(lo=None, hi=None, kind="number", **rules):
    r = dict(type=kind, **rules)
    if lo is not None:
        r["minimum"] = lo
    if hi is not None:
        r["maximum"] = hi
    return r

def integer(lo=-2147483648, hi=2147483647):
    return number(lo, hi, "integer")

def either(*keys):
    return [require(k) for k in keys]

def forbid(*keys):
    return {"not": {"anyOf": either(*keys)}}

boolean = {"type":"boolean"}
text = {"type":"string", "pattern":r"\S"}
pos = number(exclusiveMinimum=0)
unit = number(0, 1)
code = {"type":"string", "pattern":r"^[\w.-]+:[\w.-]+$"}
tag = {"type":"string", "pattern":r"^([\w.-]+:)?[\w.-]+$"}
tags = arr(tag, 0)
path = {"type":"string","pattern":r"^[^.]+(\.[^.]+)*$"}
sources = "stackAttribute collectibleAttribute entityAttribute watchedAttribute"
plain = "durability altitude"
watched = "healthPercent saturationPercent temporalStability bodyTemperature"
environment = f"generation {watched} light sunlight daylight blockLight maxLight temperature hourOfDay month dayOfYear"
keyed = dict(key=path,relativeTo=path)
external = {"type":"string","pattern":r"^[\w.:-]+:\w+$"}
def inputs(fields, item=False, condition=False):
    variants = [obj(dict(source=enum("durability" if item else plain + (" "+environment if condition else "")),**fields),"source"),
                obj(dict(source=enum("stackAttribute collectibleAttribute" if item else sources),**keyed,**fields),"source key")]
    if not item:
        variants.append(obj(dict(source=const("effectCount"),key=code,**fields),"source key"))
        variants.append(obj(dict(source=const("effectTagCount"),key=tag,**fields),"source key"))
        variants.append(obj(dict(source=const("stat"),key=text,relativeTo=text,**fields),"source key"))
        variants.append(obj(dict(source=const("external"),key=external,relativeTo=external,**fields),"source key"))
    return variants

scale = dict(zeroEffectAt=number(default=0,description="Input at zero strength. Set above fullEffectAt to reverse."),
             fullEffectAt=number(default=1,description="Input at full strength. Must differ from zeroEffectAt."),
             exponent=dict(pos,default=1,description="Power applied after clamping. 1 is linear, 2 is quadratic."))
for name, item in [("scaling",False),("itemScaling",True)]:
    D[name] = dict(oneOf=inputs(scale,item))

bounds = dict(min=number(),max=number(),negate=boolean)
D["condition"] = dict(oneOf=[
    *[dict(rule,anyOf=either("min","max")) for rule in inputs(bounds,condition=True)],
    obj(dict(source=const("underwater"),value=boolean,liquids=dict(oneOf=[text,arr(text)]),negate=boolean),"source value"),
    obj(dict(source=const("movement"),key=enum("sneaking sprinting walking moving swimming climbing flying gliding falling onGround mounted sitting"),
             value=boolean,negate=boolean),"source key value"),
    obj(dict(source=enum("trait characterClass"),key=dict(oneOf=[text,arr(text)]),value=boolean,negate=boolean),"source key value"),
    obj({"any":arr(ref("condition"))},"any"),obj({"all":arr(ref("condition"))},"all")])
comparison = {"exists":boolean, "equals":{"type":["string","number","boolean"]},
              "contains":{"type":["string","number","boolean"]}}
for k in ["oneOf","containsAny","containsAll"]:
    comparison[k] = dict(oneOf=[arr({"type":t}) for t in (["number","string"] if k=="oneOf" else ["number","string","boolean"])])
D["condition"]["oneOf"].append(obj(dict(source=enum(sources),key=path,negate=boolean,**comparison),
                                      "source key",oneOf=either(*comparison)))
D["entityCondition"] = dict(oneOf=[
    obj(dict(source=enum(watched+" generation"),**bounds),"source",anyOf=either("min","max")),
    obj(dict(source=const("watchedAttribute"),**keyed,**bounds),"source key",anyOf=either("min","max")),
    obj(dict(source=const("watchedAttribute"),key=path,negate=boolean,**comparison),"source key",oneOf=either(*comparison)),
    obj({"any":arr(ref("entityCondition"))},"any"),obj({"all":arr(ref("entityCondition"))},"all")])
period = dict(value=pos,unit=enum("milliseconds seconds minutes hours gameHours gameDays gameMonths gameYears"))
D["period"] = obj(period,"value unit")
D["duration"] = dict(oneOf=[
    obj(dict(type=enum("instant permanent")),"type"),
    obj(dict(type=const("time"),**period),"type value unit"),
    obj(dict(type=const("durability"),fraction=number(hi=1,exclusiveMinimum=0),value=integer(1)),
        "type",oneOf=either("fraction","value"))])
damage = "Gravity Fire BluntAttack SlashingAttack PiercingAttack Suffocation Heal Poison Hunger Crushing Frost Electricity Heat Injury Acid Tearing Lava"
attacks = arr(enum(damage.replace(" Heal "," ")))
codePattern=dict(type="string",pattern=r"^[\w.*?-]+:[\w./*?-]+$")
patterns=arr(codePattern,0)
spawnGroups=arr(enum("hostile neutral passive unknown"))
entityFilters=dict(spawnGroups=spawnGroups,excludedSpawnGroups=spawnGroups,
    codes=patterns,excludedCodes=patterns,tags=tags,excludedTags=tags,
    minGeneration=integer(0),maxGeneration=integer(0),
    conditions=arr(ref("entityCondition"),description="Check watched values on the highlighted entity or the other event participant. All entries must match."))
consumeHost = dict(boolean,default=False,description="Spend one item from the originating wearer stack after a successful roll. Omit charges.")
D["trigger"] = dict(oneOf=[
    obj(dict(type=enum("onApply whileEnabled")),"type"),
    obj(dict(type=const("interval"),**period,missedExecution=enum("skip",default="skip")),"type value unit"),
    obj(dict(type=const("onHitReceived"),attackType=enum("any melee projectile",default="any"),
             chance=dict(unit,default=1),cooldown=ref("period"),priority=integer(),minimumDamage=number(0),
             maximumDamage=number(0),damageTypes=attacks,consumeHost=consumeHost,**entityFilters),"type")])
D["activation"] = dict(oneOf=[
    obj(dict(location=enum("equipped hotbar backpack inventory")),"location"),
    obj(dict(location=const("held"),hand=enum("main off either both",default="either"),
             otherHand=enum("empty occupied"),otherHandTags=arr(dict(tag,pattern=r"^(?!-)([\w.-]+:)?[\w.-]+$"))),
        "location",**when(has("otherHand","empty"),{"not":{"anyOf":[has("hand","both"),require("otherHandTags")]}}))])

# Give each built-in a distinct discriminator and keep extension fields open only outside aura:.
ops = []
def op(name, fields=None, required="", **rules):
    D[name] = obj({"type":const("aura:"+name), **(fields or {})}, "type "+required,title="aura:"+name,**rules)
    ops.append(ref(name))

def values(value):
    return dict(value=value,valueByTier=dict(type="object",minProperties=1,
        propertyNames=dict(pattern="^[1-9][0-9]*$"),additionalProperties=value))

onlyValue = dict(oneOf=either("value","valueByTier"))
stats = """walkspeed jumpHeightMul gliderSpeedMax gliderLiftMax hungerrate maxhealthExtraPoints healingeffectivness
fallDamageThreshold fallDamageFactor meleeWeaponsDamage rangedWeaponsDamage mechanicalsDamage rangedWeaponsAcc
rangedWeaponsSpeed bowDrawingStrength armorDurabilityLoss armorWalkSpeedAffectedness miningSpeedMul oreDropRate
forageDropRate wildCropDropRate animalSeekingRange animalHarvestingTime animalLootDropRate vesselContentsDropRate
wholeVesselLootChance rustyGearDropRate temporalGearTLRepairCost arrowBreakageReduction"""
op("modifyStat",dict(stat=dict(anyOf=[enum(stats),text],description="Vanilla and Aura suggestions or a custom stat key."),
                     operation=enum("add",default="add"),scaling=ref("scaling"),**values(number())),"stat",**onlyValue)
itemStats = "attackPower attackRange miningSpeed toolTier knockbackStrength maxDurability durabilityLoss walkSpeed warmth rangedWeaponsSpeed rangedWeaponsAcc healingeffectivness hungerrate arrowBreakageReduction"
op("modifyItemStat",dict(stat=enum(itemStats),operation=enum("add multiply",default="add"),value=number(),
    scaling=ref("itemScaling")),"stat value",allOf=[
    when(has("stat","durabilityLoss"),dict(properties=dict(operation=const("multiply"),value=number(0)),required=["operation"])),
    when({**has("stat","arrowBreakageReduction"),**require("stat","operation")},
         dict(properties=dict(operation=const("add")),required=["operation"])),
    when(has("stat","maxDurability"),dict(properties=dict(scaling={"not":has("source","durability")})))])
op("modifyStackLimit",dict(scope=enum("sameEffect sameType",default="sameEffect"),effect=code,tag=tag,**values(integer())),
   **onlyValue,**when(has("scope","sameType"),{**require("tag"),**forbid("effect")},{**require("effect"),**forbid("tag")}))
boolProps = "canClimb canClimbAnywhere rotateModelOnClimb fallDamage"
numProps = "weight knockbackResistance fallDamageMultiplier climbTouchDistance eyeHeight swimmingEyeHeight idleSoundChance"
op("modifyEntityProperty",dict(property=enum(boolProps+" "+numProps),operation=enum("add multiply set"),
       scaling=ref("scaling"),**values({"type":["number","boolean"]})),"property",**onlyValue,
   **when(dict(properties=dict(property=enum(boolProps))),
          dict(properties=dict(operation=const("set"),**values(boolean)),**forbid("scaling")),
          dict(properties=dict(operation=enum("add multiply"),**values(number())))))
op("modifyWatchedAttribute",dict(key=path,operation=enum("set add multiply"),value={"type":["number","boolean"]}),
   "key operation value",**when({"not":has("operation","set")},dict(properties=dict(value=number()))))
for name in "silentArmor deflect waterBreathing allowCharacterSelection oxygenDeprivation preventFreezing".split():
    op(name)
op("dropAggro",dict(radius=number(hi=128,exclusiveMinimum=0,default=20)))
op("teleport",dict(destination=enum("spawn lastDeath")),"destination")
op("cleanse",dict(tags=arr(tag),count=integer(1),magnitudeReduction=unit,durationReduction=unit))
op("wallClimbing",dict(requireJump=dict(boolean,default=True),requireForward=dict(boolean,default=True),
    touchDistance=dict(unit,default=0.1),allowFallCatch=dict(boolean,default=False),allowHanging=dict(boolean,default=True)))
D["terrain"] = obj(dict(layer=enum("both below inside",default="both"),
    blocks=arr(codePattern),
    materials=arr(enum("Air Soil Gravel Sand Wood Leaves Stone Ore Water Snow Ice Metal Mantle Plant Glass Ceramic Cloth Lava Brick Fire Meta Other")),
    minSpeed=number(0),maxSpeed=number(0)),minProperties=1)
ground = dict(subject=enum("self mount both",default="self"),terrain=ref("terrain"),scaling=ref("scaling"))
op("groundSpeed",dict(**ground,operation=const("multiply"),value=pos),"value")
op("terrainPenaltyResistance",dict(**ground,value=unit),"value")
for name in ["fallGravity","climbingSpeed","stepUpSpeed"]:
    op(name,dict(operation=enum("multiply",default="multiply"),value=pos,scaling=ref("scaling")),"value")
op("stepHeight",dict(operation=enum("add multiply",default="add"),value=number(),scaling=ref("scaling")),"value",
    **when(has("operation","multiply"),dict(properties=dict(value=number(0)))))
op("modifyBodyTemperature",dict(value=dict(number(),**{"not":const(0)}),targetTemperature=number(31,45)),"value")
for name in ["temporalStabilityDrain","temporalStabilityRecovery"]:
    op(name,dict(value=number(0),scaling=ref("scaling")),"value")
op("actionSpeed",dict(actions=arr(const("smithing"),uniqueItems=True),multiplier=pos,scaling=ref("scaling")),"actions multiplier")
percent = dict(number(-100,100),**{"not":const(0)})
for name, key, amount in [("modifyHealth","value",dict(number(),**{"not":const(0)})),("modifyHealthPercent","percent",percent)]:
    op(name,{key:amount,"damageTypes":attacks},key,**when(require("damageTypes"),dict(properties={key:dict(exclusiveMaximum=0)})))
for name,key,fmt in [("modifyTemporalStabilityPercent","percent",percent),("modifyMaxHealth","value",pos),
        ("modifyMaxHealthPercent","percent",pos),("nightVision","strength",unit),
        ("nightVisionProsequor","perceptionBonus",integer()),("naturalRegenMultiplier","value",number(0)),
        ("healingMultiplier","value",number(0))]:
    op(name,{key:fmt},key)
op("emitLight",dict(operation=enum("set add",default="set"),value=integer(0,31),
    lightHSV=arr([integer(0,63),integer(0,7),integer(0,31)],3,maxItems=3,default=[0,0,10])),
    **when(require("value"),{**has("operation","add"),**forbid("lightHSV")}))
op("damageReduction",dict(damageTypes=arr(enum(damage)),value=dict(number(),**{"not":const(0)})),"damageTypes value")
op("damageResistance",dict(damageTypes=arr(enum(damage)),value=number(hi=1)),"damageTypes value")
op("damageImmunity",dict(damageTypes=arr(enum(damage))),"damageTypes")
part = dict(oneOf=[enum("player armor worn backpack held tag map"),code])
op("hidePlayerShape",dict(parts=arr(part,uniqueItems=True)),"parts")
op("heatResistHold")
op("heatResistCraft")
defense = arr(tag,contains=dict(pattern="^[^-]"))
op("effectImmunity",dict(tags=defense),"tags")
op("effectResistance",dict(tags=defense,magnitude=number(hi=1),duration=number(hi=1)),"tags",
    anyOf=either("magnitude","duration"))
D["providerOperation"] = dict(type="object",properties={"type":dict(code,pattern=r"^(?!aura:)[\w.-]+:[\w.-]+$")},
                              required=["type"],description="Provider-defined operation. Validate against the server registry.")
D["operation"] = dict(oneOf=ops+[ref("providerOperation")])

# Cast and trigger layers share a format. Active layers have separate timing and attachment rules.
def span(rule):
    return dict(oneOf=[rule,arr(rule,2,maxItems=2)])
def axes(rule):
    return obj({axis:rule for axis in "xyz"})

color = dict(type="string",pattern="^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")
texture = dict(type="string",maxLength=256,pattern=r"^(?!.*\.\.)[a-z0-9_.-]+:textures/(?:[a-z0-9_-]+/)*[a-z0-9_.-]+\.png$")
sound = dict(type="string",maxLength=256,pattern=r"^(?!.*\.\.)[a-z0-9_.-]+:sounds/(?:[a-z0-9_.-]+/)*[a-z0-9_-]+$")
anchor = dict(text,maxLength=128)
face = enum("up down east west north south")
D["itemAppearance"] = obj(dict(type=const("aura:itemAppearance"),anchor=anchor,texture=texture,glow=integer(0,255),
    faces=arr(face),priority=integer(),uvMode=enum("preserve",default="preserve")),"type",anyOf=either("texture","glow"))
audience = dict(audience=enum("nearby self others",default="nearby"),rangeMultiplier=number(.01,10,default=1))
def providerLayer(block):
    return dict(type="object",required=["type"],properties={
        "type":dict(code,pattern=r"^(?!aura:)[\w.-]+:[\w.-]+$"),
        "audience":const("nearby") if block else audience["audience"],
        "rangeMultiplier":number(.01,10),
        "attachment":False, "$aura":False},
        description="Custom whileActive layer. Host and provider settings are validated at registration and use.")
D["entityPresentation"] = providerLayer(False)
D["blockPresentation"] = providerLayer(True)
D["animationCue"] = obj(dict(frame=integer(0),sound=dict(oneOf=[sound,arr(sound)]),volume=span(unit),
    pitch=span(number(.1,4)),position=enum("head body center feet"),rangeMultiplier=number(.01,10)),"sound")
animation = dict(type=const("aura:animation"),animation=anchor,speed=number(.1,4,default=1),
    skipWhileBusy=boolean,sounds=arr(ref("animationCue"),maxItems=8),**audience)
D["voiceNote"] = obj(dict(start=number(0,60),duration=number(.01,10,default=.2),pitch=span(number(.1,4)),
    volume=span(unit),vibrato=obj(dict(frequency=number(.1,30,default=5),amplitude=unit))),"duration")
voice = dict(type=const("aura:voice"),volume=number(0,1,default=1),pitch=number(.1,4,default=1),
    speed=number(.1,4,default=1),pitchVariation=unit,**audience)
responses = enum("Meet Idle Hurt Hurt2 Smallhurt Death Purchase Complain Goodbye IdleShort Laugh Thrust Shrug",default="Laugh")
common = dict(type=const("aura:particles"),color=color,
    model=enum("quad cube",default="quad"),quantity=span(integer(1,128)),size=span(number(.01,8)),
    lifetime=span(number(.01,10)),velocity=axes(span(number(-20,20))),offset=axes(span(number(-8,8))),
    gravity=number(-10,10),fadeOut=boolean,terrainCollision=boolean,glow=integer(0,255),
    windInfluence=unit,sizeChange=number(-10,10),**audience)
for active in [False, True]:
    prefix = "active" if active else "cast"
    layers = []
    def layer(key,fields,required="",**rules):
        D[prefix+key] = obj(fields,"type "+required,**rules)
        layers.append(ref(prefix+key))
    screens = dict(color=color,opacity=number(0,1,default=.35),fadeIn=number(0,10))
    if not active:
        screens.update(hold=number(0,10),fadeOut=number(0,10))
    shaderFields = dict(type=const("aura:shader"),strength=unit,fadeIn=number(0,10))
    if not active:
        shaderFields.update(hold=number(0,10),fadeOut=number(0,10))
    layer("NativeShader",dict(shaderFields,shader=enum("game:frost game:psychedelic game:glitch game:glitchWaviness game:nightVision game:drunk")),"shader")
    layer("PerceptionShader",dict(shaderFields,shader=const("game:perception"),parameters=obj(dict(id=integer(1,65535)),"id")),"shader parameters")
    layer("CustomShader",dict(shaderFields,
          shader=dict(type="string",maxLength=192,pattern=r"^(?!game:)[a-z0-9_-]+:(?:[a-z0-9_-]+/)*[a-z0-9_-]+$"),
          parameters=dict(type="object",minProperties=1,maxProperties=16,additionalProperties=number(),
              propertyNames=dict(pattern=r"^(?!gl_|(?:scene|time|strength|resolution)$)[a-zA-Z_][a-zA-Z_0-9]{0,63}$"))),"shader")
    layer("Screen",dict(type=enum("aura:tint aura:screenFlash aura:vignette aura:frost"),**screens))
    layer("Texture",dict(type=const("aura:texture"),texture=texture,fit=enum("cover contain stretch",default="cover"),**screens),"texture")
    timing = dict(interval=number(.05,60)) if active else {}
    layer("Sound",dict(type=const("aura:sound"),sound=dict(oneOf=[sound,arr(sound)]),volume=span(unit),
          pitch=span(number(.1,4)),position=enum("center feet head"),**audience,
          **(timing if active else dict(delay=number(0,60)))),"sound")
    voiceFields = dict(voice,**(timing if active else dict(delay=number(0,60))))
    layer("VoiceResponse",dict(voiceFields,response=responses),"response interval" if active else "response")
    layer("VoiceSequence",dict(voiceFields,notes=arr(ref("voiceNote"),maxItems=32)),"notes interval" if active else "notes")
    if active:
        layer("PeriodicAnimation",dict(animation,mode=const("periodic"),chance=unit,**timing),"animation interval")
        layer("ContinuousAnimation",dict(animation,mode=const("continuous")),"animation")
    else:
        layer("Animation",dict(animation,mode=const("once"),chance=unit),"animation")
    base = dict(common,**timing)
    position = enum("center feet head body ground")
    radial = dict(base,position=position,radius=span(number(0,8)),speed=number(0,20))
    layer("Particles",dict(radial,shape=enum("burst point box sphere ring implosion spiral",default="burst")))
    layer("Streams",dict(radial,shape=const("twinStreams"),angularSpeed=number(-40,40),
          **({} if active else dict(duration=number(.05,30)))),"shape")
    layer("Plane",dict(base,position=position,shape=const("plane"),speed=span(number(0,20)),
          width=number(.01,64),height=number(.01,64),direction=axes(number()),normal=axes(number()),
          attachment=enum("recipient" if active else "recipient cast"),attachmentPoint=anchor,
          **({} if active else dict(duration=number(0,60)))),"shape",
          **when(require("attachmentPoint"),{"not":{"anyOf":[has("attachment","cast"),require("position")]}}))
    if active:
        layer("HighlightEntities",dict(type=const("aura:highlightEntities"),
            mode=enum("outline silhouette",default="outline"),
            occlusion=enum("visible vegetation always occluded",default="visible"),
            color=dict(type="string",pattern=r"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$",default="#FFB347"),
            minRange=number(0,256,default=0),maxRange=number(.01,256,default=40),
            opacity=number(0,1,default=.9),thickness=integer(1,8),distanceFade=number(0,1,default=1),
            maxTargets=integer(1,64),
            life=enum("alive dead both",default="alive"),includePlayers=boolean,includeMount=boolean,**entityFilters,
            ignoreBlocks=patterns,ignoreMaterials=arr(D["terrain"]["properties"]["materials"]["items"],0),
            pulse=obj(dict(interval=number(.1,3600,default=8),speed=number(.1,1000,default=20),
                duration=number(.1,3600,default=3)))),
            **when(dict(anyOf=either("ignoreBlocks","ignoreMaterials")),has("occlusion","vegetation")))
        layer("ItemParticles",dict(base,attachment=const("item"),anchor=anchor,shape=const("point"),
            distribution=enum("center volume surface face"),face=face,faceSpace=enum("local world"),
            velocitySpace=enum("world local normal"),speed=number(0,20)),"attachment anchor",
            allOf=[when(has("distribution","face"),require("face")),
                   when(dict(anyOf=[has("velocitySpace","normal"),require("face")]),
                        dict(properties=dict(distribution=enum("surface face")),required=["distribution"])),
                   when(dict(properties=dict(speed=number(exclusiveMinimum=0)),required=["speed"]),has("velocitySpace","normal"))])
        layers.append(ref("itemAppearance"))
        layers.append(ref("entityPresentation"))
    D[prefix+"Layers"] = arr(dict(oneOf=layers),maxItems=8)
D["presentation"] = obj(dict(onCast=ref("castLayers"),onTrigger=ref("castLayers"),whileActive=ref("activeLayers")),minProperties=1)

# Event actions are contextual. They can target the other participant and include
# a nested effect without making applyEffect a standalone operation.
combat = "onDamageReceived onDamageDealt onAttack onDeflect onBlock onDeath onKill"
events = "onConditionMet onConditionLost onSuppress onResume"
eventCommon = dict(chance=unit,priority=integer(),cooldown=ref("period"),allowTriggered=boolean,consumeHost=consumeHost)
D["eventTrigger"] = dict(oneOf=[
    obj(dict(type=enum(combat),attackType=enum("any melee projectile"),minimumDamage=number(0),
             maximumDamage=number(0),damageTypes=attacks,**entityFilters,**eventCommon),"type"),
    obj(dict(type=dict(anyOf=[const("onHealReceived"),code]),**entityFilters,**eventCommon),"type"),
    obj(dict(type=enum(events+" onApply"),**eventCommon),"type",**when(has("type","onApply"),dict(properties=dict(consumeHost=const(False))))),
    obj(dict(type=enum("onExpire onCleanse onDeplete"),chance=unit,priority=integer(),allowTriggered=boolean,consumeHost=const(False)),"type"),
    obj(dict(type=const("onRemove"),reasons=arr(enum("expired cleansed depleted replaced removed")),
             chance=unit,priority=integer(),allowTriggered=boolean,consumeHost=const(False)),"type reasons")])
actionTarget=enum("self host attacker victim killer other")
D["eventValue"] = obj(dict(source=enum("event.damage event.healthLost event.rawDamage event.absorbedDamage event.healing event.remainingCharges event.value"),
    multiplier=dict(number(),**{"not":const(0)})),"source multiplier")
D["reactionAction"] = dict(oneOf=[
    obj(dict(type=const("aura:applyEffect"),target=enum("self host attacker victim killer other sourceItem"),effect=ref("effect")),"type effect"),
    obj(dict(type=const("aura:modifyHealth"),target=actionTarget,valueFrom=ref("eventValue"),damageTypes=attacks),"type valueFrom"),
    ref("providerOperation")]+[dict(D[key],properties=dict(D[key]["properties"],target=actionTarget))
    for key in "dropAggro teleport cleanse allowCharacterSelection modifyWatchedAttribute modifyHealth modifyHealthPercent modifyTemporalStabilityPercent".split()])
D["reaction"] = obj(dict(trigger=ref("eventTrigger"),operations=arr(ref("reactionAction"))),"trigger operations")
event = dict(required=["trigger"],properties=dict(trigger=dict(allOf=[ref("eventTrigger"),{"not":has("type","onApply")}])) )
D["trigger"]["oneOf"].append(dict(allOf=[ref("eventTrigger"),{"not":has("type","onApply")}]))
itemOp = dict(properties=dict(type=enum("aura:modifyItemStat aura:silentArmor")),required=["type"])
# Provider target interfaces are known at registration time in C# only.
itemLike = dict(anyOf=[itemOp,ref("providerOperation")])
hit = dict(properties=dict(trigger=has("type","onHitReceived")),required=["trigger"])
instant = {"anyOf":[forbid("duration"),dict(properties=dict(duration=has("type","instant")))]}
fields = dict(code=dict(code,description="Qualified effect identity, for example salchemy:strength."),
    tags=tags,excludedTargetTags=tags,excludedHostTags=tags,icon=text,iconUV=arr(integer(0),4,maxItems=4),
    persistThroughDeath=dict(boolean,default=False),dispellable=boolean,activation=ref("activation"),
    duration=ref("duration"),trigger=ref("trigger"),charges=integer(1),conditions=arr(ref("condition"),0),
    stacking=dict(type="object",propertyNames=tag,additionalProperties=integer(0)),
    overflow=enum("refresh replaceOldest replaceNewest replaceWeakest replaceShortest reject suppress"),
    comparisonValue=number(),presentation=ref("presentation"),operations=arr(dict(type="object"),0),reactions=arr(ref("reaction")),
    wearerEffects=arr(ref("wearerEffect")))
instantOps = ["aura:"+key for key in ["dropAggro","teleport","cleanse","allowCharacterSelection","modifyWatchedAttribute",
                                      "modifyHealth","modifyHealthPercent","modifyTemporalStabilityPercent"]]
intervalOps = ["aura:modifyHealth","aura:modifyHealthPercent","aura:modifyBodyTemperature"]
def allowOnly(codes):
    return dict(properties=dict(operations=dict(items=dict(properties=dict(type=dict(anyOf=[
        dict(enum=codes),dict(pattern="^(?!aura:)")]))))))
lastingOps = [D[o["$ref"].split("/")[-1]]["properties"]["type"]["const"] for o in ops]
lastingOps = [name for name in lastingOps if name not in instantOps and name not in intervalOps]
visualOnly=dict(required=["duration","presentation"],properties=dict(
    duration=dict(properties=dict(type=enum("permanent time"))),trigger=has("type","whileEnabled"),
    presentation=dict(required=["whileActive"],properties=dict(whileActive=dict(items={"not":dict(anyOf=[
        ref("activeItemParticles"),ref("itemAppearance")])})))))
itemHost=dict(anyOf=[require("wearerEffects"),dict(required=["operations"],properties=dict(operations=dict(contains=itemOp)))])
D["effectBody"] = obj(fields,"code",dependencies={"iconUV":["icon"],"activation":["wearerEffects"]},allOf=[
    when(event,dict(required=["operations"],properties=dict(operations=arr(ref("reactionAction")))),dict(allOf=[
         dict(properties=dict(operations=arr(ref("operation"),0))),
         when(instant,allowOnly(instantOps),
              when(dict(required=["trigger"],properties=dict(trigger=has("type","interval"))),
                   allowOnly(intervalOps),allowOnly(lastingOps)))])),
    when(has("overflow","replaceWeakest"),require("comparisonValue")),
    when(require("wearerEffects"),dict(properties=dict(operations=dict(items=itemLike),
         duration={"not":has("type","instant")},trigger=has("type","whileEnabled")),**forbid("reactions")),
         dict(anyOf=[require("reactions"),visualOnly,dict(required=["operations"],properties=dict(operations=dict(minItems=1)))])),
    when(itemHost,dict(properties=dict(presentation=dict(properties=dict(
         whileActive=dict(items={"not":dict(anyOf=[ref("activeHighlightEntities"),ref("entityPresentation"),
             ref("activeVoiceResponse"),ref("activeVoiceSequence")])})))))),
    when(instant,dict(required=["operations"],properties=dict(operations=dict(maxItems=1),trigger=has("type","onApply"),
            stacking=obj(dict(sameEffect=const(0))),presentation=forbid("whileActive")),**forbid("overflow","wearerEffects","reactions")),
         dict(properties=dict(trigger={"not":has("type","onApply")}))),
    when(hit,dict(required=["operations"],properties=dict(operations=dict(minItems=1,maxItems=1,items=has("type","aura:deflect")))),
         dict(properties=dict(operations=dict(items={"not":has("type","aura:deflect")})))),
    when({"not":dict(anyOf=[event,hit,require("reactions")])},dict(properties=dict(presentation=forbid("onTrigger")),**forbid("charges"))),
    when(dict(required=["operations"],properties=dict(operations=dict(contains=itemOp))),
         dict(properties=dict(operations=dict(items=itemLike),overflow=const("suppress"),presentation=forbid("onCast")),**forbid("reactions")))])
spends = dict(required=["trigger"],properties=dict(trigger=has("consumeHost",True)))
D["consumesHost"] = dict(anyOf=[spends, dict(required=["reactions"],properties=dict(reactions=dict(contains=spends)))])
D["effect"] = dict(allOf=[ref("effectBody"),{"not":ref("consumesHost")}])
D["wearerEffect"] = dict(allOf=[ref("effectBody"),forbid("wearerEffects","excludedHostTags"),
    when(ref("consumesHost"),forbid("charges")),
    dict(properties=dict(duration=has("type","permanent"),operations=dict(items={"not":itemOp})),required=["duration"])])
# Block-only shapes and illumination have no implicit player recipient.
def withFields(original, **changes):
    return dict(original, properties=dict(original["properties"], **changes))

D["blockAppearance"] = withFields(D["itemAppearance"],type=const("aura:blockAppearance"))
D["blockParticles"] = withFields(D["activeItemParticles"],attachment=const("block"),audience=const("nearby"))
D["blockLight"] = withFields(D["emitLight"],anchor=anchor)
D["blockEffect"] = obj(dict(code=code,target=const("block"),tags=tags,excludedTargetTags=tags,
    excludedHostTags=tags,stacking=fields["stacking"],overflow=const("suppress"),
    duration=dict(allOf=[ref("duration"),dict(properties=dict(type=enum("time permanent")))]),
    trigger=obj(dict(type=const("whileEnabled")),"type"),
    operations=arr(dict(anyOf=[ref("blockLight"),ref("providerOperation")])),
    presentation=obj(dict(whileActive=arr(dict(oneOf=[ref("blockAppearance"),ref("blockParticles"),ref("blockPresentation")]),maxItems=8)),"whileActive")),
    "code target duration",anyOf=either("operations","presentation"))
schema = {"$schema":"http://json-schema.org/draft-07/schema#", "title":"Aura effect",
          "description":"A complete effect specification for Aura providers.", "oneOf":[ref("effect"),ref("blockEffect")],"definitions":D}
def render():
    return json.dumps(schema,indent=2,ensure_ascii=False)+"\n"

if __name__ == "__main__":
    Path(__file__).with_name("aura-effect.schema.json").write_text(render(),encoding="utf-8")
