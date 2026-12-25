using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Aura;

internal sealed class Teleport : IAuraOperation
{
    private bool lastDeath;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "destination")))
            throw new ArgumentException("Teleport requires an instant operation with a destination");
        lastDeath = (string?)settings["destination"] switch
        {
            "spawn" => false,
            "lastDeath" => true,
            _ => throw AuraValidationException.ForField(settings, "destination", "Expected teleport destination spawn or lastDeath")
        };
    }

    // Both vanilla records use InternalY. Only in dimension zero is it also local Y.
    internal static bool NormalWorld(int dimension, Vec3d target) =>
        dimension == Dimensions.NormalWorld && target.Y >= 0 && target.Y < BlockPos.DimensionBoundary &&
        double.IsFinite(target.X) && double.IsFinite(target.Z);

    internal bool Preview(Entity host, out bool complete)
    {
        complete = true;
        if (host is not EntityPlayer { Player: IServerPlayer player, Alive: true } ||
            host.Api is not ICoreServerAPI api) return false;
        // Never resolve a potentially randomized spawn during a preview.
        if (lastDeath && api.ModLoader.GetModSystem<ModSystemCorpseReturnTeleporter>()?.lastDeathLocations is {} history)
            return history.ContainsKey(player.PlayerUID);
        complete = false;
        return true;
    }

    // The result controls dose consumption. Vanilla finishes teleportation asynchronously.
    internal bool TryApply(Entity host)
    {
        if (host is not EntityPlayer { Player: IServerPlayer player, Alive: true } entity ||
            host.Api is not ICoreServerAPI api) return false;

        try
        {
            Vec3d? target;
            if (lastDeath)
            {
                var history = api.ModLoader.GetModSystem<ModSystemCorpseReturnTeleporter>()?.lastDeathLocations;
                if (history == null) throw new InvalidOperationException("Vanilla death tracker unavailable");
                if (!history.TryGetValue(player.PlayerUID, out target)) return false;
            }
            else target = player.GetSpawnPosition(false)?.XYZ;

            if (target == null) throw new InvalidOperationException("Missing teleport destination");
            if (!NormalWorld(entity.Pos.Dimension, target)) return true;
            if (entity.MountedOn?.Entity is { } mount && mount.Pos.Dimension != Dimensions.NormalWorld) return true;
            entity.TeleportToDouble(target.X, target.Y, target.Z);
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[Aura] Teleport failed for {0}: {1}", player.PlayerUID, ex);
        }
        return true;
    }
}
