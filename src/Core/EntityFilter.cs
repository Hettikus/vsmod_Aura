using System.IO.Enumeration;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// Compiled once per rule. Only code patterns are cached by type, since two
// entities of the same type can have different tags and generations.
internal sealed class EntityFilter
{
    internal static bool IsField(string name) => name is "spawnGroups" or "excludedSpawnGroups"
        or "tags" or "excludedTags" or "codes" or "excludedCodes" or "minGeneration" or "maxGeneration" or "conditions";

    internal readonly GenerationRange? Generation;
    internal readonly string[] Tags;
    private readonly string[] excludedTags, groups, excludedGroups, codes, excludedCodes;
    private readonly Condition[] conditions;
    internal bool HasConditions => conditions.Length != 0;
    private ITagRegistry<TagSetFast>? registry;
    private TagSetFast required, excluded;
    private Dictionary<AssetLocation,bool>? codeMatches;
    internal bool UsesGroups => groups.Length + excludedGroups.Length > 0;

    private EntityFilter(JObject data)
    {
        Generation=GenerationRange.Read(data);
        conditions=Condition.Read(data["conditions"], [], watchedOnly:true);
        Tags=Definition.TagsOf(data["tags"]);
        excludedTags=Definition.TagsOf(data["excludedTags"]);
        groups=Groups(data["spawnGroups"]);
        excludedGroups=Groups(data["excludedSpawnGroups"]);
        codes=Patterns(data["codes"]);
        excludedCodes=Patterns(data["excludedCodes"]);
    }

    internal static EntityFilter? Read(JObject data)
    {
        if (!data.Properties().Any(p=>IsField(p.Name))) return null;
        var filter=new EntityFilter(data);
        return filter.Generation!=null || filter.UsesGroups || filter.HasConditions ||
            filter.Tags.Length+filter.excludedTags.Length+filter.codes.Length+filter.excludedCodes.Length>0 ? filter : null;
    }

    private static string[] Groups(JToken? value)
    {
        if (value==null) return [];
        if (value is not JArray {Count:>0} list)
            throw AuraValidationException.At(value,"A nonempty array of spawn groups");
        return list.Select(t=>t.Type==JTokenType.String && t.ToString() is "hostile" or "neutral" or "passive" or "unknown"
            ? t.ToString() : throw AuraValidationException.At(t,"hostile, neutral, passive or unknown")).Distinct().ToArray();
    }

    internal static string[] Patterns(JToken? value)
    {
        if (value==null) return [];
        if (value is not JArray list) throw AuraValidationException.At(value,"An array of domain:code patterns");
        return list.Select(t=>t.Type==JTokenType.String && Regex.IsMatch(t.ToString(),@"\A[\w.*?-]+:[\w./*?-]+\z")
            ? t.ToString() : throw AuraValidationException.At(t,"A domain:code pattern")).ToArray();
    }

    internal static bool MatchesPattern(string[] patterns,string code)
    {
        foreach (var pattern in patterns)
            if (FileSystemName.MatchesSimpleExpression(pattern,code,ignoreCase:true)) return true;
        return false;
    }

    internal bool MatchesCode(string code) =>
        (codes.Length==0 || MatchesPattern(codes,code)) && !MatchesPattern(excludedCodes,code);

    private static TagSetFast Resolve(ITagRegistry<TagSetFast> registry,string[] names)
    {
        TagSetFast result=default;
        foreach (var name in names)
        {
            registry.TryCreateTagSet(out var tag,name);
            result|=tag;
        }
        return result;
    }

    // Only the server owns spawn conditions. Send type metadata for private
    // highlights, never a list of the creatures currently in the world.
    private static string Group(EntityProperties? type) => type?.Server?.SpawnConditions?.Runtime?.Group switch
    {
        "hostile" => "hostile", "neutral" => "neutral", "passive" => "passive", _ => "unknown"
    };

    internal static Dictionary<string,string> GroupTable(IEnumerable<EntityProperties> types)
    {
        var result=new Dictionary<string,string>();
        foreach (var type in types)
        {
            string group=Group(type);
            if (group!="unknown" && type.Code!=null) result[type.Code.ToString()]=group;
        }
        return result;
    }

    internal bool Matches(Entity? entity, IReadOnlyDictionary<AssetLocation,string>? clientGroups=null)
    {
        if (entity==null || Generation?.Matches(entity)==false) return false;
        if (UsesGroups)
        {
            string group=clientGroups==null ? Group(entity.Properties) :
                entity.Code!=null && clientGroups.TryGetValue(entity.Code,out var name) ? name : "unknown";
            if (groups.Length!=0 && !groups.Contains(group) || excludedGroups.Contains(group)) return false;
        }
        if (Tags.Length+excludedTags.Length>0)
        {
            if (entity.Api?.EntityTagRegistry is not {} current) return false;
            if (!ReferenceEquals(current,registry))
            {
                required=Resolve(current,Tags);
                excluded=Resolve(current,excludedTags);
                registry=current;
            }
            if (Tags.Length!=0 && !entity.Tags.Overlaps(required) || entity.Tags.Overlaps(excluded)) return false;
        }
        if (codes.Length+excludedCodes.Length!=0)
        {
            if (entity.Code is not {} code) return false;
            codeMatches??=new();
            if (!codeMatches.TryGetValue(code,out bool match)) codeMatches[code]=match=MatchesCode(code.ToString());
            if (!match) return false;
        }
        foreach (var condition in conditions)
            if (!condition.Test(entity,null)) return false;
        return true;
    }
}
