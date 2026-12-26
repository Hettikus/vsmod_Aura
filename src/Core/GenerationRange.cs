using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Wild animals normally have no generation key. Vanilla treats them as generation zero.
internal readonly record struct GenerationRange(int Minimum,int Maximum)
{
    internal static int Value(Entity entity)=>entity.WatchedAttributes.GetInt("generation",0);

    internal bool Matches(Entity? entity)
    {
        if (entity==null) return false;
        int n=Value(entity);
        return n>=Minimum && n<=Maximum;
    }

    internal static GenerationRange? Read(JObject settings)
    {
        if (settings["minGeneration"]==null && settings["maxGeneration"]==null) return null;
        int Bound(string key,int fallback)=>settings[key] switch
        {
            null=>fallback,
            {Type:JTokenType.Integer} token when int.TryParse(token.ToString(),out int n) && n>=0=>n,
            _=>throw AuraValidationException.ForField(settings,key,"A nonnegative integer generation")
        };
        int min=Bound("minGeneration",0),max=Bound("maxGeneration",int.MaxValue);
        if (min>max) throw AuraValidationException.ForField(settings,"maxGeneration","At least minGeneration");
        return new(min,max);
    }
}
