using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Presentation-only and event-only specifications occupy a normal status slot but have no continuous work.
internal sealed class ReactionMarker : IAuraOperation
{
    public void Configure(JObject settings, bool periodic) { }
}

internal sealed record Reaction(string Kind, HitRule Filter, string[] Reasons, ReactionAction[] Actions,
    bool AllowTriggered, int Index)
{
    internal static bool Damage(string name) => name is "onDamageReceived" or "onDamageDealt" or "onAttack"
        or "onDeflect" or "onBlock" or "onDeath" or "onKill";
    internal bool Terminal => Kind is "onRemove" or "onExpire" or "onCleanse" or "onDeplete";
    internal bool MatchesRemoval(string reason) => Kind switch
    {
        "onExpire" => reason == "expired", "onCleanse" => reason == "cleansed",
        "onDeplete" => reason == "depleted", "onRemove" => Reasons.Contains(reason),
        _ => false
    };
}

internal sealed record ReactionAction(string Target, IAuraOperation? Instant, EffectSpec? Child, string? Input);

internal sealed partial class Catalog
{
    private readonly HashSet<string> triggers = new(StringComparer.Ordinal);
    internal bool RegisteredTrigger(string name) => triggers.Contains(name);
    internal void RegisterTrigger(string name)
    {
        if (closed || !name.Contains(':') || !Definition.ValidTag(name) || !triggers.Add(name))
            throw new ArgumentException($"Invalid, duplicate or late trigger registration {name}");
    }

    private Reaction[] ReadReactions(JObject data, bool primary, bool instant, bool wearer)
    {
        var result = new List<Reaction>();
        if (primary) Read(data);
        if (data["reactions"] is {} token)
        {
            if (instant || token is not JArray { Count: > 0 } list)
                throw AuraValidationException.At(token, "A nonempty reactions array on a lasting entity effect");
            foreach (var item in list)
            {
                if (item is not JObject rule || rule.Properties().Any(p => p.Name is not ("trigger" or "operations")))
                    throw AuraValidationException.At(item, "A trigger and operations");
                Read(rule);
            }
        }
        if (data["charges"] != null && (string?)data["trigger"]?["type"] != "onHitReceived" && result.All(r=>r.Terminal))
            throw AuraValidationException.ForField(data,"charges","At least one nonterminal listener to spend charges");
        return result.ToArray();

        void Read(JObject owner)
        {
            if (owner["trigger"] is not JObject trigger || trigger["type"]?.Type != JTokenType.String)
                throw AuraValidationException.ForField(owner,"trigger","An event trigger");
            string kind = (string)trigger["type"]!;
            bool combat = Reaction.Damage(kind);
            if (!combat && kind is not ("onApply" or "onHealReceived" or "onExpire" or "onRemove" or "onCleanse"
                or "onDeplete" or "onConditionMet" or "onConditionLost" or "onSuppress" or "onResume") && !RegisteredTrigger(kind))
                throw AuraValidationException.ForField(trigger, "type", "A supported or registered reaction event");
            if (kind is "onConditionMet" or "onConditionLost" && data["conditions"] is not JArray { Count: > 0 })
                throw AuraValidationException.ForField(data,"conditions","A condition to observe");
            if (kind == "onDeplete" && data["charges"] == null)
                throw AuraValidationException.ForField(data,"charges","A finite attempt count for depletion");
            foreach (var field in trigger.Properties())
                if (field.Name is not ("type" or "chance" or "cooldown" or "priority" or "allowTriggered" or "consumeHost") &&
                    !(combat && field.Name is "attackType" or "damageTypes" or "minimumDamage" or "maximumDamage") &&
                    !((combat || kind=="onHealReceived" || RegisteredTrigger(kind)) && EntityFilter.IsField(field.Name)) &&
                    !(field.Name == "reasons" && kind == "onRemove"))
                    throw AuraValidationException.At(field.Value,"A supported event filter");
            if (trigger["allowTriggered"] is { Type: not JTokenType.Boolean })
                throw AuraValidationException.ForField(trigger,"allowTriggered","A boolean");
            string[] reasons = Definition.TagsOf(trigger["reasons"]);
            if (kind == "onRemove" && (reasons.Length == 0 || reasons.Any(r => r is not ("expired" or "cleansed" or "depleted" or "replaced" or "removed"))))
                throw AuraValidationException.ForField(trigger,"reasons","Explicit removal reasons");
            if (kind is "onExpire" or "onCleanse" or "onDeplete" or "onRemove" && trigger["cooldown"] is {} cd)
                throw AuraValidationException.At(cd,"A terminal event can occur only once");
            if (trigger["priority"] is {} priority && (priority.Type != JTokenType.Integer || !int.TryParse(priority.ToString(),out _)))
                throw AuraValidationException.At(priority,"An integer priority");
            var filter = HitRule.Read(trigger, data["charges"], reaction:true, wearer:wearer);
            if (owner["operations"] is not JArray { Count: > 0 } ops)
                throw AuraValidationException.ForField(owner,"operations","One or more reaction actions");
            var actions = ops.Select(op => ReadAction(op, kind, filter.Charges.HasValue || filter.ConsumeHost)).ToArray();
            result.Add(new(kind, filter, reasons, actions, (bool?)trigger["allowTriggered"] ?? false, result.Count));
        }
    }

    private ReactionAction ReadAction(JToken token, string kind, bool hasCharges)
    {
        if (token is not JObject op || op["type"]?.Type != JTokenType.String)
            throw AuraValidationException.At(token,"An action with a type");
        string type = (string)op["type"]!;
        string target = (string?)op["target"] ?? "self";
        bool valid = target switch
        {
            "self" or "host" => true,
            "attacker" => kind is "onDamageReceived" or "onBlock" or "onDeflect" or "onDeath",
            "killer" => kind == "onDeath",
            "victim" => kind is "onDamageDealt" or "onAttack" or "onKill",
            "other" => RegisteredTrigger(kind),
            "sourceItem" => type == "aura:applyEffect" && kind is "onAttack" or "onDamageDealt" or "onKill",
            _ => false
        };
        if (!valid) throw AuraValidationException.ForField(op,"target","A target available to this event");
        if (type == "aura:applyEffect")
        {
            if (op["effect"] is not JObject child || op.Properties().Any(p => p.Name is not ("type" or "target" or "effect")))
                throw AuraValidationException.At(op,"applyEffect with a complete child effect");
            var spec = new EffectSpec((JObject)child.DeepClone());
            Definition nested;
            try { nested = Compile(spec); }
            catch (AuraValidationException ex) { throw ex.Context(prefix:child.Path); }
            if (nested.IsBlock || nested.IsItem != (target == "sourceItem") ||
                !nested.IsItem && (nested.NeedsStack || nested.Wear != null || nested.HostExclusions.Length != 0))
                throw AuraValidationException.At(child,"A child compatible with its entity or source item target");
            return new(target,null,spec,null);
        }
        if (!factories.TryGetValue(type,out var factory) || factory() is not {} action ||
            !(Definition.IsInstant(action) || action is IAuraCombatReaction && (Reaction.Damage(kind) || kind == "onHealReceived")))
            throw AuraValidationException.ForField(op,"type","An instant operation or aura:applyEffect");
        var settings = (JObject)op.DeepClone();
        settings.Remove("target");
        string? input = null;
        if (op["valueFrom"] is {} from)
        {
            if (from is not JObject { Count: 2 } source || action is not ModifyHealth || settings["value"] != null)
                throw AuraValidationException.At(from,"modifyHealth with source and multiplier instead of value");
            input = (string?)source["source"];
            bool ok = input switch
            {
                "event.healthLost" or "event.damage" or "event.rawDamage" or "event.absorbedDamage" => Reaction.Damage(kind),
                "event.healing" => kind == "onHealReceived",
                "event.remainingCharges" => hasCharges,
                "event.value" => RegisteredTrigger(kind),
                _ => false
            };
            if (!ok) throw AuraValidationException.At(from,"An event value available to this trigger");
            settings.Remove("valueFrom");
            settings["value"] = Definition.Number(source,"multiplier");
        }
        try { action.Configure(settings,false); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex))
        { throw AuraValidationException.Wrap(ex,settings).Context(operation:type,prefix:op.Path); }
        return new(target,action,null,input);
    }
}
