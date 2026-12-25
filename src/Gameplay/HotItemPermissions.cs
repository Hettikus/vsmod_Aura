using Newtonsoft.Json.Linq;

namespace Aura;

internal abstract class HotItemPermission : IAuraOperation
{
    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("Hot item permissions require whileEnabled and take no parameters");
    }
}

internal sealed class HeatResistHold : HotItemPermission { }
internal sealed class HeatResistCraft : HotItemPermission { }
