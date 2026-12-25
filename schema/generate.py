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
environment = "healthPercent saturationPercent temporalStability bodyTemperature light sunlight daylight blockLight maxLight temperature hourOfDay month dayOfYear"
keyed = dict(key=path,relativeTo=path)
external = {"type":"string","pattern":r"^[\w.:-]+:\w+$"}
def inputs(fields, item=False, condition=False):
    variants = [obj(dict(source=enum("durability" if item else plain + (" "+environment if condition else "")),**fields),"source"),
                obj(dict(source=enum("stackAttribute collectibleAttribute" if item else sources),**keyed,**fields),"source key")]
    if not item:
        variants.append(obj(dict(source=const("external"),key=external,relativeTo=external,**fields),"source key"))
    return variants

scale = dict(zeroEffectAt=number(default=0,description="Input at zero strength. Set above fullEffectAt to reverse."),
             fullEffectAt=number(default=1,description="Input at full strength. Must differ from zeroEffectAt."),
             exponent=dict(pos,default=1,description="Power applied after clamping. 1 is linear, 2 is quadratic."))
for name, item in [("scaling",False),("itemScaling",True)]:
    D[name] = dict(oneOf=inputs(scale,item))

D["condition"] = dict(oneOf=[
    *[dict(rule,anyOf=either("min","max")) for rule in inputs(dict(min=number(),max=number(),negate=boolean),condition=True)],
    obj(dict(source=const("underwater"),value=boolean,liquids=dict(oneOf=[text,arr(text)]),negate=boolean),"source value"),
    obj(dict(source=enum("trait characterClass"),key=dict(oneOf=[text,arr(text)]),value=boolean,negate=boolean),"source key value"),
    obj({"any":arr(ref("condition"))},"any"),obj({"all":arr(ref("condition"))},"all")])
comparison = {"exists":boolean, "equals":{"type":["string","number","boolean"]},
              "contains":{"type":["string","number","boolean"]}}
for k in ["oneOf","containsAny","containsAll"]:
    comparison[k] = dict(oneOf=[arr({"type":t}) for t in (["number","string"] if k=="oneOf" else ["number","string","boolean"])])
D["condition"]["oneOf"].append(obj(dict(source=enum(sources),key=path,negate=boolean,**comparison),
                                      "source key",oneOf=either(*comparison)))
period = dict(value=pos,unit=enum("milliseconds seconds minutes hours gameHours gameDays gameMonths gameYears"))
D["period"] = obj(period,"value unit")
D["duration"] = dict(oneOf=[
    obj(dict(type=enum("instant permanent")),"type"),
    obj(dict(type=const("time"),**period),"type value unit"),
    obj(dict(type=const("durability"),fraction=number(hi=1,exclusiveMinimum=0),value=integer(1)),
        "type",oneOf=either("fraction","value"))])
damage = "Gravity Fire BluntAttack SlashingAttack PiercingAttack Suffocation Heal Poison Hunger Crushing Frost Electricity Heat Injury Acid Tearing Lava"
attacks = arr(enum(damage.replace(" Heal "," ")))
D["trigger"] = dict(oneOf=[
    obj(dict(type=enum("onApply whileEnabled")),"type"),
    obj(dict(type=const("interval"),**period,missedExecution=enum("skip",default="skip")),"type value unit"),
    obj(dict(type=const("onHitReceived"),attackType=enum("any melee projectile",default="any"),
             chance=dict(unit,default=1),cooldown=ref("period"),priority=integer(),minimumDamage=number(0),
             maximumDamage=number(0),damageTypes=attacks),"type")])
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
wholeVesselLootChance rustyGearDropRate temporalGearTLRepairCost"""
op("modifyStat",dict(stat=dict(anyOf=[enum(stats),text],description="Vanilla suggestions or a custom stat key."),
                     operation=enum("add",default="add"),scaling=ref("scaling"),**values(number())),"stat",**onlyValue)
itemStats = "attackPower attackRange miningSpeed toolTier knockbackStrength maxDurability durabilityLoss walkSpeed warmth rangedWeaponsSpeed rangedWeaponsAcc healingeffectivness hungerrate"
op("modifyItemStat",dict(stat=enum(itemStats),operation=enum("add multiply",default="add"),value=number(),
    scaling=ref("itemScaling")),"stat value",allOf=[
    when(has("stat","durabilityLoss"),dict(properties=dict(operation=const("multiply"),value=number(0)),required=["operation"])),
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
op("teleport",dict(destination=enum("spawn lastDeath")),"destination")
op("cleanse",dict(tags=arr(tag),count=integer(1)))
op("wallClimbing",dict(requireJump=dict(boolean,default=True),requireForward=dict(boolean,default=True),
    touchDistance=dict(unit,default=0.1),allowFallCatch=dict(boolean,default=False),allowHanging=dict(boolean,default=True)))
for name in ["fallGravity","climbingSpeed","stepUpSpeed"]:
    op(name,dict(operation=enum("multiply",default="multiply"),value=pos,scaling=ref("scaling")),"value")
op("stepHeight",dict(operation=enum("add multiply",default="add"),value=number(),scaling=ref("scaling")),"value",
    **when(has("operation","multiply"),dict(properties=dict(value=number(0)))))
op("actionSpeed",dict(actions=arr(const("smithing"),uniqueItems=True),multiplier=pos,scaling=ref("scaling")),"actions multiplier")
percent = dict(number(-100,100),**{"not":const(0)})
for name, key, amount in [("modifyHealth","value",dict(number(),**{"not":const(0)})),("modifyHealthPercent","percent",percent)]:
    op(name,{key:amount,"damageTypes":attacks},key,**when(require("damageTypes"),dict(properties={key:dict(exclusiveMaximum=0)})))
for name,key,fmt in [("modifyTemporalStabilityPercent","percent",percent),("modifyMaxHealth","value",pos),
        ("modifyMaxHealthPercent","percent",pos),("temporalStabilityDrain","value",unit),("nightVision","strength",unit),
        ("nightVisionProsequor","perceptionBonus",integer()),("naturalRegenMultiplier","value",number(0)),
        ("healingMultiplier","value",number(0))]:
    op(name,{key:fmt},key)
op("emitLight",dict(operation=enum("set add",default="set"),value=integer(0,31),
    lightHSV=arr([integer(0,63),integer(0,7),integer(0,31)],3,maxItems=3,default=[0,0,10])),
    **when(require("value"),{**has("operation","add"),**forbid("lightHSV")}))
op("damageResistance",dict(damageTypes=arr(enum(damage)),value=number(hi=1)),"damageTypes value")
op("damageImmunity",dict(damageTypes=arr(enum(damage))),"damageTypes")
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
    layer("Screen",dict(type=enum("aura:tint aura:screenFlash aura:vignette aura:frost"),**screens))
    layer("Texture",dict(type=const("aura:texture"),texture=texture,fit=enum("cover contain stretch",default="cover"),**screens),"texture")
    timing = dict(interval=number(.05,60)) if active else {}
    layer("Sound",dict(type=const("aura:sound"),sound=dict(oneOf=[sound,arr(sound)]),volume=span(unit),
          pitch=span(number(.1,4)),position=enum("center feet head"),**audience,
          **(timing if active else dict(delay=number(0,60)))),"sound")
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
        layer("ItemParticles",dict(base,attachment=const("item"),anchor=anchor,shape=const("point"),
            distribution=enum("center volume surface face"),face=face,faceSpace=enum("local world"),
            velocitySpace=enum("world local normal"),speed=number(0,20)),"attachment anchor",
            allOf=[when(has("distribution","face"),require("face")),
                   when(dict(anyOf=[has("velocitySpace","normal"),require("face")]),
                        dict(properties=dict(distribution=enum("surface face")),required=["distribution"])),
                   when(dict(properties=dict(speed=number(exclusiveMinimum=0)),required=["speed"]),has("velocitySpace","normal"))])
        layers.append(ref("itemAppearance"))
    D[prefix+"Layers"] = arr(dict(oneOf=layers),maxItems=8)
D["presentation"] = obj(dict(onCast=ref("castLayers"),onTrigger=ref("castLayers"),whileActive=ref("activeLayers")),minProperties=1)

itemOp = dict(properties=dict(type=enum("aura:modifyItemStat aura:silentArmor")),required=["type"])
hit = dict(properties=dict(trigger=has("type","onHitReceived")),required=["trigger"])
instant = {"anyOf":[forbid("duration"),dict(properties=dict(duration=has("type","instant")))]}
fields = dict(code=dict(code,description="Qualified effect identity, for example salchemy:strength."),
    tags=tags,excludedTargetTags=tags,excludedHostTags=tags,icon=text,iconUV=arr(integer(0),4,maxItems=4),
    persistThroughDeath=dict(boolean,default=False),dispellable=boolean,activation=ref("activation"),
    duration=ref("duration"),trigger=ref("trigger"),charges=integer(1),conditions=arr(ref("condition"),0),
    stacking=dict(type="object",propertyNames=tag,additionalProperties=integer(0)),
    overflow=enum("refresh replaceOldest replaceNewest replaceWeakest replaceShortest reject suppress"),
    comparisonValue=number(),presentation=ref("presentation"),operations=arr(ref("operation"),0),
    wearerEffects=arr(ref("wearerEffect")))
instantOps = ["aura:"+key for key in ["teleport","cleanse","allowCharacterSelection","modifyWatchedAttribute",
                                      "modifyHealth","modifyHealthPercent","modifyTemporalStabilityPercent"]]
healthOps = ["aura:modifyHealth","aura:modifyHealthPercent"]
def allowOnly(codes):
    return dict(properties=dict(operations=dict(items=dict(properties=dict(type=dict(anyOf=[
        dict(enum=codes),dict(pattern="^(?!aura:)")]))))))
lastingOps = [D[o["$ref"].split("/")[-1]]["properties"]["type"]["const"] for o in ops]
lastingOps = [name for name in lastingOps if name not in instantOps]
D["effect"] = obj(fields,"code",dependencies={"iconUV":["icon"],"activation":["wearerEffects"]},allOf=[
    when(instant,allowOnly(instantOps),
         when(dict(required=["trigger"],properties=dict(trigger=has("type","interval"))),
              allowOnly(healthOps),allowOnly(lastingOps))),
    when(has("overflow","replaceWeakest"),require("comparisonValue")),
    when(require("wearerEffects"),dict(properties=dict(operations=dict(items=itemOp),
         duration={"not":has("type","instant")},trigger=has("type","whileEnabled"))),dict(required=["operations"],properties=dict(operations=dict(minItems=1)))),
    when(instant,dict(properties=dict(operations=dict(maxItems=1),trigger=has("type","onApply"),
            stacking=obj(dict(sameEffect=const(0))),presentation=forbid("whileActive")),**forbid("overflow","wearerEffects")),
         dict(properties=dict(trigger={"not":has("type","onApply")}))),
    when(hit,dict(required=["operations"],properties=dict(operations=dict(minItems=1,maxItems=1,items=has("type","aura:deflect")))),
         dict(properties=dict(presentation=forbid("onTrigger"),operations=dict(items={"not":has("type","aura:deflect")})),**forbid("charges"))),
    when(dict(required=["operations"],properties=dict(operations=dict(contains=itemOp))),
         dict(properties=dict(operations=dict(items=itemOp),overflow=const("suppress"),presentation=forbid("onCast"))))])
D["wearerEffect"] = dict(allOf=[ref("effect"),forbid("wearerEffects","excludedHostTags"),
    dict(properties=dict(duration=has("type","permanent"),operations=dict(items={"not":itemOp})),required=["duration"])])
schema = {"$schema":"http://json-schema.org/draft-07/schema#", "title":"Aura effect",
          "description":"A complete effect specification for Aura providers.", "allOf":[ref("effect")],"definitions":D}
def render():
    return json.dumps(schema,indent=2,ensure_ascii=False)+"\n"

if __name__ == "__main__":
    Path(__file__).with_name("aura-effect.schema.json").write_text(render(),encoding="utf-8")
