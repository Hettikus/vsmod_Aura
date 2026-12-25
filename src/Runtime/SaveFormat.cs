using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace Aura;

// Version the world, not every item. Changing a passive stack's attributes would
// split otherwise identical stacks. Generation is the uninstall epoch, not a version.
internal static class SaveFormat
{
    internal const int Version = 1;
    internal const string WorldKey = "aura:schemaVersion";
    internal const int EntityVersion = 1;

    internal static bool Readable(ITreeAttribute root) => root.GetInt("schemaVersion") == EntityVersion;

    internal static long Load(ISaveGame save, Effects runtime)
    {
        // Keep the unmarked baseline fixed at v1 even when Version changes.
        int version = save.GetData<int>(WorldKey, 1);
        if (version != Version)
            throw new InvalidDataException($"Aura save format {version} is unsupported (expected {Version}). Use a compatible Aura build or restore a backup.");
        runtime.InitializeWorld(save.GetData<long>("aura:generation"), save.GetData<bool>("aura:disabled"));
        return save.GetData<long>("aura:elapsedMs");
    }

    internal static void SaveMode(ISaveGame save, Effects runtime)
    {
        save.StoreData(WorldKey, Version);
        save.StoreData("aura:generation", runtime.Generation);
        save.StoreData("aura:disabled", runtime.Disabled);
    }
}
